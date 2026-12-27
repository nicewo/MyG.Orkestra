using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MyG.Orkestra.App.Services;
using MyG.Orkestra.Core;
using MyG.Orkestra.Providers;
using MyG.Orkestra.Providers.Cli;

namespace MyG.Orkestra.App;

/// <summary>
/// Sağlayıcı ayarları: her model için abonelik (CLI) veya API seçimi, model, CLI yolu, şifreli API anahtarı
/// ve gerçek bir istekle bağlantı testi. Varsayılan mod ve token tasarrufu ayarları.
/// </summary>
public sealed class SettingsWindow : Window
{
    private readonly OrkSettings _settings;
    private readonly ProviderSection _claude;
    private readonly ProviderSection _gpt;
    private readonly ProviderSection _gemini;
    private readonly ComboBox _defaultMode = new();
    private readonly ComboBox _defaultPrimary = new();
    private readonly TextBox _maxHistory = new();
    private readonly TextBox _budget = new();
    private readonly CheckBox _defaultInternet = new() { Content = "Yeni oturumlarda internet açık başlasın", Foreground = Palette.Text, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Diskteki ayarların taze kopyası üzerinde çalışılır; Kaydet'e basılmadan hiçbir şey değişmez.</summary>
    public SettingsWindow(UpdateService? updates = null) : this(OrkSettings.Load(), updates)
    {
    }

    /// <summary>Bu pencereden bir CLI kuruldu/güncellendiyse true (ana pencere sağlayıcıları yeniden denetler).</summary>
    public bool CliChanged { get; private set; }

    /// <summary>Ekran görüntüsü aracı demo ayarla açabilsin diye (bkz. csproj InternalsVisibleTo).</summary>
    internal SettingsWindow(OrkSettings settings, UpdateService? updates = null)
    {
        _settings = settings;

        Title = "MyG Orkestra · Ayarlar";
        Width = 760;
        Height = 860;
        MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Palette.Brush("#101114");
        Foreground = Palette.Text;
        FontFamily = new FontFamily("Segoe UI");

        var root = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };
        root.Children.Add(new TextBlock { Text = "Sağlayıcılar", FontSize = 22, FontWeight = FontWeights.SemiBold });
        root.Children.Add(Hint("Abonelik (CLI): resmi claude / codex programları arka planda çalışır, ek API ücreti çıkmaz; aboneliğinin programatik kullanım hakkından düşer. " +
                               "API: anahtarla token başına ücretlidir, daha hızlı başlar.", new Thickness(0, 6, 0, 16)));

        _claude = new ProviderSection(ProviderIds.Claude, _settings,
            "CLI modeli: sonnet, opus, haiku ya da tam model adı.",
            "Kurulum (PowerShell): irm https://claude.ai/install.ps1 | iex   ardından bir kez: claude");
        _gpt = new ProviderSection(ProviderIds.OpenAi, _settings,
            "CLI modeli boşsa Codex varsayılanı kullanılır.",
            "Kurulum (PowerShell): npm install -g @openai/codex   ardından bir kez: codex login");
        root.Children.Add(_claude.Root);
        root.Children.Add(_gpt.Root);
        _gemini = new ProviderSection(ProviderIds.Gemini, _settings, apiOnlyHint:
            "Anahtarını aistudio.google.com/apikey adresinden alırsın. Ücretsiz katman bazı modellerde var; " +
            "Google ücretsiz katmandaki içeriği ürünlerini geliştirmek için kullanabilir, müşteri ve proje bilgisi gönderme. " +
            "Google AI Pro/Ultra aboneliği burada kullanılamaz.");
        root.Children.Add(_gemini.Root);

        root.Children.Add(new TextBlock { Text = "Genel", FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 10) });
        foreach (var (label, mode) in new[] { ("Orkestra", ChatMode.Orkestra), ("Karşılaştır", ChatMode.Karsilastir), ("Tekli", ChatMode.Tekli) })
            _defaultMode.Items.Add(new ComboBoxItem { Content = label, Tag = mode, IsSelected = _settings.DefaultMode == mode });
        foreach (var id in ProviderIds.All)
            _defaultPrimary.Items.Add(new ComboBoxItem { Content = ProviderIds.DisplayName(id), Tag = id, IsSelected = _settings.DefaultPrimary == id });

