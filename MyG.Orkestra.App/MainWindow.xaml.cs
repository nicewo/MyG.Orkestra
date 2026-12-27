using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MyG.Orkestra.App.Services;
using MyG.Orkestra.Core;
using MyG.Orkestra.Providers;
using MyG.Orkestra.Providers.Cli;

namespace MyG.Orkestra.App;

public partial class MainWindow : Window
{
    private readonly SessionStore _store = SessionStore.CreateDefault();
    private readonly List<OrkSession> _sessions = [];
    private readonly Dictionary<OrkMessage, MessageBubble> _bubbles = [];
    private OrkSettings _settings = OrkSettings.Load();
    private Dictionary<string, IOrkProvider> _providers = [];
    private readonly Dictionary<string, ProviderStatus> _status = [];
    private OrkSession _current = null!;
    private CancellationTokenSource? _cts;
    private bool _isSending;
    private bool _syncingToolbar;
    private readonly UpdateService _updates = new();
    /// <summary>Kurulum / giriş sürerken sağlayıcı kartında gösterilen ilerleme metni.</summary>
    private readonly Dictionary<string, string> _setupProgress = [];
    private readonly HashSet<string> _autoInstallTried = [];

    public MainWindow()
    {
        InitializeComponent();

        var (sessions, warning) = _store.Load();
        _sessions.AddRange(sessions);
        if (_sessions.Count == 0)
            _sessions.Add(NewSession());
        _current = _sessions[0];

        RenderAll();
        _ = RefreshProvidersAsync();
        MessageInput.Focus();

        if (warning is not null)
            Loaded += (_, _) => MessageBox.Show(this, warning, "MyG Orkestra", MessageBoxButton.OK, MessageBoxImage.Warning);
        Loaded += MainWindow_Loaded;
        Closing += (_, _) =>
        {
            _cts?.Cancel();
            _updates.ApplyOnExit();
        };
    }

    // ------------------------------------------------------------------ Sağlayıcılar

    private async Task RefreshProvidersAsync()
    {
        _providers = ProviderFactory.CreateAll(_settings);
        _status.Clear();
        UpdateProviderCards();
        UpdateToolbar();
        UpdateMonthCard();
        HeaderModelsText.Text = _providers.ContainsKey(ProviderIds.Gemini)
            ? "GPT + CLAUDE + GEMINI · TEK MASADA"
            : "GPT + CLAUDE · TEK MASADA";
        InputHintText.Text = $"Enter: gönder  ·  Shift+Enter: yeni satır  ·  {UiTexts.Mentions(_providers.Keys, ", ")}: mesajı belirli modele yönlendir";
        if (_current.Messages.Count == 0)
            RenderChat(); // Boş sohbetteki ipucu açık modellere göre yazılır.

        var checks = _providers.Values.Select(async p => (p.Id, Status: await p.CheckAsync()));
        foreach (var (id, status) in await Task.WhenAll(checks))
            _status[id] = status;
        UpdateProviderCards();
        AutoInstallMissing();
    }

    // ------------------------------------------------------------------ CLI kurulumu ve giriş

    /// <summary>Abonelik (CLI) seçili ama programı kurulu olmayan sağlayıcıları açılışta bir kez otomatik kurar.</summary>
    private void AutoInstallMissing()
    {
        foreach (var (id, status) in _status.ToList())
        {
            if (status.Action == ProviderAction.Install && _providers.TryGetValue(id, out var p) && p.Backend != "API"
                && _autoInstallTried.Add(id))
                _ = InstallCliAsync(id, loginAfter: true);
        }
    }

    private async Task InstallCliAsync(string id, bool loginAfter)
    {
        if (_setupProgress.ContainsKey(id)) return;
        var setup = ProviderFactory.SetupFor(id);
        _setupProgress[id] = $"{setup.Name} kuruluyor…";
        UpdateProviderCards();
        var progress = new Progress<string>(text =>
        {
            _setupProgress[id] = text;
            UpdateProviderCards();
        });

        try
        {
            // İndirme ve paket açma arayüzü dondurmasın diye arka planda.
            await Task.Run(() => setup.InstallAsync(progress));
        }
        catch (Exception ex)
        {
            _setupProgress.Remove(id);
            _status[id] = new ProviderStatus(false, $"{setup.Name} kurulamadı: {ex.Message}", ProviderAction.Install);
            UpdateProviderCards();
            return;
        }

        _setupProgress.Remove(id);
        await RecheckAsync(id);
        StatusBarText.Text = $"{setup.Name} kuruldu.";
        if (loginAfter && _status.GetValueOrDefault(id)?.Action == ProviderAction.Login)
            await LoginAsync(id);
    }

