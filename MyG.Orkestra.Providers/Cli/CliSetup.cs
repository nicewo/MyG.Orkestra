using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyG.Orkestra.Core;

namespace MyG.Orkestra.Providers.Cli;

public enum CliState
{
    /// <summary>Program bulunamadı; kurulması gerekiyor.</summary>
    Missing,
    /// <summary>Kurulu ama abonelik girişi yapılmamış.</summary>
    NotLoggedIn,
    /// <summary>Kurulu ve giriş yapılmış.</summary>
    Ready,
    /// <summary>Çalıştırılamadı.</summary>
    Error
}

public sealed record CliHealth(CliState State, string Summary, string? Version = null)
{
    public ProviderStatus ToStatus() => new(State == CliState.Ready, Summary, State switch
    {
        CliState.Missing => ProviderAction.Install,
        CliState.NotLoggedIn => ProviderAction.Login,
        _ => ProviderAction.None
    });
}

/// <summary>Claude Code / Codex CLI'lerini kurar, giriş durumunu denetler, giriş penceresini açar.</summary>
public interface ICliSetup
{
    string Name { get; }
    Task<CliHealth> CheckAsync(string? executable, CancellationToken cancellationToken = default);
    Task InstallAsync(IProgress<string> progress, CancellationToken cancellationToken = default);
    /// <summary>Resmi giriş akışını kullanıcının göreceği ayrı bir konsol penceresinde başlatır.</summary>
    void StartLogin(string executable);
}

public static class CliRunner
{
    /// <summary>Kısa bir komutu çalıştırır; (çıkış kodu, stdout) döner.</summary>
    public static async Task<(int ExitCode, string Output)> RunAsync(string exe, IEnumerable<string> args, string workDir,
        TimeSpan timeout, Action<ProcessStartInfo>? configure = null, CancellationToken cancellationToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        var psi = CliProcess.CreateStartInfo(exe, args, workDir);
        configure?.Invoke(psi);
        var output = new System.Text.StringBuilder();
        try
        {
            await foreach (var line in CliProcess.RunLinesAsync(psi, "", cts.Token))
                output.AppendLine(line);
            return (0, output.ToString());
        }
        catch (CliExitException ex)
        {
            return (ex.ExitCode, output.ToString() + ex.StdErr);
        }
    }

    public static void StartVisibleConsole(string exe, params string[] args)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = ProviderFactory.WorkDirectory };
        foreach (var a in args) psi.ArgumentList.Add(a);
        Directory.CreateDirectory(ProviderFactory.WorkDirectory);
        Process.Start(psi);
    }
}

// =====================================================================================================
// Claude Code
// =====================================================================================================

/// <summary>
/// Claude Code'u Anthropic'in resmi Windows betiğiyle kurar (irm https://claude.ai/install.ps1 | iex).
/// Betik indirdiği claude.exe'nin SHA-256'sını kendisi doğrular; kurulum %USERPROFILE%\.local\bin altına olur,
/// yönetici yetkisi gerekmez ve Claude Code kendini güncel tutar.
/// </summary>
public sealed class ClaudeSetup : ICliSetup
{
    public const string InstallScriptUrl = "https://claude.ai/install.ps1";

    public string Name => "Claude Code";

    public async Task<CliHealth> CheckAsync(string? executable, CancellationToken cancellationToken = default)
    {
        if (executable is null)
            return new(CliState.Missing, "Claude Code kurulu değil");

        try
        {
            var dir = ProviderFactory.WorkDirectory;
            var (_, versionOut) = await CliRunner.RunAsync(executable, ["--version"], dir, TimeSpan.FromSeconds(20), cancellationToken: cancellationToken);
            var version = versionOut.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Replace("(Claude Code)", "").Trim();

            var (code, json) = await CliRunner.RunAsync(executable, ["auth", "status", "--json"], dir, TimeSpan.FromSeconds(20),
                psi => { psi.Environment.Remove("ANTHROPIC_API_KEY"); psi.Environment.Remove("ANTHROPIC_AUTH_TOKEN"); }, cancellationToken);
            var loggedIn = ParseLoggedIn(json) ?? code == 0;
            return loggedIn
                ? new(CliState.Ready, version ?? "hazır", version)
                : new(CliState.NotLoggedIn, "Abonelik girişi yapılmamış", version);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new(CliState.Error, "çalışmadı: " + ex.Message);
        }
    }

