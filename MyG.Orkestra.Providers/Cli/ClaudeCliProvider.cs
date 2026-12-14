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

    public async Task<ProviderStatus> CheckAsync(CancellationToken cancellationToken = default) =>
        (await new ClaudeSetup().CheckAsync(Executable, cancellationToken)).ToStatus();

    public IReadOnlyList<string> BuildArguments(string systemPromptFile, Workspace? workspace = null)
    {
        var ws = workspace ?? Workspace.None;
        var tools = new List<string>();
        if (ws.HasFolder) tools.AddRange(["Read", "Glob", "Grep"]);
        if (ws.HasFolder && ws.Access == FolderAccess.Yazma) tools.AddRange(["Edit", "Write"]);
        if (ws.Internet) tools.AddRange(["WebSearch", "WebFetch"]);

        var args = new List<string>
        {
            "-p",
            "--output-format", "stream-json",
            "--verbose",
            "--include-partial-messages",
            // Kabuk (Bash) hiçbir zaman verilmez; boş liste = araç yok.
            "--tools", string.Join(",", tools),
            "--strict-mcp-config",
            "--setting-sources", "",
            "--disable-slash-commands",
            "--no-session-persistence",
            // Arka planda onay verecek kimse yok: izin isteyen her şey (ör. klasör dışı okuma) otomatik reddedilir.
            "--permission-prompts", "none",
            "--system-prompt-file", systemPromptFile
        };
        if (ws.Internet)
            args.AddRange(["--allowedTools", "WebSearch,WebFetch"]);
        if (ws.HasFolder && ws.Access == FolderAccess.Yazma)
            args.AddRange(["--permission-mode", "acceptEdits"]); // düzenlemeler yalnızca çalışma klasöründe otomatik kabul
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

        var ws = request.Workspace;
        if (ws.HasFolder && !Directory.Exists(ws.Folder))
            throw new DirectoryNotFoundException($"Çalışma klasörü bulunamadı: {ws.Folder}");
        // Klasör erişimi varsa Claude o klasörde çalışır (göreli yollar ve izin sınırı oraya göre).
        var cwd = ws.HasFolder ? ws.Folder! : workDirectory;

        Directory.CreateDirectory(workDirectory);
        var promptFile = Path.Combine(workDirectory, $"sistem-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(promptFile, request.SystemPrompt, cancellationToken);
        try
        {
            var psi = CliProcess.CreateStartInfo(exe, BuildArguments(promptFile, ws), cwd);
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
    private bool _textInTurn;
    private bool _anyText;
    private readonly Dictionary<string, string> _toolNames = [];
    private readonly HashSet<string> _reportedTools = [];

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
                if (!root.TryGetProperty("event", out var ev)) break;
                if (Str(ev, "type") == "message_start")
                {
                    _textInTurn = false; // araç kullanımından sonra yeni bir yanıt turu başlıyor
                }
                else if (Str(ev, "type") == "content_block_delta"
                    && ev.TryGetProperty("delta", out var delta) && Str(delta, "type") == "text_delta"
                    && Str(delta, "text") is { Length: > 0 } text)
                {
                    _sawDelta = true;
                    if (_anyText && !_textInTurn)
                        yield return ProviderEvent.Delta("\n\n");
                    _textInTurn = _anyText = true;
                    yield return ProviderEvent.Delta(text);
                }
                break;

            case "user":
                // Araç sonuçları: reddedilen / hata veren işlemleri göster.
                if (root.TryGetProperty("message", out var userMsg) && userMsg.TryGetProperty("content", out var parts)
                    && parts.ValueKind == JsonValueKind.Array)
                {
                    foreach (var part in parts.EnumerateArray())
                    {
                        if (Str(part, "type") != "tool_result" || !(part.TryGetProperty("is_error", out var isErr) && isErr.ValueKind == JsonValueKind.True))
                            continue;
                        var name = Str(part, "tool_use_id") is { } id && _toolNames.TryGetValue(id, out var n) ? n : "işlem";
                        yield return ProviderEvent.Act($"⛔ {name} yapılamadı (izin yok veya hata)");
                    }
                }
                break;

            case "assistant":
            {
                // Akış parçaları geldiyse tam mesaj tekrar eklenmez; gelmediyse (eski sürüm vb.) buradan alınır.
                // API hata mesajları ("Authentication error" gibi) cevap metni sayılmaz; result satırı hatayı bildirir.
                var isApiError = root.TryGetProperty("is_api_error_message", out var apiErr) && apiErr.ValueKind == JsonValueKind.True;
                if (!root.TryGetProperty("message", out var message)) break;
                foreach (var act in ToolUses(message))
                    yield return act;
                if (!_sawDelta && !isApiError)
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

    /// <summary>assistant mesajındaki tool_use bloklarını okunur işlem satırlarına çevirir.</summary>
    private IEnumerable<ProviderEvent> ToolUses(JsonElement message)
    {
        if (!message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            yield break;
        foreach (var part in content.EnumerateArray())
        {
            if (Str(part, "type") != "tool_use") continue;
            var id = Str(part, "id") ?? Guid.NewGuid().ToString();
            if (!_reportedTools.Add(id)) continue;
            var name = Str(part, "name") ?? "araç";
            _toolNames[id] = name;
            var input = part.TryGetProperty("input", out var i) ? i : default;
            yield return ProviderEvent.Act(Describe(name, input));
        }
    }

    internal static string Describe(string tool, JsonElement input)
    {
        string? Arg(string n) => input.ValueKind == JsonValueKind.Object ? Str(input, n) : null;
        static string Short(string? path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            var trimmed = path.TrimEnd('/', '\\');
            var name = trimmed[(trimmed.LastIndexOfAny(['/', '\\']) + 1)..]; // Windows ve Unix ayracı
            return name.Length > 0 ? name : path;
        }
        return tool switch
        {
            "Read" => $"📄 Okudu: {Short(Arg("file_path"))}",
            "Glob" => $"🗂 Dosya aradı: {Arg("pattern")}",
            "Grep" => $"🔍 İçerik aradı: {Arg("pattern")}",
            "Edit" => $"✏️ Değiştirdi: {Short(Arg("file_path"))}",
            "Write" => $"📝 Yazdı: {Short(Arg("file_path"))}",
            "WebSearch" => $"🌐 Web araması: {Arg("query")}",
            "WebFetch" => $"🌐 Sayfa okudu: {Arg("url")}",
            _ => $"⚙ {tool}"
        };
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
