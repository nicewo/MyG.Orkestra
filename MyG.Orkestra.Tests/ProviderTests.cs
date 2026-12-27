using System.Net;
using System.Text;
using System.Text.Json;
using MyG.Orkestra.Core;
using MyG.Orkestra.Providers;
using MyG.Orkestra.Providers.Api;
using MyG.Orkestra.Providers.Cli;

namespace MyG.Orkestra.Tests;

public class ClaudeStreamParserTests
{
    [Fact]
    public void Akis_parcalari_ve_maliyet_okunur()
    {
        var p = new ClaudeStreamParser();
        var events = new[]
        {
            """{"type":"system","subtype":"init","cwd":"/tmp","model":"claude-sonnet-5-5","tools":[]}""",
            """{"type":"stream_event","event":{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Mer"}}}""",
            """{"type":"stream_event","event":{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"haba"}}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Merhaba"}]}}""",
            """{"type":"result","subtype":"success","is_error":false,"result":"Merhaba","total_cost_usd":0.0042,"usage":{"input_tokens":10,"cache_creation_input_tokens":100,"cache_read_input_tokens":900,"output_tokens":5}}"""
        }.SelectMany(p.Parse).ToList();

        Assert.Equal("claude-sonnet-5-5", events.Single(e => e.Kind == ProviderEventKind.Model).Text);
        Assert.Equal("Merhaba", string.Concat(events.Where(e => e.Kind == ProviderEventKind.Delta).Select(e => e.Text)));
        Assert.DoesNotContain(events, e => e.Kind == ProviderEventKind.Snapshot); // tam mesaj ikinci kez eklenmez
        var usage = events.Single(e => e.Kind == ProviderEventKind.Usage);
        Assert.Equal(1010, usage.InputTokens);
        Assert.Equal(900, usage.CachedTokens);
        Assert.Equal(5, usage.OutputTokens);
        Assert.Equal(0.0042, usage.CostUsd);
    }

    [Fact]
    public void Gercek_kimlik_dogrulama_hatasi_hata_olarak_doner()
    {
        // claude 2.1.x'in geçersiz kimlikle verdiği gerçek çıktıdan kısaltıldı.
        var p = new ClaudeStreamParser();
        var events = new[]
        {
            """{"type":"system","subtype":"api_retry","attempt":1,"max_retries":15,"retry_delay_ms":1000,"error_status":401,"error":"authentication_failed"}""",
            """{"type":"assistant","message":{"model":"<synthetic>","content":[{"type":"text","text":"Authentication error · This may be a temporary network issue, please try again"}]},"error":"authentication_failed","is_api_error_message":true,"api_error_status":401}""",
            """{"type":"result","subtype":"success","is_error":true,"api_error_status":401,"api_error_type":"authentication_error","result":"Authentication error · This may be a temporary network issue, please try again","total_cost_usd":0,"usage":{"input_tokens":0,"output_tokens":0}}"""
        }.SelectMany(p.Parse).ToList();

        Assert.Contains(events, e => e.Kind == ProviderEventKind.Status);
        Assert.DoesNotContain(events, e => e.Kind is ProviderEventKind.Snapshot or ProviderEventKind.Delta);
        var error = events.Single(e => e.Kind == ProviderEventKind.Error);
        Assert.Contains("Authentication error", error.Text);
        Assert.Contains("claude", error.Text);
    }

    [Fact]
    public void Json_olmayan_satirlar_yok_sayilir() =>
        Assert.Empty(new ClaudeStreamParser().Parse("Warning: something"));
}

public class CodexStreamParserTests
{
    [Fact]
    public void Ajan_mesaji_ve_kullanim_okunur()
    {
        var p = new CodexStreamParser();
        var events = new[]
        {
            """{"type":"thread.started","thread_id":"t"}""",
            """{"type":"turn.started"}""",
            """{"type":"item.started","item":{"id":"item_0","type":"reasoning","text":""}}""",
            """{"type":"item.completed","item":{"id":"item_1","type":"agent_message","text":"Selam!"}}""",
            """{"type":"turn.completed","usage":{"input_tokens":1200,"cached_input_tokens":1000,"output_tokens":30}}"""
        }.SelectMany(p.Parse).ToList();

        Assert.Equal("Selam!", events.Last(e => e.Kind == ProviderEventKind.Snapshot).Text);
        var usage = events.Single(e => e.Kind == ProviderEventKind.Usage);
        Assert.Equal(1200, usage.InputTokens);
        Assert.Equal(1000, usage.CachedTokens);
        Assert.Null(usage.CostUsd);
    }

