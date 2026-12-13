using System.Runtime.CompilerServices;
using System.Text.Json;
using MyG.Orkestra.Core;

namespace MyG.Orkestra.Providers.Cli;

/// <summary>
/// ChatGPT aboneliğini resmi Codex CLI'si (codex exec) üzerinden kullanır. Salt okunur sandbox,
/// boş çalışma klasörü ve kalıcı oturum kaydı olmadan çalışır.
/// </summary>
public sealed class CodexCliProvider(ProviderSettings settings, string workDirectory) : IOrkProvider
{
    public string Id => ProviderIds.OpenAi;
    public string DisplayName => "GPT";
    public string Backend => "Abonelik (CLI)";
    public string ModelLabel => string.IsNullOrWhiteSpace(settings.CliModel) ? "varsayılan" : settings.CliModel;

    public static IEnumerable<string> KnownLocations()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Path.Combine(appData, "npm", "codex.cmd");
        yield return Path.Combine(home, ".local", "bin", "codex.exe");
        yield return Path.Combine(home, ".local", "bin", "codex");
    }

    public string? Executable => CliProcess.Locate("codex", settings.CliPath, KnownLocations());

    public async Task<ProviderStatus> CheckAsync(CancellationToken cancellationToken = default)
    {
        var exe = Executable;
        if (exe is null)
            return new(false, "codex bulunamadı");
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            var psi = CliProcess.CreateStartInfo(exe, ["--version"], workDirectory);
            string? version = null;
            await foreach (var line in CliProcess.RunLinesAsync(psi, "", cts.Token))
                version ??= line.Trim();
            return new(true, version?.Replace("codex-cli", "codex").Trim() ?? "hazır");
        }
        catch (Exception ex)
        {
            return new(false, "çalışmadı: " + ex.Message);
        }
    }

    public IReadOnlyList<string> BuildArguments()
    {
        var args = new List<string>
        {
            "exec",
            "--json",
            "--color", "never",
            "--skip-git-repo-check",
            "--ephemeral",
            "--sandbox", "read-only",
            "--cd", workDirectory
        };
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

        Directory.CreateDirectory(workDirectory);
        var psi = CliProcess.CreateStartInfo(exe, BuildArguments(), workDirectory);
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

    private static string Friendly(string message)
    {
        if (message.Contains("401", StringComparison.Ordinal) || message.Contains("Not logged in", StringComparison.OrdinalIgnoreCase))
            return message + "\nAbonelik girişi gerekiyor olabilir: PowerShell'de `codex login` çalıştır.";
        if (message.Contains("usage limit", StringComparison.OrdinalIgnoreCase) || message.Contains("429", StringComparison.Ordinal))
            return message + "\nAbonelik kullanım limitine ulaşılmış olabilir.";
        return message;
    }
}
