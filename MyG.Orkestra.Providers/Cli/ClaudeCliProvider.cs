using System.Runtime.CompilerServices;
using System.Text.Json;
using MyG.Orkestra.Core;

namespace MyG.Orkestra.Providers.Cli;

/// <summary>
/// Claude aboneliğini resmi Claude Code CLI'si (claude -p) üzerinden kullanır.
/// Sohbet modunda hafif çalışır: araç yok, MCP yok, ayar/CLAUDE.md yüklenmez, oturum diske yazılmaz,
/// Claude Code'un uzun kodlama sistem talimatı yerine Orkestra'nın kısa talimatı kullanılır.
/// </summary>
public sealed class ClaudeCliProvider(ProviderSettings settings, double maxBudgetUsd, string workDirectory) : IOrkProvider
{
    public string Id => ProviderIds.Claude;
    public string DisplayName => "Claude";
    public string Backend => "Abonelik (CLI)";
    public string ModelLabel => string.IsNullOrWhiteSpace(settings.CliModel) ? "varsayılan" : settings.CliModel;

    public static IEnumerable<string> KnownLocations()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        yield return Path.Combine(home, ".local", "bin", "claude.exe");   // resmi Windows kurulumu
        yield return Path.Combine(appData, "npm", "claude.cmd");          // npm -g kurulumu
        yield return Path.Combine(home, ".local", "bin", "claude");        // Linux/macOS
    }

    public string? Executable => CliProcess.Locate("claude", settings.CliPath, KnownLocations());

    public async Task<ProviderStatus> CheckAsync(CancellationToken cancellationToken = default)
    {
        var exe = Executable;
        if (exe is null)
            return new(false, "claude bulunamadı");
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            var psi = CliProcess.CreateStartInfo(exe, ["--version"], workDirectory);
            string? version = null;
            await foreach (var line in CliProcess.RunLinesAsync(psi, "", cts.Token))
                version ??= line.Trim();
            return new(true, version is null ? "hazır" : version.Replace("(Claude Code)", "").Trim());
        }
        catch (Exception ex)
        {
            return new(false, "çalışmadı: " + ex.Message);
        }
    }

    public IReadOnlyList<string> BuildArguments(string systemPromptFile)
    {
        var args = new List<string>
        {
            "-p",
            "--output-format", "stream-json",
            "--verbose",
            "--include-partial-messages",
            "--tools", "",
            "--strict-mcp-config",
            "--setting-sources", "",
            "--disable-slash-commands",
            "--no-session-persistence",
            "--system-prompt-file", systemPromptFile
        };
        if (!string.IsNullOrWhiteSpace(settings.CliModel))
            args.AddRange(["--model", settings.CliModel.Trim()]);
        if (maxBudgetUsd > 0)
            args.AddRange(["--max-budget-usd", maxBudgetUsd.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        return args;
    }

    public async IAsyncEnumerable<ProviderEvent> StreamAsync(ProviderRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var exe = Executable ?? throw new InvalidOperationException(
            "Claude Code (claude) bulunamadı. PowerShell'de kurup bir kez giriş yap:\n" +
            "irm https://claude.ai/install.ps1 | iex\nclaude");

        Directory.CreateDirectory(workDirectory);
        var promptFile = Path.Combine(workDirectory, $"sistem-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(promptFile, request.SystemPrompt, cancellationToken);
        try
        {
            var psi = CliProcess.CreateStartInfo(exe, BuildArguments(promptFile), workDirectory);
            // Ortamda ANTHROPIC_API_KEY varsa Claude Code abonelik yerine API'den ücretlendirir; abonelik modunda kaldır.
            psi.Environment.Remove("ANTHROPIC_API_KEY");
            psi.Environment.Remove("ANTHROPIC_AUTH_TOKEN");

            var parser = new ClaudeStreamParser();
            await foreach (var line in CliProcess.RunLinesAsync(psi, request.ToTranscript(includeSystemPrompt: false), cancellationToken))
            {
                foreach (var ev in parser.Parse(line))
                    yield return ev;
            }
        }
        finally
        {
            try { File.Delete(promptFile); } catch { /* önemsiz */ }
        }
    }
}

/// <summary>claude -p --output-format stream-json --include-partial-messages çıktısını olaylara çevirir.</summary>
public sealed class ClaudeStreamParser
{
    private bool _sawDelta;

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
        switch (Str(root, "type"))
        {
            case "system":
                switch (Str(root, "subtype"))
                {
                    case "init" when Str(root, "model") is { } model:
                        yield return ProviderEvent.ModelName(model);
                        break;
                    case "api_retry":
                        yield return ProviderEvent.Status($"Claude yeniden deniyor ({Num(root, "attempt")}/{Num(root, "max_retries")}) · {Str(root, "error")}");
                        break;
                }
                break;

            case "stream_event":
                if (root.TryGetProperty("event", out var ev) && Str(ev, "type") == "content_block_delta"
                    && ev.TryGetProperty("delta", out var delta) && Str(delta, "type") == "text_delta"
                    && Str(delta, "text") is { Length: > 0 } text)
                {
                    _sawDelta = true;
                    yield return ProviderEvent.Delta(text);
                }
                break;

            case "assistant":
            {
                // Akış parçaları geldiyse tam mesaj tekrar eklenmez; gelmediyse (eski sürüm vb.) buradan alınır.
                // API hata mesajları ("Authentication error" gibi) cevap metni sayılmaz; result satırı hatayı bildirir.
                var isApiError = root.TryGetProperty("is_api_error_message", out var apiErr) && apiErr.ValueKind == JsonValueKind.True;
                if (!_sawDelta && !isApiError && root.TryGetProperty("message", out var message))
                {
                    var full = string.Concat(TextParts(message));
                    if (full.Length > 0) yield return ProviderEvent.Snapshot(full);
                }
                break;
            }

            case "result":
            {
                var isError = root.TryGetProperty("is_error", out var e) && e.ValueKind == JsonValueKind.True;
                var usage = root.TryGetProperty("usage", out var u) ? u : default;
                yield return new ProviderEvent(ProviderEventKind.Usage)
                {
                    InputTokens = Sum(usage, "input_tokens", "cache_creation_input_tokens", "cache_read_input_tokens"),
                    OutputTokens = Sum(usage, "output_tokens"),
                    CachedTokens = Sum(usage, "cache_read_input_tokens"),
                    CostUsd = root.TryGetProperty("total_cost_usd", out var cost) && cost.ValueKind == JsonValueKind.Number ? cost.GetDouble() : null
                };
                if (isError)
                {
                    var msg = Str(root, "result");
                    if (string.IsNullOrWhiteSpace(msg)) msg = Str(root, "subtype") ?? "bilinmeyen hata";
                    if (Str(root, "api_error_type") == "authentication_error" || msg.Contains("login", StringComparison.OrdinalIgnoreCase))
                        msg += "\nAbonelik girişi gerekiyor olabilir: PowerShell'de `claude` yazıp giriş yap.";
                    yield return ProviderEvent.Error("Claude: " + msg);
                }
                else if (!_sawDelta && Str(root, "result") is { Length: > 0 } result)
                {
                    yield return ProviderEvent.Snapshot(result);
                }
                break;
            }
        }
    }

    private static IEnumerable<string> TextParts(JsonElement message)
    {
        if (!message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            yield break;
        foreach (var part in content.EnumerateArray())
            if (Str(part, "type") == "text" && Str(part, "text") is { } t)
                yield return t;
    }

    internal static string? Str(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    internal static string Num(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetRawText() : "?";

    internal static long? Sum(JsonElement el, params string[] names)
    {
        if (el.ValueKind != JsonValueKind.Object) return null;
        long? total = null;
        foreach (var name in names)
            if (el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n))
                total = (total ?? 0) + n;
        return total;
    }
}