    [Fact]
    public void Gercek_401_hatasi_turn_failed_ile_doner()
    {
        // codex-cli 0.177.x'in geçersiz anahtarla verdiği gerçek çıktıdan kısaltıldı.
        var p = new CodexStreamParser();
        var events = new[]
        {
            """{"type":"error","message":"Reconnecting... 2/5 (unexpected status 401 Unauthorized: Incorrect API key provided)"}""",
            """{"type":"item.completed","item":{"id":"item_0","type":"error","message":"Falling back from WebSockets to HTTPS transport."}}""",
            """{"type":"turn.failed","error":{"message":"unexpected status 401 Unauthorized: Incorrect API key provided: sk-fake."}}"""
        }.SelectMany(p.Parse).ToList();

        Assert.Contains(events, e => e.Kind == ProviderEventKind.Status);
        Assert.DoesNotContain(events, e => e.Kind == ProviderEventKind.Snapshot);
        Assert.Contains("codex login", events.Single(e => e.Kind == ProviderEventKind.Error).Text);
    }
}

/// <summary>Sahte CLI betikleriyle uçtan uca: argümanlar, stdin, ortam ve çıkış kodu.</summary>
public class CliProviderIntegrationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ork-cli-" + Guid.NewGuid().ToString("N"));

    public CliProviderIntegrationTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string FakeCli(string name, string body)
    {
        var path = Path.Combine(_dir, OperatingSystem.IsWindows() ? name + ".cmd" : name);
        File.WriteAllText(path, body);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    [Fact]
    public async Task Claude_cli_stdin_arguman_ve_ortam_dogru()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Sahte betik bash ile yazıldı.");
        var log = Path.Combine(_dir, "log");
        var exe = FakeCli("claude", $$$$"""
            #!/bin/bash
            printf '%s\n' "$@" > {{{{log}}}}.args
            cat > {{{{log}}}}.stdin
            echo "KEY=${ANTHROPIC_API_KEY:-yok}" > {{{{log}}}}.env
            echo '{"type":"stream_event","event":{"type":"content_block_delta","delta":{"type":"text_delta","text":"Tamam"}}}'
            echo '{"type":"result","is_error":false,"result":"Tamam","total_cost_usd":0.01,"usage":{"input_tokens":3,"output_tokens":1}}'
            """);

        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", "sizmamali");
        try
        {
            var provider = new ClaudeCliProvider(new ProviderSettings { CliPath = exe, CliModel = "sonnet" }, 1.0, Path.Combine(_dir, "ws"));
            var request = HistoryBuilder.BuildFor(ProviderIds.Claude,
                [new OrkMessage { Author = ProviderIds.User, Text = "Delta DVP-28SV için D0 adresi? ğüşiöç" }], ChatMode.Tekli);

            var events = new List<ProviderEvent>();
            await foreach (var e in provider.StreamAsync(request, TestContext.Current.CancellationToken))
                events.Add(e);

            Assert.Equal("Tamam", string.Concat(events.Where(e => e.Kind == ProviderEventKind.Delta).Select(e => e.Text)));
            Assert.Equal("Delta DVP-28SV için D0 adresi? ğüşiöç", File.ReadAllText(log + ".stdin"));
            Assert.Equal("KEY=yok", File.ReadAllText(log + ".env").Trim());
            var args = File.ReadAllLines(log + ".args");
            Assert.Contains("--no-session-persistence", args);
            Assert.Equal("", args[Array.IndexOf(args, "--tools") + 1]);
            Assert.Equal("sonnet", args[Array.IndexOf(args, "--model") + 1]);
            Assert.Empty(Directory.GetFiles(Path.Combine(_dir, "ws"), "sistem-*.txt")); // geçici talimat dosyası silindi
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", null);
        }
    }

    [Fact]
    public async Task Codex_cikis_kodu_hata_firlatir()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Sahte betik bash ile yazıldı.");
        var exe = FakeCli("codex", """
            #!/bin/bash
            cat > /dev/null
            echo "Error: Not logged in. Run \`codex login\` or set CODEX_API_KEY." >&2
            exit 1
            """);
        var provider = new CodexCliProvider(new ProviderSettings { CliPath = exe }, Path.Combine(_dir, "ws"));
        var request = HistoryBuilder.BuildFor(ProviderIds.OpenAi, [new OrkMessage { Author = ProviderIds.User, Text = "selam" }], ChatMode.Tekli);

        var ex = await Assert.ThrowsAsync<CliExitException>(async () =>
        {
            await foreach (var _ in provider.StreamAsync(request, TestContext.Current.CancellationToken)) { }
        });
        Assert.Contains("Not logged in", ex.Message);
        Assert.Contains("codex login", ProviderFactory.FriendlyError(provider, ex));
    }

    [Fact]
    public async Task Iptal_sureci_sonlandirir()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Sahte betik bash ile yazıldı.");
        var exe = FakeCli("claude", """
            #!/bin/bash
            cat > /dev/null
            sleep 30
            """);
        var provider = new ClaudeCliProvider(new ProviderSettings { CliPath = exe }, 0, Path.Combine(_dir, "ws"));
        var request = HistoryBuilder.BuildFor(ProviderIds.Claude, [new OrkMessage { Author = ProviderIds.User, Text = "x" }], ChatMode.Tekli);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        var sw = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in provider.StreamAsync(request, cts.Token)) { }
        });
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Durum_kontrolu_calisma_klasoru_yokken_de_calisir()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Sahte betik bash ile yazıldı.");
        var exe = FakeCli("claude", """
            #!/bin/bash
            echo "2.1.346 (Claude Code)"
            """);
        var missing = Path.Combine(_dir, "henuz", "yok");
        var status = await new ClaudeCliProvider(new ProviderSettings { CliPath = exe }, 0, missing).CheckAsync(TestContext.Current.CancellationToken);
        Assert.True(status.Ready, status.Summary);
        Assert.Equal("2.1.346", status.Summary);
    }

    [Fact]
    public void Cmd_tirnaklama()
    {
        Assert.Equal("\"\"", CliProcess.QuoteForCmd(""));
        Assert.Equal("-p", CliProcess.QuoteForCmd("-p"));
        Assert.Equal("\"C:\\Users\\Ali Veli\\x.txt\"", CliProcess.QuoteForCmd("C:\\Users\\Ali Veli\\x.txt"));
    }
}

