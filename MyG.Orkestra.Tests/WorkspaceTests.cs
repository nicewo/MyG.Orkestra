using MyG.Orkestra.Core;
using MyG.Orkestra.Providers;
using MyG.Orkestra.Providers.Cli;

namespace MyG.Orkestra.Tests;

public class WorkspaceArgumentTests
{
    private static string Arg(IReadOnlyList<string> args, string flag) => args[args.ToList().IndexOf(flag) + 1];

    private static ClaudeCliProvider Claude() => new(new ProviderSettings(), 1.0, "/tmp/ork-bos");
    private static CodexCliProvider Codex() => new(new ProviderSettings(), "/tmp/ork-bos");

    [Fact]
    public void Claude_yetkisizken_hic_arac_yok()
    {
        var args = Claude().BuildArguments("p.txt");
        Assert.Equal("", Arg(args, "--tools"));
        Assert.Equal("none", Arg(args, "--permission-prompts"));
        Assert.DoesNotContain("--allowedTools", args);
        Assert.DoesNotContain("--permission-mode", args);
    }

    [Fact]
    public void Claude_okuma_ve_internet()
    {
        var args = Claude().BuildArguments("p.txt", new Workspace("/proje", FolderAccess.Okuma, Internet: true));
        Assert.Equal("Read,Glob,Grep,WebSearch,WebFetch", Arg(args, "--tools"));
        Assert.Equal("WebSearch,WebFetch", Arg(args, "--allowedTools"));
        Assert.DoesNotContain("--permission-mode", args); // okuma modunda düzenleme kabulü yok
    }

    [Fact]
    public void Claude_yazma_yalnizca_klasorde_ve_bash_asla_yok()
    {
        var args = Claude().BuildArguments("p.txt", new Workspace("/proje", FolderAccess.Yazma, Internet: false));
        Assert.Equal("Read,Glob,Grep,Edit,Write", Arg(args, "--tools"));
        Assert.Equal("acceptEdits", Arg(args, "--permission-mode"));
        Assert.DoesNotContain(args, a => a.Contains("Bash", StringComparison.Ordinal));
        Assert.DoesNotContain(args, a => a.Contains("bypassPermissions", StringComparison.Ordinal));
    }

    [Fact]
    public void Klasorsuz_erisim_duzeyi_yok_sayilir()
    {
        var args = Claude().BuildArguments("p.txt", new Workspace(null, FolderAccess.Yazma, Internet: false));
        Assert.Equal("", Arg(args, "--tools"));
    }

