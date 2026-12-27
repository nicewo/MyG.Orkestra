using MyG.Orkestra.Core;
using MyG.Orkestra.Providers.Api;
using MyG.Orkestra.Providers.Cli;

namespace MyG.Orkestra.Providers;

public static class ProviderFactory
{
    /// <summary>CLI'lerin çalıştırıldığı boş klasör (proje dosyası, CLAUDE.md, git deposu içermez).</summary>
    public static string WorkDirectory => Path.Combine(SessionStore.DefaultDirectory, "cli-calisma");

    public static IOrkProvider Create(string providerId, OrkSettings settings)
    {
        var s = settings.For(providerId);
        if (s.Backend == ProviderBackend.Api)
            return new ChatClientProvider(providerId, s.ApiModel.Trim(), settings.GetApiKey(providerId));

        return providerId == ProviderIds.Claude
            ? new ClaudeCliProvider(s, settings.ClaudeMaxBudgetUsdPerRequest, WorkDirectory)
            : new CodexCliProvider(s, WorkDirectory);
    }

    /// <summary>İlgili CLI'nin kurulum/giriş yardımcısı.</summary>
    public static ICliSetup SetupFor(string providerId) =>
        providerId == ProviderIds.Claude ? new ClaudeSetup() : new CodexSetup();

    /// <summary>Ayarlarda açık olan sağlayıcılar.</summary>
    public static Dictionary<string, IOrkProvider> CreateAll(OrkSettings settings) =>
        // Gemini ayarı ve sağlayıcısı henüz yok (T94); eklenene kadar oluşturulmaz.
        ProviderIds.All.Where(id => id != ProviderIds.Gemini && settings.For(id).Enabled)
            .ToDictionary(id => id, id => Create(id, settings));

    /// <summary>Hata mesajını kullanıcı için anlaşılır hale getirir.</summary>
    public static string FriendlyError(IOrkProvider provider, Exception ex)
    {
        var msg = ex.Message;
        if (ex is TaskCanceledException or OperationCanceledException)
            return "Durduruldu.";
        if (provider.Id == ProviderIds.OpenAi && msg.Contains("Not logged in", StringComparison.OrdinalIgnoreCase))
            return "Codex'e giriş yapılmamış. PowerShell'de `codex login` çalıştırıp ChatGPT hesabınla giriş yap.";
        if (provider.Id == ProviderIds.Claude && (msg.Contains("login", StringComparison.OrdinalIgnoreCase) || msg.Contains("authenticat", StringComparison.OrdinalIgnoreCase)))
            return msg + "\nPowerShell'de `claude` yazıp abonelik hesabınla giriş yap.";
        return $"{provider.DisplayName} ({provider.Backend}): {msg}";
    }
}