        // Gemini seçeneği yalnız Gemini etkinken görünür.
        var geminiItem = _defaultPrimary.Items.OfType<ComboBoxItem>().Single(i => (string)i.Tag == ProviderIds.Gemini);
        void SyncGeminiItem()
        {
            geminiItem.Visibility = _gemini.IsOn ? Visibility.Visible : Visibility.Collapsed;
            if (!_gemini.IsOn && geminiItem.IsSelected) _defaultPrimary.SelectedIndex = 0;
        }
        _gemini.Toggled += SyncGeminiItem;
        SyncGeminiItem();
        _maxHistory.Text = _settings.MaxHistoryMessages.ToString(CultureInfo.InvariantCulture);
        _budget.Text = _settings.ClaudeMaxBudgetUsdPerRequest.ToString("0.##", CultureInfo.InvariantCulture);

        root.Children.Add(Row("Yeni oturum modu", _defaultMode));
        root.Children.Add(Row("Yeni oturumda ilk konuşan", _defaultPrimary));
        _defaultInternet.IsChecked = _settings.DefaultInternet;
        root.Children.Add(Row("İnternet", _defaultInternet));
        root.Children.Add(Row("Gönderilecek en fazla geçmiş mesaj", _maxHistory));
        root.Children.Add(Hint("Her istekte sohbetin son N mesajı gönderilir. Küçük sayı = daha az token.", new Thickness(220, -4, 0, 10)));
        root.Children.Add(Row("Claude CLI istek başı bütçe ($)", _budget));
        root.Children.Add(Hint("Tek bir isteğin aşamayacağı API eşdeğeri tutar (--max-budget-usd). 0 = sınırsız.", new Thickness(220, -4, 0, 10)));