    [Theory]
    [InlineData(FolderAccess.Yok, false, "read-only", "/tmp/ork-bos", "web_search=\"disabled\"")]
    [InlineData(FolderAccess.Okuma, true, "read-only", "/proje", "web_search=\"live\"")]
    [InlineData(FolderAccess.Yazma, false, "workspace-write", "/proje", "web_search=\"disabled\"")]
    public void Codex_sandbox_klasor_ve_web(FolderAccess access, bool internet, string sandbox, string cd, string web)
    {
        var args = Codex().BuildArguments(new Workspace("/proje", access, internet));
        Assert.Equal(sandbox, Arg(args, "--sandbox"));
        Assert.Equal(cd, Arg(args, "--cd"));
        Assert.Contains(web, args);
        Assert.Contains("approval_policy=\"never\"", args);
        Assert.DoesNotContain(args, a => a.Contains("danger", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(FolderAccess.Yok, false)]
    [InlineData(FolderAccess.Okuma, true)]
    [InlineData(FolderAccess.Yazma, true)]
    public void Codex_windows_sandbox_yalnizca_klasor_izniyle_verilir(FolderAccess access, bool expected)
    {
        var codex = new CodexCliProvider(new ProviderSettings(), "/tmp/ork-bos") { WindowsSandbox = "elevated" };
        var args = codex.BuildArguments(new Workspace("/proje", access, Internet: true));
        Assert.Equal(expected, args.Contains("windows.sandbox=\"elevated\""));
        Assert.Equal("-", args[^1]);
    }

    [Theory]
    [InlineData("", "unelevated")]
    [InlineData("[windows]\r\nsandbox = \"elevated\"\r\n", "elevated")]
    [InlineData("[diger]\nsandbox = \"elevated\"\n[windows]\nx = 1\n", "unelevated")]
    [InlineData("[windows]\nsandbox = \"bozuk\"\n", "unelevated")]
    public void Codex_windows_sandbox_ayardan_okunur(string toml, string expected) =>
        Assert.Equal(expected, CodexCliProvider.ParseWindowsSandbox(toml));
}

public class WorkspacePromptTests
{
    private static readonly OrkMessage[] Log = [new() { Author = ProviderIds.User, Text = "README'yi özetle" }];

    [Fact]
    public void Api_saglayicisinda_yetki_dusurulur()
    {
        var ws = new Workspace("/proje", FolderAccess.Yazma, true);
        var req = HistoryBuilder.BuildFor(ProviderIds.Claude, Log, ChatMode.Tekli, workspace: ws, toolsSupported: false);
        Assert.Equal(Workspace.None, req.Workspace);
        Assert.Contains("yetkin yok", req.SystemPrompt);
        Assert.DoesNotContain("/proje", req.SystemPrompt);
    }

    [Fact]
    public void Klasor_ve_internet_talimata_yazilir()
    {
        var req = HistoryBuilder.BuildFor(ProviderIds.Claude, Log, ChatMode.Tekli, workspace: new Workspace("/proje", FolderAccess.Okuma, true));
        Assert.Contains("/proje", req.SystemPrompt);
        Assert.Contains("dosya değiştirme yetkin yok", req.SystemPrompt);
        Assert.Contains("İnternette arama", req.SystemPrompt);
        Assert.True(req.Workspace.HasFolder);
    }
}

public class ActivityParserTests
{
    [Fact]
    public void Claude_arac_kullanimi_ve_red_gosterilir_turlar_ayrilir()
    {
        var p = new ClaudeStreamParser();
        var events = new[]
        {
            """{"type":"stream_event","event":{"type":"message_start"}}""",
            """{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"Dosyaya bakıyorum."}}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Dosyaya bakıyorum."},{"type":"tool_use","id":"t1","name":"Read","input":{"file_path":"D:\\Proje\\README.md"}}]}}""",
            """{"type":"assistant","message":{"content":[{"type":"tool_use","id":"t2","name":"Write","input":{"file_path":"C:\\Windows\\x.txt"}}]}}""",
            """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"t2","is_error":true,"content":"Permission denied"}]}}""",
            """{"type":"assistant","message":{"content":[{"type":"tool_use","id":"t3","name":"WebSearch","input":{"query":"Delta DVP Modbus"}}]}}""",
            """{"type":"stream_event","event":{"type":"message_start"}}""",
            """{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"Özet hazır."}}}"""
        }.SelectMany(p.Parse).ToList();

        var acts = events.Where(e => e.Kind == ProviderEventKind.Activity).Select(e => e.Text).ToList();
        Assert.Equal(["📄 Okudu: README.md", "📝 Yazdı: x.txt", "⛔ Write yapılamadı (izin yok veya hata)", "🌐 Web araması: Delta DVP Modbus"], acts);
        Assert.Equal("Dosyaya bakıyorum.\n\nÖzet hazır.", string.Concat(events.Where(e => e.Kind == ProviderEventKind.Delta).Select(e => e.Text)));
    }

    [Fact]
    public void Codex_dosya_komut_ve_web_islemleri()
    {
        var p = new CodexStreamParser();
        var events = new[]
        {
            """{"type":"item.started","item":{"id":"i1","type":"command_execution","command":"rg -n Modbus","status":"in_progress"}}""",
            """{"type":"item.completed","item":{"id":"i1","type":"command_execution","command":"rg -n Modbus","exit_code":0,"status":"completed"}}""",
            """{"type":"item.completed","item":{"id":"i2","type":"file_change","changes":[{"path":"/proje/a.cs","kind":"update"},{"path":"/proje/b.cs","kind":"add"}],"status":"completed"}}""",
            """{"type":"item.completed","item":{"id":"i3","type":"web_search","query":"S7-1200 MB_MASTER"}}""",
            """{"type":"item.completed","item":{"id":"i4","type":"agent_message","text":"Bitti."}}"""
        }.SelectMany(p.Parse).ToList();

        var acts = events.Where(e => e.Kind == ProviderEventKind.Activity).Select(e => e.Text).ToList();
        Assert.Equal(["💻 Komut: rg -n Modbus", "✏️ Dosya değişikliği: ~a.cs, +b.cs", "🌐 Web araması: S7-1200 MB_MASTER"], acts);
        Assert.Equal("Bitti.", events.Last(e => e.Kind == ProviderEventKind.Snapshot).Text);
    }
}

public class WorkspaceIntegrationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ork-ws-" + Guid.NewGuid().ToString("N"));
    public WorkspaceIntegrationTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task Claude_secilen_klasorde_calisir_klasor_yoksa_hata()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Sahte betik bash ile yazıldı.");
        var proje = Path.Combine(_dir, "proje");
        Directory.CreateDirectory(proje);
        var exe = Path.Combine(_dir, "claude");
        File.WriteAllText(exe, $$$"""
            #!/bin/bash
            cat > /dev/null
            pwd > {{{_dir}}}/cwd.txt
            echo '{"type":"result","is_error":false,"result":"ok"}'
            """);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(exe, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var provider = new ClaudeCliProvider(new ProviderSettings { CliPath = exe }, 0, Path.Combine(_dir, "bos"));

        var req = HistoryBuilder.BuildFor(ProviderIds.Claude, [new OrkMessage { Author = ProviderIds.User, Text = "x" }], ChatMode.Tekli,
            workspace: new Workspace(proje, FolderAccess.Okuma, false));
        await foreach (var _ in provider.StreamAsync(req, TestContext.Current.CancellationToken)) { }
        Assert.Equal(Path.GetFullPath(proje), File.ReadAllText(Path.Combine(_dir, "cwd.txt")).Trim());

        var missing = req with { Workspace = new Workspace(Path.Combine(_dir, "yok"), FolderAccess.Okuma, false) };
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
        {
            await foreach (var _ in provider.StreamAsync(missing, TestContext.Current.CancellationToken)) { }
        });
    }
}