    /// <summary>claude auth status --json çıktısındaki loggedIn alanı.</summary>
    public static bool? ParseLoggedIn(string output)
    {
        var start = output.IndexOf('{');
        var end = output.LastIndexOf('}');
        if (start < 0 || end <= start) return null;
        try
        {
            using var doc = JsonDocument.Parse(output[start..(end + 1)]);
            return doc.RootElement.TryGetProperty("loggedIn", out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? v.GetBoolean()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task InstallAsync(IProgress<string> progress, CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Otomatik kurulum yalnızca Windows'ta.");

        progress.Report("Claude Code indiriliyor (resmi kurulum betiği)…");
        var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var (code, output) = await CliRunner.RunAsync(powershell,
            ["-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", $"irm {InstallScriptUrl} | iex"],
            ProviderFactory.WorkDirectory, TimeSpan.FromMinutes(10), cancellationToken: cancellationToken);

        var exe = ClaudeCliProvider.KnownLocations().FirstOrDefault(File.Exists);
        if (code != 0 || exe is null)
        {
            var tail = string.Join(" ", output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(3));
            throw new InvalidOperationException($"Claude Code kurulamadı (çıkış {code}). {tail}");
        }
        progress.Report("Claude Code kuruldu.");
    }

    public void StartLogin(string executable) => CliRunner.StartVisibleConsole(executable, "auth", "login", "--claudeai");
}

// =====================================================================================================
// Codex
// =====================================================================================================

/// <summary>
/// Codex CLI'yi Node.js gerektirmeden kurar: OpenAI'nin npm'de yayınladığı Windows'a özel paket
/// (@openai/codex@&lt;sürüm&gt;-win32-x64) kayıt deposundan indirilir, SHA-512 bütünlüğü doğrulanır ve
/// %LOCALAPPDATA%\MyGTech\Orkestra\araclar\codex\&lt;sürüm&gt; altına açılır. Yeni sürüm gelince yanına kurulur,
/// current.txt ile geçilir; eski sürüm klasörü silinir.
/// </summary>
public sealed class CodexSetup(HttpClient? http = null, string? registryBase = null, string? installRoot = null) : ICliSetup
{
    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromMinutes(15) };
    private readonly HttpClient _http = http ?? SharedHttp;
    private readonly string _registry = (registryBase ?? "https://registry.npmjs.org").TrimEnd('/');

    public string Name => "Codex CLI";

    public string InstallRoot { get; } = installRoot ?? DefaultInstallRoot;

    public static string DefaultInstallRoot => Path.Combine(SessionStore.DefaultDirectory, "araclar", "codex");

    /// <summary>"win32-x64" / "win32-arm64".</summary>
    public static string PlatformTag => RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "win32-arm64" : "win32-x64";

    /// <summary>Orkestra'nın kurduğu codex.exe (varsa).</summary>
    public string? ManagedExecutable => FindManaged(InstallRoot);

    public string? ManagedVersion
    {
        get
        {
            var current = Path.Combine(InstallRoot, "current.txt");
            return File.Exists(current) ? File.ReadAllText(current).Trim() : null;
        }
    }

    public static string? FindManaged(string root)
    {
        var current = Path.Combine(root, "current.txt");
        if (!File.Exists(current)) return null;
        var dir = Path.Combine(root, File.ReadAllText(current).Trim());
        var manifest = Path.Combine(dir, "codex-package.json");
        if (!File.Exists(manifest)) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
            var entry = doc.RootElement.GetProperty("entrypoint").GetString();
            if (string.IsNullOrWhiteSpace(entry)) return null;
            var exe = Path.GetFullPath(Path.Combine(dir, entry));
            return exe.StartsWith(Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase) && File.Exists(exe) ? exe : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or IOException)
        {
            return null;
        }
    }

    public async Task<CliHealth> CheckAsync(string? executable, CancellationToken cancellationToken = default)
    {
        if (executable is null)
            return new(CliState.Missing, "Codex CLI kurulu değil");
        try
        {
            var dir = ProviderFactory.WorkDirectory;
            var (_, versionOut) = await CliRunner.RunAsync(executable, ["--version"], dir, TimeSpan.FromSeconds(20), cancellationToken: cancellationToken);
            var version = versionOut.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Replace("codex-cli", "").Trim();
            var (code, _) = await CliRunner.RunAsync(executable, ["login", "status"], dir, TimeSpan.FromSeconds(20),
                psi => { psi.Environment.Remove("OPENAI_API_KEY"); psi.Environment.Remove("CODEX_API_KEY"); }, cancellationToken);
            return code == 0
                ? new(CliState.Ready, "codex " + (version ?? "hazır"), version)
                : new(CliState.NotLoggedIn, "ChatGPT girişi yapılmamış", version);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new(CliState.Error, "çalışmadı: " + ex.Message);
        }
    }

    /// <summary>Kayıt deposundaki en son Windows paketi.</summary>
    public async Task<NpmManifest> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        var manifest = await _http.GetFromJsonAsync($"{_registry}/@openai/codex/{PlatformTag}", CliJsonContext.Default.NpmManifest, cancellationToken)
                       ?? throw new InvalidOperationException("npm kayıt deposundan Codex sürüm bilgisi alınamadı.");
        if (manifest.Dist?.Tarball is null || manifest.Dist.Integrity is null || !manifest.Version.EndsWith(PlatformTag, StringComparison.Ordinal))
            throw new InvalidOperationException("Codex paket bilgisi beklenen biçimde değil.");
        return manifest;
    }

