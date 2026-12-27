using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyG.Orkestra.Core;

namespace MyG.Orkestra.Providers;

public enum ProviderBackend
{
    /// <summary>Kullanıcının aboneliği; resmi CLI (claude / codex) arka planda çalıştırılır.</summary>
    Cli,
    /// <summary>API anahtarı ile token başına ücretli kullanım.</summary>
    Api
}

public sealed class ProviderSettings
{
    public bool Enabled { get; set; } = true;
    public ProviderBackend Backend { get; set; } = ProviderBackend.Cli;
    /// <summary>CLI modeli. Claude için "sonnet", "opus", "haiku" takma adları geçerli. Boşsa CLI varsayılanı.</summary>
    public string CliModel { get; set; } = "";
    /// <summary>Boşsa PATH ve bilinen kurulum klasörleri aranır.</summary>
    public string CliPath { get; set; } = "";
    public string ApiModel { get; set; } = "";
    /// <summary>DPAPI (CurrentUser) ile şifrelenmiş API anahtarı, Base64.</summary>
    public string? ApiKeyProtected { get; set; }
}

/// <summary>
/// Uygulama ayarları: %LOCALAPPDATA%\MyGTech\Orkestra\settings.json.
/// API anahtarları dosyada yalnızca Windows DPAPI ile şifreli durur; başka kullanıcı/bilgisayar çözemez.
/// </summary>
public sealed class OrkSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public ProviderSettings Claude { get; set; } = new() { CliModel = "sonnet", ApiModel = "claude-sonnet-5-5" };
    public ProviderSettings OpenAi { get; set; } = new() { ApiModel = "gpt-6-astra" };
    /// <summary>Gemini yalnız API anahtarıyla çalışır. Populate: dosyada eksik kalan alanlar bu varsayılanlarda kalır.</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public ProviderSettings Gemini { get; set; } = new() { Enabled = false, Backend = ProviderBackend.Api, ApiModel = "gemini-4-hydrogen" };
    public ChatMode DefaultMode { get; set; } = ChatMode.Orkestra;
    public string DefaultPrimary { get; set; } = ProviderIds.Claude;
    /// <summary>Yeni oturumlarda internet (web araması / sayfa okuma) açık başlasın mı.</summary>
    public bool DefaultInternet { get; set; } = true;
    /// <summary>Her istekte gönderilecek en fazla geçmiş mesaj sayısı (token tasarrufu).</summary>
    public int MaxHistoryMessages { get; set; } = HistoryBuilder.DefaultMaxMessages;
    /// <summary>Claude CLI tek istekte bu tutarı aşamaz (--max-budget-usd). 0 = sınır yok.</summary>
    public double ClaudeMaxBudgetUsdPerRequest { get; set; } = 1.0;

    public ProviderSettings For(string providerId) => providerId switch
    {
        ProviderIds.Claude => Claude,
        ProviderIds.OpenAi => OpenAi,
        ProviderIds.Gemini => Gemini,
        _ => throw new ArgumentOutOfRangeException(nameof(providerId), providerId, "Bilinmeyen sağlayıcı.")
    };

    public static string DefaultPath => Path.Combine(SessionStore.DefaultDirectory, "settings.json");

    public static OrkSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
            {
                var settings = JsonSerializer.Deserialize<OrkSettings>(File.ReadAllText(path), JsonOptions) ?? new OrkSettings();
                settings.Gemini.Backend = ProviderBackend.Api; // Gemini'nin CLI modu yok.
                return settings;
            }
        }
        catch (JsonException)
        {
            // Bozuk ayar dosyası: varsayılanlarla aç, eskisini yedekle.
            File.Move(path, path + $".corrupt-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: true);
        }
        return new OrkSettings();
    }

    public void Save(string? path = null) =>
        AtomicFile.WriteAllText(path ?? DefaultPath, JsonSerializer.Serialize(this, JsonOptions));

    /// <summary>
    /// Kayıtlı API anahtarı; yoksa ilgili ortam değişkeni (eski sürüm anahtarı OPENAI_API_KEY'e yazıyordu).
    /// </summary>
    public string? GetApiKey(string providerId)
    {
        var stored = SecretProtector.Unprotect(For(providerId).ApiKeyProtected);
        if (!string.IsNullOrWhiteSpace(stored))
            return stored;
        var envName = providerId switch
        {
            ProviderIds.Claude => "ANTHROPIC_API_KEY",
            ProviderIds.Gemini => "GEMINI_API_KEY",
            _ => "OPENAI_API_KEY"
        };
        var env = Environment.GetEnvironmentVariable(envName);
        return string.IsNullOrWhiteSpace(env) ? null : env;
    }

    public void SetApiKey(string providerId, string? apiKey) =>
        For(providerId).ApiKeyProtected = string.IsNullOrWhiteSpace(apiKey) ? null : SecretProtector.Protect(apiKey.Trim());
}

public static class SecretProtector
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("MyGTech.Orkestra.v1");

    public static string Protect(string secret)
    {
        var bytes = Encoding.UTF8.GetBytes(secret);
        var data = OperatingSystem.IsWindows()
            ? ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser)
            : bytes; // Windows dışı yalnızca testler içindir.
        return Convert.ToBase64String(data);
    }

    public static string? Unprotect(string? protectedValue)
    {
        if (string.IsNullOrWhiteSpace(protectedValue))
            return null;
        try
        {
            var data = Convert.FromBase64String(protectedValue);
            var bytes = OperatingSystem.IsWindows()
                ? ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser)
                : data;
            return Encoding.UTF8.GetString(bytes);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null; // Başka kullanıcı/bilgisayarda şifrelenmiş: anahtar yeniden girilmeli.
        }
    }
}