        root.Children.Add(new TextBlock { Text = "CLI araçları", FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 6) });
        root.Children.Add(Hint("Abonelik modu için gereken programlar. Eksikse uygulama açılışta kendisi kurar; buradan elle kurup güncelleyebilirsin. " +
                               "Claude Code resmi betikle kurulur ve kendini günceller. Codex, OpenAI'nin npm'deki Windows paketinden " +
                               "SHA-512 doğrulamasıyla Orkestra klasörüne kurulur (Node.js gerekmez), günde bir yeni sürüm denetlenir.", new Thickness(0, 0, 0, 10)));
        root.Children.Add(CliRow(ProviderIds.Claude));
        root.Children.Add(CliRow(ProviderIds.OpenAi));

        var versionText = new TextBlock { FontSize = 12, Foreground = Palette.Brush("#C4C4CD"), VerticalAlignment = VerticalAlignment.Center };
        var updateStatus = new TextBlock { FontSize = 12, Foreground = Palette.Muted, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var checkUpdates = MakeButton("Güncellemeleri denetle", gold: false);
        root.Children.Add(new TextBlock { Text = "Sürüm ve güncelleme", FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 8) });
        versionText.Text = updates is null
            ? "MyG Orkestra"
            : $"MyG Orkestra v{updates.CurrentVersion} · MYG TECH" + (updates.IsInstalled ? "" : "  (geliştirme derlemesi)");
        root.Children.Add(versionText);
        var updateRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        updateRow.Children.Add(checkUpdates);
        updateRow.Children.Add(updateStatus);
        root.Children.Add(updateRow);
        root.Children.Add(Hint("Yeni sürümler GitHub Releases'ten açılışta denetlenir ve arka planda indirilir; üst çubuktaki yeşil butonla ya da program kapanınca kurulur.",
            new Thickness(0, 8, 0, 0)));
        checkUpdates.IsEnabled = updates is not null;
        checkUpdates.Click += async (_, _) =>
        {
            checkUpdates.IsEnabled = false;
            updateStatus.Text = "Denetleniyor…";
            var (_, message) = await updates!.CheckAndDownloadAsync();
            updateStatus.Text = message;
            checkUpdates.IsEnabled = true;
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var save = MakeButton("Kaydet", gold: true);
        save.Click += (_, _) => Save();
        var close = MakeButton("Kapat", gold: false);
        close.Margin = new Thickness(8, 0, 0, 0);
        close.Click += (_, _) => Close();
        buttons.Children.Add(save);
        buttons.Children.Add(close);
        root.Children.Add(buttons);

        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private void Save()
    {
        if (!int.TryParse(_maxHistory.Text.Trim(), out var maxHistory) || maxHistory is < 2 or > 500)
        {
            MessageBox.Show(this, "Geçmiş mesaj sayısı 2 ile 500 arasında olmalı.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!double.TryParse(_budget.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var budget) || budget < 0)
        {
            MessageBox.Show(this, "Bütçe 0 veya pozitif bir sayı olmalı (ör. 1 veya 0.5).", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _claude.ApplyTo(_settings);
        _gpt.ApplyTo(_settings);
        _gemini.ApplyTo(_settings);
        _settings.DefaultMode = (ChatMode)((ComboBoxItem)_defaultMode.SelectedItem).Tag;
        _settings.DefaultPrimary = (string)((ComboBoxItem)_defaultPrimary.SelectedItem).Tag;
        _settings.MaxHistoryMessages = maxHistory;
        _settings.DefaultInternet = _defaultInternet.IsChecked == true;
        _settings.ClaudeMaxBudgetUsdPerRequest = budget;

        try
        {
            _settings.Save();
            DialogResult = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "Ayarlar kaydedilemedi: " + ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>Bir CLI'nin durum satırı ve "Kur / güncelle" butonu.</summary>
    private Grid CliRow(string providerId)
    {
        var setup = ProviderFactory.SetupFor(providerId);
        var status = new TextBlock { FontSize = 12, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        var button = MakeButton("Kur / güncelle", gold: false);

        string? Exe() => providerId == ProviderIds.Claude
            ? CliProcess.Locate("claude", _settings.Claude.CliPath, ClaudeCliProvider.KnownLocations())
            : CliProcess.Locate("codex", _settings.OpenAi.CliPath, CodexCliProvider.KnownLocations());

        async Task RefreshAsync()
        {
            var health = await setup.CheckAsync(Exe());
            status.Foreground = health.State == CliState.Ready ? Palette.Green : health.State == CliState.NotLoggedIn ? Palette.AmberText : Palette.Muted;
            status.Text = health.State == CliState.Ready ? $"Kurulu ve girişli · {health.Summary}" : health.Summary;
        }

        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            var progress = new Progress<string>(t => { status.Foreground = Palette.AmberText; status.Text = t; });
            try
            {
                if (providerId == ProviderIds.Claude && Exe() is { } claude)
                {
                    // Claude Code kendi güncelleyicisini kullanır.
                    status.Text = "claude update çalışıyor…";
                    var (_, output) = await Task.Run(() => CliRunner.RunAsync(claude, ["update"], ProviderFactory.WorkDirectory, TimeSpan.FromMinutes(5)));
                    status.Text = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "Tamam";
                }
                else
                {
                    await Task.Run(() => setup.InstallAsync(progress));
                }
                CliChanged = true;
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                status.Foreground = Palette.Red;
                status.Text = ex.Message;
            }
            finally
            {
                button.IsEnabled = true;
            }
        };

        var grid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new TextBlock { Text = setup.Name, FontSize = 12, Foreground = Palette.Brush("#C4C4CD"), VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(button, 1);
        grid.Children.Add(button);
        Grid.SetColumn(status, 2);
        grid.Children.Add(status);
        status.Text = "Denetleniyor…";
        Loaded += async (_, _) => await RefreshAsync();
        return grid;
    }

    // ------------------------------------------------------------------ Yardımcılar

    internal static TextBlock Hint(string text, Thickness margin) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = Palette.Muted, Margin = margin, LineHeight = 17
    };

    internal static Grid Row(string label, FrameworkElement control)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Brush("#C4C4CD"), FontSize = 12 });
        ApplyInputStyle(control);
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        return grid;
    }

    private static void ApplyInputStyle(FrameworkElement control)
    {
        if (control is Control c)
        {
            c.Padding = new Thickness(8, 6, 8, 6);
            c.FontSize = 13;
        }
        if (control is TextBox or PasswordBox)
        {
            ((Control)control).Background = Palette.Brush("#202127");
            ((Control)control).Foreground = Palette.Text;
            ((Control)control).BorderBrush = Palette.Brush("#373841");
        }
        if (control is ComboBox combo) combo.Foreground = Brushes.Black; // varsayılan açık renkli kutu üzerinde okunur kalsın
        if (control is TextBox tb) tb.CaretBrush = Palette.Gold;
        if (control is PasswordBox pb) pb.CaretBrush = Palette.Gold;
    }

    internal static Button MakeButton(string text, bool gold) => new()
    {
        Content = text,
        Padding = new Thickness(16, 9, 16, 9),
        Background = gold ? Palette.Gold : Palette.Brush("#303139"),
        Foreground = gold ? Palette.Brush("#17130D") : Palette.Text,
        BorderThickness = new Thickness(0),
        FontWeight = FontWeights.SemiBold,
        Cursor = System.Windows.Input.Cursors.Hand
    };

    /// <summary>Bir sağlayıcının ayar kartı.</summary>
    private sealed class ProviderSection
    {
        private readonly string _id;
        private readonly bool _apiOnly;
        private readonly CheckBox _enabled = new();
        private readonly RadioButton _cli = new();
        private readonly RadioButton _api = new();
        private readonly TextBox _cliModel = new();
        private readonly TextBox _cliPath = new();
        private readonly TextBox _apiModel = new();
        private readonly PasswordBox _apiKey = new();
        private readonly CheckBox _clearKey = new();
        private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _test = MakeButton("Bağlantıyı test et", gold: false);
        private CancellationTokenSource? _testCts;

        public Border Root { get; }
        public bool IsOn => _enabled.IsChecked == true;
        public event Action? Toggled;

        /// <param name="apiOnlyHint">Doluysa sağlayıcının CLI modu yoktur: bağlantı türü ve CLI satırları gösterilmez.</param>
        public ProviderSection(string id, OrkSettings settings, string cliModelHint = "", string installHint = "",
            string? apiOnlyHint = null)
        {
            _id = id;
            _apiOnly = apiOnlyHint is not null;
            var s = settings.For(id);
            var name = ProviderIds.DisplayName(id);
            var group = "backend-" + id;

            _enabled.Content = $"{name} etkin";
            _enabled.IsChecked = s.Enabled;
            _enabled.Foreground = Palette.Text;
            _enabled.Checked += (_, _) => Toggled?.Invoke();
            _enabled.Unchecked += (_, _) => Toggled?.Invoke();
            _cli.Content = "Abonelik (CLI)";
            _api.Content = "API anahtarı";
            _cli.GroupName = _api.GroupName = group;
            _cli.Foreground = _api.Foreground = Palette.Text;
            _cli.Margin = new Thickness(0, 0, 18, 0);
            _cli.IsChecked = s.Backend == ProviderBackend.Cli;
            _api.IsChecked = s.Backend == ProviderBackend.Api;
            _cliModel.Text = s.CliModel;
            _cliPath.Text = s.CliPath;
            _apiModel.Text = s.ApiModel;
            var hasKey = settings.GetApiKey(id) is not null;
            _apiKey.ToolTip = hasKey ? "Kayıtlı bir anahtar var. Değiştirmek için yenisini yaz; boş bırakırsan aynısı kalır." : "Anahtar kayıtlı değil.";
            _clearKey.Content = "Kayıtlı anahtarı sil";
            _clearKey.Foreground = Palette.Muted;
            _clearKey.Visibility = s.ApiKeyProtected is null ? Visibility.Collapsed : Visibility.Visible;
            _status.Foreground = Palette.Muted;
            _status.Text = "Test, gerçek bir kısa istek gönderir (çok az token harcar).";
            _test.Click += async (_, _) => await TestAsync();

            var backendRow = new StackPanel { Orientation = Orientation.Horizontal };
            backendRow.Children.Add(_cli);
            backendRow.Children.Add(_api);

            var panel = new StackPanel();
            var head = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(new TextBlock { Text = name, FontSize = 17, FontWeight = FontWeights.SemiBold });
            Grid.SetColumn(_enabled, 1);
            head.Children.Add(_enabled);
            panel.Children.Add(head);
            if (!_apiOnly)
            {
                panel.Children.Add(Row("Bağlantı", backendRow));
                panel.Children.Add(Row("CLI modeli", _cliModel));
                panel.Children.Add(Hint(cliModelHint, new Thickness(220, -4, 0, 10)));
                panel.Children.Add(Row("CLI yolu (boşsa otomatik bulunur)", _cliPath));
                panel.Children.Add(Hint(installHint, new Thickness(220, -4, 0, 10)));
            }
            panel.Children.Add(Row("API modeli", _apiModel));
            panel.Children.Add(Row("API anahtarı", _apiKey));
            if (apiOnlyHint is not null)
                panel.Children.Add(Hint(apiOnlyHint, new Thickness(220, -4, 0, 10)));
            panel.Children.Add(Hint((hasKey ? "Kayıtlı anahtar var. " : "") + "Anahtar bu bilgisayarda Windows DPAPI ile şifreli saklanır, GitHub'a veya ortam değişkenine yazılmaz.",
                new Thickness(220, -4, 0, 6)));
            var clearRow = new Border { Margin = new Thickness(220, 0, 0, 10), Child = _clearKey };
            panel.Children.Add(clearRow);

            var testRow = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            testRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            testRow.ColumnDefinitions.Add(new ColumnDefinition());
            testRow.Children.Add(_test);
            Grid.SetColumn(_status, 1);
            testRow.Children.Add(_status);
            panel.Children.Add(testRow);

            Root = new Border
            {
                Background = Palette.Brush("#18191E"),
                BorderBrush = Palette.Brush("#303139"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(18),
                Margin = new Thickness(0, 0, 0, 14),
                Child = panel
            };
        }

        public void ApplyTo(OrkSettings settings)
        {
            var s = settings.For(_id);
            s.Enabled = _enabled.IsChecked == true;
            s.Backend = _apiOnly || _api.IsChecked == true ? ProviderBackend.Api : ProviderBackend.Cli;
            s.CliModel = _cliModel.Text.Trim();
            s.CliPath = _cliPath.Text.Trim().Trim('"');
            s.ApiModel = _apiModel.Text.Trim();
            if (_clearKey.IsChecked == true)
                settings.SetApiKey(_id, null);
            if (!string.IsNullOrWhiteSpace(_apiKey.Password))
                settings.SetApiKey(_id, _apiKey.Password);
        }

        private async Task TestAsync()
        {
            if (_testCts is not null)
            {
                _testCts.Cancel();
                return;
            }

            // Formdaki değerlerle geçici ayar (kaydetmeden test).
            var temp = OrkSettings.Load();
            ApplyTo(temp);
            temp.For(_id).Enabled = true;
            var provider = ProviderFactory.Create(_id, temp);

            _testCts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            _test.Content = "İptal";
            _status.Foreground = Palette.AmberText;
            _status.Text = $"{provider.Backend} üzerinden test isteği gönderiliyor…";
            var text = new StringBuilder();
            string? error = null;
            ProviderEvent? usage = null;
            string? model = null;
            try
            {
                var request = new ProviderRequest("Bağlantı testi. Kısa yanıt ver.",
                    [new HistoryItem(HistoryRole.User, "Yalnızca şunu yaz: Bağlantı tamam")]);
                await foreach (var ev in provider.StreamAsync(request, _testCts.Token))
                {
                    switch (ev.Kind)
                    {
                        case ProviderEventKind.Delta: text.Append(ev.Text); break;
                        case ProviderEventKind.Snapshot: text.Clear().Append(ev.Text); break;
                        case ProviderEventKind.Error: error = ev.Text; break;
                        case ProviderEventKind.Usage: usage = ev; break;
                        case ProviderEventKind.Model: model = ev.Text; break;
                        case ProviderEventKind.Status: _status.Text = ev.Text; break;
                    }
                }
            }
            catch (Exception ex)
            {
                error ??= ProviderFactory.FriendlyError(provider, ex);
            }
            finally
            {
                _testCts.Dispose();
                _testCts = null;
                _test.Content = "Bağlantıyı test et";
            }

            if (error is null && text.Length > 0)
            {
                _status.Foreground = Palette.Green;
                var cost = usage?.CostUsd is { } c ? $" · {c.ToString("$0.0000", CultureInfo.InvariantCulture)}" : "";
                _status.Text = $"Çalışıyor: \"{text.ToString().Trim()}\" · {model ?? provider.ModelLabel}{cost}";
            }
            else
            {
                _status.Foreground = Palette.Red;
                _status.Text = error ?? "Yanıt boş geldi.";
            }
        }
    }
}