    /// <summary>Kurulu sürüm en son sürümden eskiyse true.</summary>
    public async Task<(bool Available, string Latest)> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        var latest = await GetLatestAsync(cancellationToken);
        return (ManagedVersion != latest.Version, latest.Version);
    }

    public async Task InstallAsync(IProgress<string> progress, CancellationToken cancellationToken = default)
    {
        progress.Report("Codex sürüm bilgisi alınıyor…");
        var latest = await GetLatestAsync(cancellationToken);
        if (ManagedVersion == latest.Version && ManagedExecutable is not null)
        {
            progress.Report($"Codex {latest.Version} zaten kurulu.");
            return;
        }

        Directory.CreateDirectory(InstallRoot);
        var tarball = Path.Combine(InstallRoot, $"indirme-{Guid.NewGuid():N}.tgz");
        var staging = Path.Combine(InstallRoot, $"acilan-{Guid.NewGuid():N}");
        try
        {
            await DownloadAsync(latest.Dist!.Tarball!, tarball, progress, cancellationToken);

            progress.Report("İndirilen paket doğrulanıyor (SHA-512)…");
            VerifyIntegrity(tarball, latest.Dist.Integrity!);

            progress.Report("Codex açılıyor…");
            await ExtractVendorAsync(tarball, staging, cancellationToken);

            var target = Path.Combine(InstallRoot, latest.Version);
            if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
            Directory.Move(staging, target);

            var previous = ManagedVersion;
            AtomicFile.WriteAllText(Path.Combine(InstallRoot, "current.txt"), latest.Version);
            if (ManagedExecutable is null)
                throw new InvalidOperationException("Paket açıldı ama codex.exe bulunamadı.");

            if (previous is not null && previous != latest.Version)
            {
                try { Directory.Delete(Path.Combine(InstallRoot, previous), recursive: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* çalışıyorsa sonraki kurulumda silinir */ }
            }
            progress.Report($"Codex {latest.Version.Replace("-" + PlatformTag, "")} kuruldu.");
        }
        finally
        {
            try { if (File.Exists(tarball)) File.Delete(tarball); } catch (IOException) { }
            try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); } catch (IOException) { }
        }
    }

    private async Task DownloadAsync(string url, string path, IProgress<string> progress, CancellationToken ct)
    {
        if (!url.StartsWith(_registry + "/", StringComparison.Ordinal))
            throw new InvalidOperationException("Beklenmeyen indirme adresi: " + url);

        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        await using var source = await response.Content.ReadAsStreamAsync(ct);
        await using var file = File.Create(path);
        var buffer = new byte[1 << 16];
        long done = 0;
        var lastReport = -1;
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            await file.WriteAsync(buffer.AsMemory(0, read), ct);
            done += read;
            var percent = total is > 0 ? (int)(done * 100 / total.Value) : -1;
            if (percent != lastReport && (percent % 5 == 0 || percent < 0))
            {
                lastReport = percent;
                progress.Report(percent >= 0
                    ? $"Codex indiriliyor… %{percent} ({done / 1_048_576} / {total!.Value / 1_048_576} MB)"
                    : $"Codex indiriliyor… {done / 1_048_576} MB");
            }
        }
    }

    /// <summary>npm "integrity" alanı (sha512-&lt;base64&gt;) ile dosyayı karşılaştırır.</summary>
    public static void VerifyIntegrity(string path, string integrity)
    {
        const string prefix = "sha512-";
        if (!integrity.StartsWith(prefix, StringComparison.Ordinal))
            throw new InvalidOperationException("Desteklenmeyen bütünlük biçimi: " + integrity);
        var expected = Convert.FromBase64String(integrity[prefix.Length..]);
        using var stream = File.OpenRead(path);
        var actual = SHA512.HashData(stream);
        if (!CryptographicOperations.FixedTimeEquals(expected, actual))
            throw new InvalidOperationException("İndirilen Codex paketi doğrulanamadı (SHA-512 uyuşmuyor). Kurulum iptal edildi.");
    }

    /// <summary>Paketteki package/vendor/&lt;hedef&gt;/ klasörünü hedef klasöre açar (yol dışına çıkan girdileri reddeder).</summary>
    public static async Task ExtractVendorAsync(string tarball, string destination, CancellationToken ct)
    {
        Directory.CreateDirectory(destination);
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        await using var file = File.OpenRead(tarball);
        await using var gzip = new GZipStream(file, CompressionMode.Decompress);
        await using var reader = new TarReader(gzip);
        string? vendorPrefix = null;
        while (await reader.GetNextEntryAsync(copyData: false, ct) is { } entry)
        {
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                continue;
            var name = entry.Name.Replace('\\', '/');
            const string vendor = "package/vendor/";
            if (!name.StartsWith(vendor, StringComparison.Ordinal))
                continue;
            var rest = name[vendor.Length..];
            var slash = rest.IndexOf('/');
            if (slash <= 0) continue;
            vendorPrefix ??= rest[..slash];
            if (rest[..slash] != vendorPrefix) continue;

            var relative = rest[(slash + 1)..];
            var full = Path.GetFullPath(Path.Combine(destination, relative));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Paket güvensiz bir yol içeriyor: " + entry.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await entry.ExtractToFileAsync(full, overwrite: true, ct);
        }
        if (vendorPrefix is null || !File.Exists(Path.Combine(destination, "codex-package.json")))
            throw new InvalidOperationException("Codex paketi beklenen yapıda değil (codex-package.json yok).");
    }

    public void StartLogin(string executable) => CliRunner.StartVisibleConsole(executable, "login");
}

public sealed class NpmManifest
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("dist")] public NpmDist? Dist { get; set; }
}

public sealed class NpmDist
{
    [JsonPropertyName("tarball")] public string? Tarball { get; set; }
    [JsonPropertyName("integrity")] public string? Integrity { get; set; }
}

/// <summary>Derleme zamanı JSON (kırpılmış/AOT derlemelerde de çalışsın).</summary>
[JsonSerializable(typeof(NpmManifest))]
internal sealed partial class CliJsonContext : JsonSerializerContext;
