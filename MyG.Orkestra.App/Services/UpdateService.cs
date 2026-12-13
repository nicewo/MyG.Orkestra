using System.IO;
using System.Net.Http;
using Velopack;
using Velopack.Sources;

namespace MyG.Orkestra.App.Services;

/// <summary>
/// GitHub Releases üzerinden otomatik güncelleme (Velopack). İnternet yoksa ya da program kurulum dışı
/// (Visual Studio / dotnet run) çalışıyorsa sessizce hiçbir şey yapmaz.
/// </summary>
public sealed class UpdateService
{
    public const string RepositoryUrl = "https://github.com/nicewo/MyG.Orkestra";

    private readonly UpdateManager _manager = new(new GithubSource(RepositoryUrl, accessToken: null, prerelease: false));
    private UpdateInfo? _pending;

    public bool IsInstalled => _manager.IsInstalled;

    public string CurrentVersion =>
        _manager.CurrentVersion?.ToString() ?? typeof(UpdateService).Assembly.GetName().Version?.ToString(3) ?? "?";

    public string? PendingVersion => _pending?.TargetFullRelease.Version.ToString();

    /// <summary>Yeni sürüm varsa indirir. Sonucu kullanıcıya gösterilecek kısa metin olarak döner.</summary>
    public async Task<(bool Ready, string Message)> CheckAndDownloadAsync()
    {
        if (!IsInstalled)
            return (false, "Geliştirme derlemesi: güncelleme yalnızca kurulu programda çalışır.");
        if (_pending is not null)
            return (true, $"v{PendingVersion} indirildi. Yeniden başlatınca kurulur.");

        try
        {
            var info = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
            if (info is null)
                return (false, $"Güncel sürüm kullanılıyor (v{CurrentVersion}).");

            await _manager.DownloadUpdatesAsync(info).ConfigureAwait(false);
            _pending = info;
            return (true, $"v{PendingVersion} indirildi. Yeniden başlatınca kurulur.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            return (false, "Güncelleme denetlenemedi (internet yok olabilir).");
        }
        catch (Exception ex)
        {
            return (false, "Güncelleme hatası: " + ex.Message);
        }
    }

    public void ApplyAndRestart()
    {
        if (_pending is not null)
            _manager.ApplyUpdatesAndRestart(_pending);
    }

    /// <summary>Program kapanınca indirilen sürümü sessizce kurar (yeniden başlatmadan).</summary>
    public void ApplyOnExit()
    {
        if (_pending is not null)
            _manager.WaitExitThenApplyUpdates(_pending, silent: true, restart: false);
    }
}