    private async Task LoginAsync(string id)
    {
        if (!_providers.TryGetValue(id, out var provider) || CliExecutable(provider) is not { } exe) return;
        var setup = ProviderFactory.SetupFor(id);
        try
        {
            setup.StartLogin(exe);
        }
        catch (Exception ex)
        {
            _status[id] = new ProviderStatus(false, "Giriş penceresi açılamadı: " + ex.Message, ProviderAction.Login);
            UpdateProviderCards();
            return;
        }

        _setupProgress[id] = id == ProviderIds.Claude
            ? "Açılan pencerede Claude aboneliğinle giriş yap (tarayıcı açılır)…"
            : "Açılan pencerede ChatGPT hesabınla giriş yap (tarayıcı açılır)…";
        UpdateProviderCards();

        // Giriş tamamlanana kadar (en fazla 10 dk) birkaç saniyede bir denetle.
        var until = DateTime.Now.AddMinutes(10);
        while (DateTime.Now < until && IsLoaded)
        {
            await Task.Delay(TimeSpan.FromSeconds(4));
            if (!_providers.TryGetValue(id, out var current)) break;
            var status = await current.CheckAsync();
            if (status.Ready)
            {
                _status[id] = status;
                StatusBarText.Text = $"{current.DisplayName} girişi tamam.";
                break;
            }
        }
        _setupProgress.Remove(id);
        UpdateProviderCards();
    }

    private async Task RecheckAsync(string id)
    {
        if (!_providers.TryGetValue(id, out var provider)) return;
        _status[id] = await provider.CheckAsync();
        UpdateProviderCards();
    }

    private static string? CliExecutable(IOrkProvider provider) => provider switch
    {
        ClaudeCliProvider c => c.Executable,
        CodexCliProvider c => c.Executable,
        _ => null
    };

    private async void ProviderAction_Click(object sender, RoutedEventArgs e)
    {
        var id = sender == ClaudeActionButton ? ProviderIds.Claude : ProviderIds.OpenAi;
        switch (_status.GetValueOrDefault(id)?.Action)
        {
            case ProviderAction.Install:
                await InstallCliAsync(id, loginAfter: true);
                break;
            case ProviderAction.Login:
                await LoginAsync(id);
                break;
            default:
                _status.Remove(id);
                UpdateProviderCards();
                await RecheckAsync(id);
                break;
        }
    }