public class GeminiProviderTests
{
    private const string FakeKey = "sahte-gemini-anahtari";

    private const string Sse =
        """
        data: {"id":"x","object":"chat.completion.chunk","created":1,"model":"m","choices":[{"index":0,"delta":{"role":"assistant","content":"Mer"}}]}

        data: {"id":"x","object":"chat.completion.chunk","created":1,"model":"m","choices":[{"index":0,"delta":{"content":"haba"},"finish_reason":"stop"}]}

        data: {"id":"x","object":"chat.completion.chunk","created":1,"model":"m","choices":[],"usage":{"prompt_tokens":11,"completion_tokens":2,"total_tokens":13}}

        data: [DONE]


        """;

    private sealed class FakeHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public Uri? Url { get; private set; }
        public string? Authorization { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            var response = new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, status == HttpStatusCode.OK ? "text/event-stream" : "application/json")
            };
            response.Headers.TryAddWithoutValidation("retry-after-ms", "1"); // SDK 429'u beklemeden yinelesin
            return response;
        }
    }

    private static async Task<List<ProviderEvent>> Run(IOrkProvider provider)
    {
        var request = new ProviderRequest("sistem", [new HistoryItem(HistoryRole.User, "selam")]);
        var events = new List<ProviderEvent>();
        await foreach (var e in provider.StreamAsync(request, TestContext.Current.CancellationToken))
            events.Add(e);
        return events;
    }

    private static ChatClientProvider Gemini(FakeHandler handler) =>
        new(ProviderIds.Gemini, "gemini-4-hydrogen", FakeKey, new HttpClient(handler));

    [Fact]
    public async Task Istek_dogru_gider_ve_akis_okunur()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, Sse);
        var events = await Run(Gemini(handler));

        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/openai/chat/completions", handler.Url!.ToString());
        Assert.Equal("Bearer " + FakeKey, handler.Authorization);
        using var json = JsonDocument.Parse(handler.Body!);
        Assert.Equal("gemini-4-hydrogen", json.RootElement.GetProperty("model").GetString());
        Assert.False(json.RootElement.TryGetProperty("max_tokens", out _));
        Assert.False(json.RootElement.TryGetProperty("max_completion_tokens", out _));

        Assert.Equal("Merhaba", string.Concat(events.Where(e => e.Kind == ProviderEventKind.Delta).Select(e => e.Text)));
        var usage = events.Single(e => e.Kind == ProviderEventKind.Usage);
        Assert.Equal(11, usage.InputTokens);
        Assert.Equal(2, usage.OutputTokens);
        Assert.DoesNotContain(events, e => e.Kind == ProviderEventKind.Error);
    }

    [Fact]
    public async Task Gpt_icin_cikti_siniri_aynen_gider()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, Sse);
        await Run(new ChatClientProvider(ProviderIds.OpenAi, "gpt-6-astra", FakeKey, new HttpClient(handler)));

        Assert.Contains("8192", handler.Body);
    }

    [Fact]
    public async Task Bos_yanit_hata_olayi_verir()
    {
        var events = await Run(Gemini(new FakeHandler(HttpStatusCode.OK, "data: [DONE]\n\n")));

        Assert.Equal("Gemini boş yanıt döndürdü.", events.Single(e => e.Kind == ProviderEventKind.Error).Text);
        Assert.DoesNotContain(events, e => e.Kind == ProviderEventKind.Usage);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "Anahtarı Ayarlar'dan kontrol et")]
    [InlineData(HttpStatusCode.Unauthorized, "Anahtarı Ayarlar'dan kontrol et")]
    [InlineData(HttpStatusCode.Forbidden, "Anahtarı Ayarlar'dan kontrol et")]
    [InlineData(HttpStatusCode.NotFound, "model adı bulunamadı")]
    [InlineData(HttpStatusCode.TooManyRequests, "kotası doldu")]
    public async Task Hata_mesajlari_anlasilir_ve_anahtarsiz(HttpStatusCode status, string expected)
    {
        var provider = Gemini(new FakeHandler(status, $$$"""{"error":{"message":"hata {{{FakeKey}}}"}}"""));
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => Run(provider));
        var message = ProviderFactory.FriendlyError(provider, ex);

        Assert.Contains(expected, message);
        Assert.DoesNotContain(FakeKey, message);
    }

    [Fact]
    public void Eski_ayar_dosyasinda_Gemini_kapali_gelir_ve_anahtar_sifreli_kalir()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ork-settings-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """{"Claude":{"Enabled":true,"Backend":"Cli"}}""");
            var settings = OrkSettings.Load(path);
            Assert.False(settings.Gemini.Enabled);
            Assert.Equal(ProviderBackend.Api, settings.Gemini.Backend);
            Assert.Equal("gemini-4-hydrogen", settings.Gemini.ApiModel);
            Assert.DoesNotContain(ProviderIds.Gemini, ProviderFactory.CreateAll(settings).Keys);

            File.WriteAllText(path, """{"Gemini":{"Enabled":true,"Backend":"Cli"}}""");
            settings = OrkSettings.Load(path);
            Assert.Equal("gemini-4-hydrogen", settings.Gemini.ApiModel);
            Assert.Equal("API", ProviderFactory.Create(ProviderIds.Gemini, settings).Backend);

            settings.SetApiKey(ProviderIds.Gemini, FakeKey);
            settings.Save(path);
            if (OperatingSystem.IsWindows())
                Assert.DoesNotContain(FakeKey, File.ReadAllText(path));
            Assert.Equal(FakeKey, OrkSettings.Load(path).GetApiKey(ProviderIds.Gemini));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Bilinmeyen_kimlik_ve_Gemini_kurulumu_hata_verir()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new OrkSettings().For("baska"));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProviderFactory.SetupFor(ProviderIds.Gemini));
    }
}

public class SettingsTests
{
    [Fact]
    public void Api_anahtari_sifreli_saklanir_ve_okunur()
    {
        var s = new OrkSettings();
        s.SetApiKey(ProviderIds.Claude, "sk-ant-deneme");
        Assert.NotNull(s.Claude.ApiKeyProtected);
        Assert.Equal("sk-ant-deneme", s.GetApiKey(ProviderIds.Claude));

        var path = Path.Combine(Path.GetTempPath(), $"ork-settings-{Guid.NewGuid():N}.json");
        try
        {
            s.Save(path);
            if (OperatingSystem.IsWindows())
                Assert.DoesNotContain("sk-ant-deneme", File.ReadAllText(path));
            Assert.Equal("sk-ant-deneme", OrkSettings.Load(path).GetApiKey(ProviderIds.Claude));
        }
        finally { File.Delete(path); }
    }
}
