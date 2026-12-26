using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using MyG.Orkestra.Core;

namespace MyG.Orkestra.Providers.Cli;

/// <summary>
/// ChatGPT aboneliğini resmi Codex CLI'si (codex exec) üzerinden kullanır. Salt okunur sandbox,
/// boş çalışma klasörü ve kalıcı oturum kaydı olmadan çalışır.
/// </summary>
public sealed partial class CodexCliProvider(ProviderSettings settings, string workDirectory) : IOrkProvider
{
    /// <summary>Codex'in Windows sandbox türü; Windows dışında null (Codex kendi sandbox'ını seçer).</summary>
    internal string? WindowsSandbox { get; init; } = OperatingSystem.IsWindows() ? DetectWindowsSandbox() : null;

    /// <summary>Codex'in kendi ayarında ([windows] sandbox) kurulu olan türü okur; yoksa yönetici izni istemeyen "unelevated".</summary>
    private static string DetectWindowsSandbox()
    {
        try
        {
            var home = Environment.GetEnvironmentVariable("CODEX_HOME");
            if (string.IsNullOrWhiteSpace(home))
                home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
            var config = Path.Combine(home, "config.toml");
            return ParseWindowsSandbox(File.Exists(config) ? File.ReadAllText(config) : "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ParseWindowsSandbox("");
        }
    }

    internal static string ParseWindowsSandbox(string configToml)
    {
        var inWindows = false;
        foreach (var raw in configToml.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('['))
                inWindows = line.Split('#')[0].Trim() == "[windows]";
            else if (inWindows && SandboxLine().Match(line) is { Success: true } m)
                return m.Groups[1].Value;
        }
        return "unelevated";
    }

    [GeneratedRegex("""^sandbox\s*=\s*["'](elevated|unelevated|mxc)["']""")]
    private static partial Regex SandboxLine();

    public string Id => ProviderIds.OpenAi;
    public string DisplayName => "GPT";
    public string Backend => "Abonelik (CLI)";
    public string ModelLabel => string.IsNullOrWhiteSpace(settings.CliModel) ? "varsayılan" : settings.CliModel;

    public static IEnumerable<string> KnownLocations()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (CodexSetup.FindManaged(CodexSetup.DefaultInstallRoot) is { } managed)
            yield return managed;                                          // Orkestra'nın kendi kurduğu
        yield return Path.Combine(appData, "npm", "codex.cmd");
        yield return Path.Combine(home, ".local", "bin", "codex.exe");
        yield return Path.Combine(home, ".local", "bin", "codex");
    }

    public string? Executable => CliProcess.Locate("codex", settings.CliPath, KnownLocations());

    public async Task<ProviderStatus> CheckAsync(CancellationToken cancellationToken = default) =>
        (await new CodexSetup().CheckAsync(Executable, cancellationToken)).ToStatus();

    public IReadOnlyList<string> BuildArguments(Workspace? workspace = null)
    {
        var ws = workspace ?? Workspace.None;
        var args = new List<string>
        {
            "exec",
            "--json",
            "--color", "never",
            "--skip-git-repo-check",
            "--ephemeral",
            // Kullanıcının ~/.codex/config.toml'u (ör. API dönemi kalma model = "gpt-5.5") Orkestra'yı etkilemesin;
            // giriş bilgisi yine CODEX_HOME'dan okunur. Model gerekirse Ayarlar'daki CLI modeliyle verilir.
            "--ignore-user-config",
            // Yazma yalnızca çalışma klasörüne (workspace-write); aksi halde salt okunur.
            "--sandbox", ws.HasFolder && ws.Access == FolderAccess.Yazma ? "workspace-write" : "read-only",
            "--cd", ws.HasFolder ? ws.Folder! : workDirectory,
            // Web araması açıkça açılır/kapatılır (Codex'in varsayılanına bırakılmaz).
            "-c", ws.Internet ? "web_search=\"live\"" : "web_search=\"disabled\"",
            // codex exec onay soramaz (soracak kimse yok) ve onay isteyen her komutu reddeder; komutlar onaysız ama
            // yukarıdaki sandbox sınırları içinde çalışır (salt okunur / yalnızca çalışma klasörüne yazma).
            "-c", "approval_policy=\"never\""
        };
        // --ignore-user-config [windows] sandbox ayarını da yok saydırır; tür verilmezse Codex Windows'ta okuma dahil her
        // komutu "blocked by policy" ile reddeder. Klasör izni yokken bilerek verilmez: komutlar kapalı kalır.
        if (ws.HasFolder && WindowsSandbox is { } windowsSandbox)
            args.AddRange(["-c", $"windows.sandbox=\"{windowsSandbox}\""]);
        if (!string.IsNullOrWhiteSpace(settings.CliModel))
            args.AddRange(["--model", settings.CliModel.Trim()]);
        args.Add("-"); // istem stdin'den okunur (uzun geçmişte komut satırı sınırına takılmaz)
        return args;
    }

    public async IAsyncEnumerable<ProviderEvent> StreamAsync(ProviderRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var exe = Executable ?? throw new InvalidOperationException(
            "Codex CLI (codex) bulunamadı. PowerShell'de kurup ChatGPT hesabınla giriş yap:\n" +
            "npm install -g @openai/codex\ncodex login");

        var ws = request.Workspace;
        if (ws.HasFolder && !Directory.Exists(ws.Folder))
            throw new DirectoryNotFoundException($"Çalışma klasörü bulunamadı: {ws.Folder}");
        Directory.CreateDirectory(workDirectory);
        var psi = CliProcess.CreateStartInfo(exe, BuildArguments(ws), ws.HasFolder ? ws.Folder! : workDirectory);
        // Ortamdaki API anahtarı abonelik girişinin önüne geçmesin (eski Orkestra OPENAI_API_KEY yazıyordu).
        psi.Environment.Remove("OPENAI_API_KEY");
        psi.Environment.Remove("CODEX_API_KEY");

        var parser = new CodexStreamParser();
        await foreach (var line in CliProcess.RunLinesAsync(psi, request.ToTranscript(includeSystemPrompt: true), cancellationToken))
        {
            foreach (var ev in parser.Parse(line))
                yield return ev;
        }
    }
}