    // ------------------------------------------------------------------ Güncelleme

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // Açılışta sessizce denetle; indirildiyse başlıkta buton çıkar.
        var (ready, _) = await _updates.CheckAndDownloadAsync();
        if (ready)
            ShowUpdateReady();
        await UpdateManagedCodexAsync();
    }

    /// <summary>Orkestra'nın kurduğu Codex'i günde en fazla bir kez denetler, yeni sürüm varsa arka planda kurar.</summary>
    private async Task UpdateManagedCodexAsync()
    {
        var setup = new CodexSetup();
        if (setup.ManagedExecutable is null) return;
        var stamp = Path.Combine(setup.InstallRoot, "son-denetim.txt");
        try
        {
            if (File.Exists(stamp) && DateTime.Now - File.GetLastWriteTime(stamp) < TimeSpan.FromHours(20)) return;
            AtomicFile.WriteAllText(stamp, DateTime.Now.ToString("O"));
            var (available, latest) = await Task.Run(() => setup.CheckForUpdateAsync());
            if (!available) return;
            await Task.Run(() => setup.InstallAsync(new Progress<string>()));
            StatusBarText.Text = $"Codex güncellendi ({latest.Replace("-" + CodexSetup.PlatformTag, "")}).";
        }
        catch (Exception ex) when (ex is IOException or System.Net.Http.HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            // İnternet yoksa veya paket doğrulanamazsa mevcut sürümle devam edilir.
        }
    }

    private void ShowUpdateReady()
    {
        UpdateReadyButton.Content = $"v{_updates.PendingVersion} hazır · Yeniden başlat";
        UpdateReadyButton.Visibility = Visibility.Visible;
    }

    private void UpdateReady_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        SaveSessions();
        _updates.ApplyAndRestart();
    }

    private void UpdateProviderCards()
    {
        UpdateCard(ProviderIds.Claude, ClaudeDot, ClaudeBackendText, ClaudeDetailText, ClaudeActionButton);
        UpdateCard(ProviderIds.OpenAi, GptDot, GptBackendText, GptDetailText, GptActionButton);
        GeminiCard.Visibility = _providers.ContainsKey(ProviderIds.Gemini) ? Visibility.Visible : Visibility.Collapsed;
        UpdateCard(ProviderIds.Gemini, GeminiDot, GeminiBackendText, GeminiDetailText, action: null);

        var ready = _status.Count(s => s.Value.Ready);
        TopStatusText.Text = _providers.Count == 0
            ? "SAĞLAYICI KAPALI"
            : _status.Count < _providers.Count ? "KONTROL EDİLİYOR" : $"{ready}/{_providers.Count} SAĞLAYICI HAZIR";
        var ok = _providers.Count > 0 && ready == _providers.Count;
        TopStatusDot.Fill = ok ? Palette.Green : Palette.Amber;
        TopStatusText.Foreground = ok ? Palette.Green : Palette.AmberText;
    }

    private void UpdateCard(string id, System.Windows.Shapes.Ellipse dot, TextBlock backend, TextBlock detail, Button? action)
    {
        if (action is not null) action.Visibility = Visibility.Collapsed;
        if (_setupProgress.TryGetValue(id, out var progressText))
        {
            dot.Fill = Palette.Amber;
            detail.Text = progressText;
            return;
        }

        if (!_providers.TryGetValue(id, out var provider))
        {
            dot.Fill = Palette.Off;
            backend.Text = "KAPALI";
            detail.Text = "Ayarlar'dan açılabilir.";
            return;
        }

        backend.Text = provider.Backend == "API" ? "API" : "ABONELİK";
        if (!_status.TryGetValue(id, out var status))
        {
            dot.Fill = Palette.Off;
            detail.Text = $"Model: {provider.ModelLabel} · kontrol ediliyor…";
            return;
        }
        dot.Fill = status.Ready ? Palette.Green : status.Action == ProviderAction.Login ? Palette.Amber : Palette.Red;
        detail.Text = status.Ready
            ? $"Model: {provider.ModelLabel} · {status.Summary}"
            : provider.Backend == "API" ? $"{status.Summary}. Ayarlar'dan API anahtarı ekle." : status.Summary + ".";
        if (action is not null && !status.Ready && provider.Backend != "API")
        {
            action.Content = status.Action switch
            {
                ProviderAction.Install => "Otomatik kur",
                ProviderAction.Login => "Giriş yap",
                _ => "Tekrar dene"
            };
            action.Visibility = Visibility.Visible;
        }
    }

    // ------------------------------------------------------------------ Gönderme

    private async void SendButton_Click(object sender, RoutedEventArgs e) => await SendOrStopAsync();

    /// <summary>
    /// Enter: gönder, Shift+Enter: yeni satır. PreviewKeyDown kullanılır; çok satırlı TextBox Enter'ı KeyDown'dan
    /// önce kendisi işleyip yeni satır eklediği için KeyDown'a hiç ulaşmaz (eski sürümde yalnızca Ctrl+Enter gönderiyordu).
    /// </summary>
    private async void MessageInput_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Return) || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            return;
        e.Handled = true;
        if (_isSending)
            return; // Yanıt sürerken Enter durdurmasın; durdurmak için buton kullanılır.
        await SendOrStopAsync();
    }

    private async Task SendOrStopAsync()
    {
        if (_isSending)
        {
            _cts?.Cancel();
            return;
        }

        var text = MessageInput.Text.Trim();
        if (text.Length == 0)
            return;

        var session = _current;
        var (mentions, cleanText) = MentionParser.Parse(text);
        var enabled = _providers.Keys.ToList();
        var plan = TurnPlanner.Plan(session.Mode, session.Primary, mentions, enabled, session.Participants);
        var participants = ChatParticipants.ForTurn(session.Mode, session.Participants, enabled, plan.Order);

        if (session.Messages.Count == 0)
            session.Title = CreateTitle(cleanText);

        var turnId = Guid.NewGuid().ToString("N");
        session.Messages.Add(new OrkMessage { Author = ProviderIds.User, Text = text, TurnId = turnId });
        MessageInput.Clear();

        if (plan.Order.Count == 0)
        {
            session.Messages.Add(new OrkMessage
            {
                Author = ProviderIds.System, IsError = true, TurnId = turnId,
                Text = UiTexts.NoProviderMessage
            });
            SaveSessions();
            RenderAll();
            return;
        }

        SetSending(true);
        try
        {
            if (plan.Parallel)
            {
                // İstekler, cevap balonları eklenmeden önce hazırlanır (boş balon geçmişe girmesin).
                var jobs = plan.Order.Select(id => (Provider: _providers[id],
                    Request: BuildRequest(id, session, participants),
                    Message: NewReply(id, turnId, parallel: true))).ToList();
                session.Messages.AddRange(jobs.Select(j => j.Message));
                RenderChat();
                await Task.WhenAll(jobs.Select(j => RunProviderAsync(j.Provider, j.Request, j.Message, _cts!.Token)));
            }
            else
            {
                foreach (var id in plan.Order)
                {
                    if (_cts!.IsCancellationRequested) break;
                    var request = BuildRequest(id, session, participants);
                    var reply = NewReply(id, turnId, parallel: false);
                    session.Messages.Add(reply);
                    RenderChat();
                    await RunProviderAsync(_providers[id], request, reply, _cts.Token);
                    SaveSessions();
                }
            }
        }
        finally
        {
            SetSending(false);
            SaveSessions();
            RenderSessionList();
            UpdateMonthCard();
            MessageInput.Focus();
        }
    }

    /// <summary>Klasör/internet yetkileri yalnızca CLI sağlayıcılarına verilir; API sağlayıcıları düz metinle çalışır.</summary>
    private ProviderRequest BuildRequest(string providerId, OrkSession session, IReadOnlyList<string> participants)
    {
        var provider = _providers[providerId];
        var ws = session.GetWorkspace();
        return HistoryBuilder.BuildFor(providerId, session.Messages, session.Mode, _settings.MaxHistoryMessages,
            ws, toolsSupported: provider.Backend != "API", participants: participants);
    }

    private OrkMessage NewReply(string providerId, string turnId, bool parallel)
    {
        var provider = _providers[providerId];
        return new OrkMessage
        {
            Author = providerId,
            Backend = provider.Backend,
            Model = provider.ModelLabel,
            TurnId = turnId,
            Parallel = parallel
        };
    }

    private async Task RunProviderAsync(IOrkProvider provider, ProviderRequest request, OrkMessage reply, CancellationToken ct)
    {
        var bubble = _bubbles.GetValueOrDefault(reply);
        var text = new StringBuilder();
        string? error = null;
        var sw = Stopwatch.StartNew();
        StatusBarText.Text = $"{provider.DisplayName} yanıtlıyor…";

        try
        {
            await foreach (var ev in provider.StreamAsync(request, ct))
            {
                switch (ev.Kind)
                {
                    case ProviderEventKind.Delta:
                        text.Append(ev.Text);
                        break;
                    case ProviderEventKind.Snapshot:
                        text.Clear().Append(ev.Text);
                        break;
                    case ProviderEventKind.Model:
                        reply.Model = ev.Text;
                        break;
                    case ProviderEventKind.Status:
                        StatusBarText.Text = ev.Text;
                        break;
                    case ProviderEventKind.Usage:
                        reply.InputTokens = ev.InputTokens ?? reply.InputTokens;
                        reply.OutputTokens = ev.OutputTokens ?? reply.OutputTokens;
                        reply.CachedTokens = ev.CachedTokens ?? reply.CachedTokens;
                        reply.CostUsd = ev.CostUsd ?? reply.CostUsd;
                        break;
                    case ProviderEventKind.Error:
                        error = ev.Text;
                        break;
                    case ProviderEventKind.Activity:
                        (reply.Activity ??= []).Add(ev.Text);
                        StatusBarText.Text = $"{provider.DisplayName}: {ev.Text}";
                        break;
                }
                reply.Text = text.ToString();
                bubble?.Update(reply, streaming: true);
                if (ev.Kind is ProviderEventKind.Delta or ProviderEventKind.Snapshot)
                    ScrollIfNearBottom();
            }
        }
        catch (Exception ex)
        {
            // Akış hatayı zaten bildirdiyse CLI'nin çıkış kodu hatası tekrar gösterilmez.
            error ??= ct.IsCancellationRequested ? "Durduruldu." : ProviderFactory.FriendlyError(provider, ex);
        }

        reply.DurationSeconds = Math.Round(sw.Elapsed.TotalSeconds, 1);
        reply.Text = text.ToString().Trim();
        if (error is not null)
        {
            if (reply.Text.Length == 0)
            {
                reply.IsError = true;
                reply.Text = error;
            }
            else
            {
                reply.Text += $"\n\n[{error}]";
            }
        }
        bubble?.Update(reply, streaming: false);
        StatusBarText.Text = error is null ? $"{provider.DisplayName} yanıtladı · {reply.DurationSeconds:0.0} sn" : $"{provider.DisplayName}: hata";
    }

    private void SetSending(bool sending)
    {
        _isSending = sending;
        if (sending)
        {
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
        }
        SendMessageButton.Content = sending ? "Durdur  ■" : "Gönder  ➤";
        ModeTekli.IsEnabled = ModeKarsilastir.IsEnabled = ModeOrkestra.IsEnabled = !sending;
        var active = ActiveParticipants();
        PrimaryClaude.IsEnabled = !sending && active.Contains(ProviderIds.Claude);
        PrimaryGpt.IsEnabled = !sending && active.Contains(ProviderIds.OpenAi);
        PrimaryGemini.IsEnabled = !sending && active.Contains(ProviderIds.Gemini);
        ParticipantsRow.IsEnabled = !sending;
        FolderButton.IsEnabled = AccessNone.IsEnabled = AccessRead.IsEnabled = AccessWrite.IsEnabled = InternetCheck.IsEnabled = !sending;
        if (!sending && StatusBarText.Text.EndsWith("yanıtlıyor…", StringComparison.Ordinal))
            StatusBarText.Text = "Hazır";
    }

    private void ScrollIfNearBottom()
    {
        if (ChatScrollViewer.ScrollableHeight - ChatScrollViewer.VerticalOffset < 160)
            ChatScrollViewer.ScrollToEnd();
    }

    // ------------------------------------------------------------------ Oturumlar ve araç çubuğu

    private OrkSession NewSession() => new()
    {
        Title = "Yeni sohbet",
        Mode = _settings.DefaultMode,
        Primary = _settings.DefaultPrimary,
        Internet = _settings.DefaultInternet
    };

    private void NewChatButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isSending) return;
        var session = NewSession();
        _sessions.Insert(0, session);
        _current = session;
        SaveSessions();
        RenderAll();
        MessageInput.Focus();
    }

    private void SelectSession(OrkSession session)
    {
        if (_isSending) return;
        _current = session;
        RenderAll();
    }

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingToolbar || _current is null) return;
        _current.Mode = sender == ModeTekli ? ChatMode.Tekli : sender == ModeKarsilastir ? ChatMode.Karsilastir : ChatMode.Orkestra;
        SaveSessions();
        UpdateToolbar();
    }

    private void Primary_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingToolbar || _current is null) return;
        _current.Primary = sender == PrimaryGpt ? ProviderIds.OpenAi
            : sender == PrimaryGemini ? ProviderIds.Gemini : ProviderIds.Claude;
        SaveSessions();
        UpdateToolbar();
    }

    private IReadOnlyList<string> ActiveParticipants() =>
        ChatParticipants.Active(_current.Mode, _current.Participants, _providers.Keys);

    private void Participant_Click(object sender, RoutedEventArgs e)
    {
        if (_isSending) return;
        var box = (CheckBox)sender;
        var id = box == ParticipantGpt ? ProviderIds.OpenAi
            : box == ParticipantGemini ? ProviderIds.Gemini : ProviderIds.Claude;
        _current.Participants = ChatParticipants.Toggle(_current.Participants, _providers.Keys, id, box.IsChecked == true);
        // İlk konuşan çıkarıldıysa kalan ilk modele geçer.
        var active = ActiveParticipants();
        if (_current.Primary == id && !active.Contains(id) && active.Count > 0)
            _current.Primary = active[0];
        SaveSessions();
        UpdateToolbar(); // Son model çıkarılamaz; düğme durumu seçime göre yeniden yazılır.
    }

    // ------------------------------------------------------------------ Çalışma alanı (klasör / internet)

    private void FolderButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Modellerin çalışacağı klasörü seç",
            InitialDirectory = Directory.Exists(_current.WorkFolder) ? _current.WorkFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dialog.ShowDialog(this) != true) return;
        var folder = dialog.FolderName;
        if (IsRiskyFolder(folder))
        {
            MessageBox.Show(this, "Bu klasör çok geniş (sürücü kökü, kullanıcı klasörü veya Windows klasörü). Belirli bir proje klasörü seç.",
                "MyG Orkestra", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _current.WorkFolder = folder;
        if (_current.FolderAccess == FolderAccess.Yok)
            _current.FolderAccess = FolderAccess.Okuma;
        SaveSessions();
        UpdateToolbar();
    }

    private static bool IsRiskyFolder(string folder)
    {
        var full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar);
        var root = Path.GetPathRoot(full)?.TrimEnd(Path.DirectorySeparatorChar);
        string[] risky =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        ];
        return string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
               || risky.Any(r => !string.IsNullOrEmpty(r) && string.Equals(full, r.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase));
    }

    private void Access_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingToolbar || _current is null) return;
        var access = sender == AccessWrite ? FolderAccess.Yazma : sender == AccessRead ? FolderAccess.Okuma : FolderAccess.Yok;

        if (access != FolderAccess.Yok && string.IsNullOrWhiteSpace(_current.WorkFolder))
        {
            FolderButton_Click(sender, e);
            if (string.IsNullOrWhiteSpace(_current.WorkFolder)) { UpdateToolbar(); return; }
        }
        if (access == FolderAccess.Yazma && _current.FolderAccess != FolderAccess.Yazma &&
            MessageBox.Show(this,
                $"Modeller şu klasörde ONAY SORMADAN dosya oluşturup değiştirebilecek:\n\n{_current.WorkFolder}\n\n" +
                "Klasör dışına yazamazlar ve komut çalıştırma (kabuk) Claude'a verilmez. Değişiklikleri geri alabilmek için " +
                "Git ile takip edilen bir klasör önerilir.\n\nYazma izni verilsin mi?",
                "Yazma izni", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            UpdateToolbar();
            return;
        }
        _current.FolderAccess = access;
        SaveSessions();
        UpdateToolbar();
    }

    private void Internet_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingToolbar || _current is null) return;
        _current.Internet = InternetCheck.IsChecked == true;
        SaveSessions();
        UpdateWorkspaceUi();
    }

    private void UpdateWorkspaceUi()
    {
        var ws = _current.GetWorkspace();
        FolderText.Text = string.IsNullOrWhiteSpace(_current.WorkFolder) ? "📁 Klasör seç…" : "📁 " + Path.GetFileName(_current.WorkFolder.TrimEnd('\\', '/'));
        FolderButton.ToolTip = string.IsNullOrWhiteSpace(_current.WorkFolder)
            ? "Modellerin çalışacağı klasörü seç (abonelik/CLI modunda geçerli)"
            : _current.WorkFolder + "\n(değiştirmek için tıkla)";

        var apiIds = _providers.Values.Where(p => p.Backend == "API").Select(p => p.Id).ToList();
        if (!ws.HasAnyTool)
        {
            AccessDot.Fill = Palette.Off;
            AccessTitle.Text = "Yalnızca sohbet";
            AccessDetail.Text = "Modeller dosyalara ve internete erişmez. Aşağıdan klasör ve internet izni verebilirsin.";
            return;
        }

        AccessDot.Fill = ws.HasFolder && ws.Access == FolderAccess.Yazma ? Palette.Red : Palette.Green;
        var parts = new List<string>();
        if (ws.HasFolder) parts.Add(ws.Access == FolderAccess.Yazma ? "Klasör: okuma + yazma" : "Klasör: okuma");
        if (ws.Internet) parts.Add("İnternet");
        AccessTitle.Text = string.Join(" · ", parts);
        var detail = ws.HasFolder ? ws.Folder + "\n" : "";
        detail += ws.Access == FolderAccess.Yazma && ws.HasFolder
            ? "Modeller bu klasörde onay sormadan dosya değiştirebilir; klasör dışına yazamaz. "
            : "";
        detail += "Yaptıkları her işlem cevap balonunda listelenir.";
        if (ws.HasFolder && _providers.TryGetValue(ProviderIds.OpenAi, out var gpt) && gpt is CodexCliProvider)
            detail += "\nGPT (Codex) dosyaları sandbox içinde komutla okur: klasör dışına yazamaz, ama klasör dışındaki dosyaları okuyabilir.";
        detail += UiTexts.ApiAccessNote(_providers.Keys, apiIds);
        AccessDetail.Text = detail;
    }

    private void UpdateToolbar()
    {
        _syncingToolbar = true;
        // Oturumun modeli kapalıysa veya sohbete katılmıyorsa katılan ilk model seçili görünür.
        var active = ActiveParticipants();
        var primary = UiTexts.EffectivePrimary(_current.Primary, active);
        var chosen = ChatParticipants.Effective(_current.Participants, _providers.Keys);
        try
        {
            ModeTekli.IsChecked = _current.Mode == ChatMode.Tekli;
            ModeKarsilastir.IsChecked = _current.Mode == ChatMode.Karsilastir;
            ModeOrkestra.IsChecked = _current.Mode == ChatMode.Orkestra;
            PrimaryClaude.IsChecked = primary == ProviderIds.Claude;
            PrimaryGpt.IsChecked = primary == ProviderIds.OpenAi;
            PrimaryGemini.IsChecked = primary == ProviderIds.Gemini;
            PrimaryClaude.IsEnabled = active.Contains(ProviderIds.Claude);
            PrimaryGpt.IsEnabled = active.Contains(ProviderIds.OpenAi);
            PrimaryGemini.IsEnabled = active.Contains(ProviderIds.Gemini);
            foreach (var (box, id) in new[] { (ParticipantClaude, ProviderIds.Claude), (ParticipantGpt, ProviderIds.OpenAi), (ParticipantGemini, ProviderIds.Gemini) })
            {
                box.IsChecked = chosen.Contains(id);
                box.Visibility = _providers.ContainsKey(id) ? Visibility.Visible : Visibility.Collapsed;
            }
            ParticipantsRow.Visibility = _current.Mode != ChatMode.Tekli && _providers.Count >= 2 ? Visibility.Visible : Visibility.Collapsed;
            ParticipantsRow.IsEnabled = !_isSending;
            AccessNone.IsChecked = _current.FolderAccess == FolderAccess.Yok;
            AccessRead.IsChecked = _current.FolderAccess == FolderAccess.Okuma;
            AccessWrite.IsChecked = _current.FolderAccess == FolderAccess.Yazma;
            InternetCheck.IsChecked = _current.Internet;
        }
        finally
        {
            _syncingToolbar = false;
        }
        UpdateWorkspaceUi();

        var showPrimary = _current.Mode != ChatMode.Karsilastir;
        var visibility = showPrimary ? Visibility.Visible : Visibility.Collapsed;
        PrimaryLabel.Visibility = PrimaryClaude.Visibility = PrimaryGpt.Visibility = visibility;
        var gemini = _providers.ContainsKey(ProviderIds.Gemini);
        PrimaryGemini.Visibility = gemini && showPrimary ? Visibility.Visible : Visibility.Collapsed;
        PrimaryGpt.Margin = new Thickness(0, 0, gemini ? 6 : 0, 0);
        PrimaryLabel.Text = _current.Mode == ChatMode.Tekli ? "MODEL" : "İLK KONUŞAN";

        (ModeCardTitle.Text, ModeCardDetail.Text, SessionSubtitleText.Text) =
            UiTexts.Mode(_current.Mode, _current.Primary, active, narrowed: active.Count < _providers.Count);
        // Mod düğmelerinin ipuçları, o moda geçilince katılacak modellere göre yazılır.
        ModeKarsilastir.ToolTip = UiTexts.CompareToolTip(chosen);
        ModeOrkestra.ToolTip = UiTexts.OrchestraToolTip(chosen);
        TopModeText.Text = ModeCardTitle.Text.ToUpper(new CultureInfo("tr-TR"));
    }

    private void RenderAll()
    {
        SessionTitleText.Text = _current.Title;
        UpdateToolbar();
        RenderChat();
        RenderSessionList();
        UpdateMonthCard();
    }

    private void RenderChat()
    {
        SessionTitleText.Text = _current.Title;
        ChatMessages.Children.Clear();
        _bubbles.Clear();

        if (_current.Messages.Count == 0)
        {
            ChatMessages.Children.Add(new TextBlock
            {
                Text = "Yeni sohbet hazır. Mesajını yaz; mod ve ilk konuşan modeli aşağıdan seçebilirsin.\n" +
                       $"Mesaja {UiTexts.Mentions(_providers.Keys, " veya ")} yazarak tek seferlik yönlendirme yapabilirsin.",
                Foreground = Palette.Muted,
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22,
                Margin = new Thickness(4, 8, 4, 18)
            });
        }

        var messages = _current.Messages;
        for (var i = 0; i < messages.Count; i++)
        {
            var message = messages[i];
            if (message.Parallel && message.TurnId is not null)
            {
                // Aynı turun paralel cevapları yan yana çizilir.
                var group = new List<OrkMessage> { message };
                while (i + 1 < messages.Count && messages[i + 1].Parallel && messages[i + 1].TurnId == message.TurnId)
                    group.Add(messages[++i]);

                var grid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
                for (var c = 0; c < group.Count; c++)
                {
                    grid.ColumnDefinitions.Add(new ColumnDefinition());
                    var bubble = new MessageBubble(group[c]) { Margin = new Thickness(c == 0 ? 0 : 6, 0, c == group.Count - 1 ? 0 : 6, 0) };
                    Grid.SetColumn(bubble, c);
                    grid.Children.Add(bubble);
                    _bubbles[group[c]] = bubble;
                }
                if (group.Count > 2)
                {
                    ArrangeParallel(grid, ChatMessages.ActualWidth);
                    grid.SizeChanged += (_, e) =>
                    {
                        if (e.WidthChanged) ArrangeParallel(grid, e.NewSize.Width);
                    };
                }
                ChatMessages.Children.Add(grid);
            }
            else
            {
                var bubble = new MessageBubble(message) { Margin = new Thickness(0, 0, 0, 12) };
                _bubbles[message] = bubble;
                ChatMessages.Children.Add(bubble);
            }
        }

        ChatScrollViewer.ScrollToEnd();
    }

    /// <summary>Paralel cevaplar dar alanda alt alta, yeterli alanda yan yana dizilir.</summary>
    private static void ArrangeParallel(Grid grid, double width)
    {
        var count = grid.Children.Count;
        var stack = UiTexts.StackParallel(width, count);
        if (stack == (grid.RowDefinitions.Count > 0)) return;

        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();
        const double half = UiTexts.ParallelColumnGap / 2;
        for (var i = 0; i < count; i++)
        {
            if (stack) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            else grid.ColumnDefinitions.Add(new ColumnDefinition());

            var bubble = (FrameworkElement)grid.Children[i];
            Grid.SetRow(bubble, stack ? i : 0);
            Grid.SetColumn(bubble, stack ? 0 : i);
            bubble.Margin = stack
                ? new Thickness(0, i == 0 ? 0 : UiTexts.ParallelColumnGap, 0, 0)
                : new Thickness(i == 0 ? 0 : half, 0, i == count - 1 ? 0 : half, 0);
        }
    }

    private void RenderSessionList()
    {
        SessionList.Children.Clear();
        foreach (var session in _sessions)
        {
            var isCurrent = ReferenceEquals(session, _current);
            var button = new Button
            {
                Content = string.IsNullOrWhiteSpace(session.Title) ? "Yeni sohbet" : session.Title,
                Style = (Style)FindResource("NavButton"),
                FontSize = 12,
                Padding = new Thickness(10, 9, 8, 9),
                Margin = new Thickness(0, 2, 0, 2),
                Background = isCurrent ? new SolidColorBrush(Color.FromRgb(41, 42, 48)) : Brushes.Transparent,
                Foreground = isCurrent ? Palette.Gold : new SolidColorBrush(Color.FromRgb(196, 196, 205)),
                ToolTip = $"{session.Title}\n{session.Mode} · {session.Messages.Count} mesaj"
            };
            button.Click += (_, _) => SelectSession(session);
            SessionList.Children.Add(button);
        }
    }

    private void UpdateMonthCard()
    {
        var now = DateTime.Now;
        var month = _sessions.SelectMany(s => s.Messages)
            .Where(m => m.IsAssistant && !m.IsError && m.Time.Year == now.Year && m.Time.Month == now.Month)
            .ToList();

        var cost = month.Sum(m => m.CostUsd ?? 0);
        MonthCostText.Text = cost.ToString("$0.00", CultureInfo.InvariantCulture);

        MonthDetailText.Text = UiTexts.MonthDetail(month, _providers.ContainsKey(ProviderIds.Gemini));
    }

    private void SaveSessions()
    {
        try
        {
            _store.Save(_sessions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusBarText.Text = "Sohbet geçmişi kaydedilemedi: " + ex.Message;
        }
    }

    private static string CreateTitle(string message)
    {
        const int maxLength = 34;
        message = message.ReplaceLineEndings(" ");
        return message.Length <= maxLength ? message : message[..maxLength].TrimEnd() + "…";
    }

    // ------------------------------------------------------------------ Pencere

    private async void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isSending)
        {
            StatusBarText.Text = "Ayarları açmadan önce yanıtın bitmesini bekle veya durdur.";
            return;
        }
        var window = new SettingsWindow(_updates) { Owner = this };
        var saved = window.ShowDialog() == true;
        if (_updates.PendingVersion is not null)
            ShowUpdateReady();
        if (saved || window.CliChanged)
        {
            _settings = OrkSettings.Load();
            await RefreshProvidersAsync();
            if (saved) StatusBarText.Text = "Ayarlar kaydedildi.";
        }
    }

    private void PowerShellButton_Click(object sender, RoutedEventArgs e) =>
        new PowerShellTerminalWindow { Owner = this }.Show();

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        DragMove();
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void MaximizeButton_Click(object sender, RoutedEventArgs e) => ToggleMaximize();
    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "❐" : "□";
        MaximizeButton.ToolTip = WindowState == WindowState.Maximized ? "Önceki boyuta dön" : "Tam ekrana büyüt";
    }
}