/// <summary>codex exec --json (JSONL) çıktısını olaylara çevirir.</summary>
public sealed class CodexStreamParser
{
    // Codex bir turda birden fazla agent_message üretebilir; sırayla birleştirilir.
    private readonly List<(string Id, string Text)> _messages = [];

    public IEnumerable<ProviderEvent> Parse(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || line[0] != '{')
            return [];
        try
        {
            using var doc = JsonDocument.Parse(line);
            return ParseRoot(doc.RootElement).ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private IEnumerable<ProviderEvent> ParseRoot(JsonElement root)
    {
        var type = ClaudeStreamParser.Str(root, "type");
        switch (type)
        {
            case "item.started":
            case "item.updated":
            case "item.completed":
            {
                if (!root.TryGetProperty("item", out var item)) break;
                var itemType = ClaudeStreamParser.Str(item, "type");
                if (itemType == "agent_message" && ClaudeStreamParser.Str(item, "text") is { } text)
                {
                    var id = ClaudeStreamParser.Str(item, "id") ?? $"item_{_messages.Count}";
                    var index = _messages.FindIndex(m => m.Id == id);
                    if (index >= 0) _messages[index] = (id, text);
                    else _messages.Add((id, text));
                    yield return ProviderEvent.Snapshot(string.Join("\n\n", _messages.Select(m => m.Text).Where(t => t.Length > 0)));
                }
                else if (type == "item.completed" && Describe(itemType, item) is { } act)
                {
                    yield return ProviderEvent.Act(act);
                }
                else if (itemType == "command_execution" && type == "item.started")
                {
                    yield return ProviderEvent.Status("GPT komut çalıştırıyor: " + ClaudeStreamParser.Str(item, "command"));
                }
                else if (itemType == "reasoning" && type == "item.started")
                {
                    yield return ProviderEvent.Status("GPT düşünüyor…");
                }
                break;
            }

            case "turn.completed":
            {
                var usage = root.TryGetProperty("usage", out var u) ? u : default;
                yield return new ProviderEvent(ProviderEventKind.Usage)
                {
                    InputTokens = ClaudeStreamParser.Sum(usage, "input_tokens"),
                    OutputTokens = ClaudeStreamParser.Sum(usage, "output_tokens"),
                    CachedTokens = ClaudeStreamParser.Sum(usage, "cached_input_tokens")
                };
                break;
            }

            case "turn.failed":
            {
                var msg = root.TryGetProperty("error", out var err) ? ClaudeStreamParser.Str(err, "message") : null;
                yield return ProviderEvent.Error("GPT (Codex): " + Friendly(msg ?? "tur başarısız oldu"));
                break;
            }

            case "error":
            {
                var msg = ClaudeStreamParser.Str(root, "message") ?? "";
                if (msg.StartsWith("Reconnecting", StringComparison.OrdinalIgnoreCase))
                    yield return ProviderEvent.Status("GPT bağlantıyı yeniden deniyor…");
                break;
            }
        }
    }

    /// <summary>Tamamlanan Codex öğesini okunur işlem satırına çevirir (mesaj/düşünme öğeleri hariç).</summary>
    internal static string? Describe(string? itemType, JsonElement item)
    {
        switch (itemType)
        {
            case "command_execution":
            {
                var cmd = ClaudeStreamParser.Str(item, "command") ?? "";
                if (cmd.Length > 90) cmd = cmd[..87] + "…";
                var failed = item.TryGetProperty("exit_code", out var code) && code.ValueKind == JsonValueKind.Number && code.GetInt32() != 0;
                return (failed ? "⛔ Komut başarısız: " : "💻 Komut: ") + cmd;
            }
            case "file_change":
            {
                if (!item.TryGetProperty("changes", out var changes) || changes.ValueKind != JsonValueKind.Array) return "✏️ Dosya değiştirdi";
                var files = changes.EnumerateArray()
                    .Select(c => (Path: ClaudeStreamParser.Str(c, "path") ?? "?", Kind: ClaudeStreamParser.Str(c, "kind")))
                    .Select(c => (c.Kind switch { "add" => "+", "delete" => "−", _ => "~" }) + System.IO.Path.GetFileName(c.Path))
                    .ToList();
                return "✏️ Dosya değişikliği: " + string.Join(", ", files.Take(6)) + (files.Count > 6 ? $" (+{files.Count - 6})" : "");
            }
            case "web_search":
                return "🌐 Web araması: " + (ClaudeStreamParser.Str(item, "query") ?? "");
            case "mcp_tool_call":
                return "⚙ Araç: " + (ClaudeStreamParser.Str(item, "tool") ?? "");
            case "error":
                return null;
            default:
                return null;
        }
    }

    private static string Friendly(string message)
    {
        if (message.Contains("401", StringComparison.Ordinal) || message.Contains("Not logged in", StringComparison.OrdinalIgnoreCase))
            return message + "\nAbonelik girişi gerekiyor olabilir: PowerShell'de `codex login` çalıştır.";
        if (message.Contains("usage limit", StringComparison.OrdinalIgnoreCase) || message.Contains("429", StringComparison.Ordinal))
            return message + "\nAbonelik kullanım limitine ulaşılmış olabilir.";
        return message;
    }
}
