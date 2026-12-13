using System.Collections;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using MyG.Orkestra.App;
using MyG.Orkestra.Core;
using MyG.Orkestra.Providers;

namespace MYG.Screenshots;

/// <summary>
/// MyG Orkestra ekran görüntüleri. Kullanım: MyG.Orkestra.Screenshots.exe &lt;çıktı klasörü&gt;
/// Hiçbir yapay zekâ sağlayıcısına istek atılmaz, CLI çalıştırılmaz, gerçek API anahtarı görüntülenmez;
/// sohbetler ve sağlayıcı durumları uydurmadır. Sohbet geçmişine ve ayar dosyasına yazılmaz.
/// Görüntüler uygulamanın gerçekte var olan ekranlarıdır (Orkestra modu, Karşılaştır modu, Ayarlar).
/// </summary>
internal static class Program
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [STAThread]
    private static int Main(string[] args)
    {
        var outDir = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine("docs", "screenshots"));
        try
        {
            Shot.Watchdog(90);
            // PATH boşaltılır: pencere açılışındaki sağlayıcı kontrolü claude/codex'i bulamaz ve hiçbir CLI başlatılmaz.
            Environment.SetEnvironmentVariable("PATH", "");
            // Ortamdaki gerçek anahtarlar (eski sürümün OPENAI_API_KEY'i gibi) ayarlar ekranında "kayıtlı" görünmesin.
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", null);
            Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", null);
            Shot.UseResourcesOf(typeof(App).Assembly);
            var app = new App();
            app.InitializeComponent();
            Shot.SkipAppStartup();

            var window = new MainWindow();
            Shot.Pump(400); // açılıştaki (boş PATH ile anında biten) kontrol tamamlansın, sonra demo durum yazılsın

            var sessions = Field<List<OrkSession>>(window, "_sessions");
            sessions.Clear(); // gerçek geçmiş yalnızca bellekten atılır, dosyaya dokunulmaz
            var orkestra = Demo.OrkestraSession();
            var compare = Demo.CompareSession();
            sessions.AddRange([orkestra, compare, Demo.Small("S7-1200 MB_MASTER parametreleri", ChatMode.Tekli),
                Demo.Small("ESP32 Preferences ile IP saklama", ChatMode.Orkestra)]);

            SetField(window, "_providers", new Dictionary<string, IOrkProvider>
            {
                [ProviderIds.Claude] = new DemoProvider(ProviderIds.Claude, "sonnet"),
                [ProviderIds.OpenAi] = new DemoProvider(ProviderIds.OpenAi, "varsayılan")
            });
            var status = Field<Dictionary<string, ProviderStatus>>(window, "_status");
            status.Clear();
            status[ProviderIds.Claude] = new ProviderStatus(true, "2.1.346");
            status[ProviderIds.OpenAi] = new ProviderStatus(true, "codex 0.177.4");

            SetField(window, "_current", orkestra);
            var host = Shot.Adopt(window, 1440, 900);
            window.Resources = host.Resources; // oturum listesi yeniden çizilirken NavButton stili bulunabilsin
            Invoke(window, "UpdateProviderCards");
            Invoke(window, "RenderAll");
            ((TextBlock)window.FindName("StatusBarText")!).Text = "Claude yanıtladı · 6.8 sn";
            ((ScrollViewer)window.FindName("ChatScrollViewer")!).ScrollToTop();
            Console.WriteLine("adım: Orkestra modu");
            Shot.Save(host, Path.Combine(outDir, "01-orkestra-modu.png"));

            SetField(window, "_current", compare);
            Invoke(window, "RenderAll");
            ((TextBlock)window.FindName("StatusBarText")!).Text = "GPT yanıtladı · 5.1 sn";
            ((ScrollViewer)window.FindName("ChatScrollViewer")!).ScrollToTop();
            Console.WriteLine("adım: Karşılaştır modu");
            Shot.Save(host, Path.Combine(outDir, "02-karsilastir-modu.png"));

            var demoSettings = new OrkSettings();
            demoSettings.Claude.ApiKeyProtected = null;
            demoSettings.OpenAi.ApiKeyProtected = null;
            var settings = new SettingsWindow(demoSettings);
            var settingsHost = Shot.Adopt(settings, 760, 860);
            Console.WriteLine("adım: Ayarlar");
            Shot.Save(settingsHost, Path.Combine(outDir, "03-ayarlar.png"));

            Environment.Exit(0);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            Environment.Exit(1);
            return 1;
        }
    }

    private static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, Private)!.GetValue(target)!;

    private static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, Private)!.SetValue(target, value);

    private static void Invoke(MainWindow window, string method, params object[] args) =>
        typeof(MainWindow).GetMethod(method, Private)!.Invoke(window, args);
}

/// <summary>Hiçbir şey çalıştırmayan sahte sağlayıcı (yalnızca etiketler için).</summary>
internal sealed class DemoProvider(string id, string model) : IOrkProvider
{
    public string Id => id;
    public string DisplayName => ProviderIds.DisplayName(id);
    public string Backend => "Abonelik (CLI)";
    public string ModelLabel => model;
    public Task<ProviderStatus> CheckAsync(CancellationToken cancellationToken = default) => Task.FromResult(new ProviderStatus(true, "demo"));

    public async IAsyncEnumerable<ProviderEvent> StreamAsync(ProviderRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        yield break;
    }
}

/// <summary>Uydurma ama teknik olarak doğru demo sohbetleri.</summary>
internal static class Demo
{
    private static readonly DateTime Now = DateTime.Now;

    private static OrkMessage User(string text, string turn) => new() { Author = ProviderIds.User, Text = text, TurnId = turn, Time = Now };

    private static OrkMessage Reply(string id, string model, string text, string turn, long input, long cached, long output, double? cost, double sec, bool parallel = false) => new()
    {
        Author = id, Model = model, Backend = "Abonelik (CLI)", Text = text, TurnId = turn, Parallel = parallel,
        InputTokens = input, CachedTokens = cached, OutputTokens = output, CostUsd = cost, DurationSeconds = sec, Time = Now
    };

    public static OrkSession OrkestraSession() => new()
    {
        Title = "Delta DVP-28SV Modbus adresleri",
        Mode = ChatMode.Orkestra,
        Primary = ProviderIds.OpenAi,
        Messages =
        [
            User("Delta DVP-28SV'de D0 ve M0'ı Modbus RTU ile bir HMI'dan okuyacağım. Adresleri ve fonksiyon kodlarını ver.", "t1"),
            Reply(ProviderIds.OpenAi, "varsayılan", "Delta DVP serisinde Modbus adresleri sabit ofsetlidir:\n\n" +
                "• D0 → 0x1000 (4096), holding register. Okuma FC03, tek yazma FC06, çoklu yazma FC16.\n" +
                "• M0 → 0x0800 (2048), coil. Okuma FC01, tek yazma FC05, çoklu yazma FC15.\n\n" +
                "Örnek: D100 → 0x1064 (4196), M10 → 0x080A (2058).", "t1", 2840, 2304, 162, null, 5.4),
            Reply(ProviderIds.Claude, "claude-sonnet-5-5", "GPT'nin adresleri doğru. İki saha notu ekliyorum:\n\n" +
                "1. HMI yazılımı 1 tabanlı 4xxxx gösterimi kullanıyorsa D0'ı 404097 olarak girmen gerekebilir; 0 tabanlı yazılımlarda 4096 kalır. " +
                "İlk bağlantıda D0'a bilinen bir değer yazıp HMI'da okuyarak ofseti doğrula.\n" +
                "2. DVP'nin COM ayarı (D1036/D1120) ile HMI'nın baud, parite ve istasyon numarası aynı olmalı; varsayılan 9600, 7E1, ASCII'dir. " +
                "RTU kullanacaksan PLC tarafında RTU moduna geçmeyi unutma.", "t1", 3120, 2560, 241, 0.0068, 6.8)
        ]
    };

    public static OrkSession CompareSession() => new()
    {
        Title = "RS485 sonlandırma direnci",
        Mode = ChatMode.Karsilastir,
        Primary = ProviderIds.Claude,
        Messages =
        [
            User("RS485 hattında 120 Ω sonlandırma direncini nereye takmalıyım? 6 cihazlık bir hat var, en uzak cihaz 180 m.", "t2"),
            Reply(ProviderIds.Claude, "claude-sonnet-5-5", "Yalnızca hattın iki fiziksel ucuna birer tane: master (PLC) tarafı ve en uzaktaki cihaz. " +
                "Aradaki 4 cihaza direnç takma; fazla sonlandırma sinyal seviyesini düşürür.\n\n" +
                "Kablolamayı daisy-chain yap, yıldız bağlantıdan kaçın. 180 m ve 9600–115200 baud için bükümlü çift ekranlı kablo yeterli. " +
                "Hat boşta kararsızsa master tarafına bias (pull-up/pull-down) ekle.", "t2", 1980, 0, 188, 0.0041, 4.6, parallel: true),
            Reply(ProviderIds.OpenAi, "varsayılan", "Kural: sonlandırma hattın iki ucunda olur.\n\n" +
                "• Uç 1: master (PLC/HMI)\n• Uç 2: zincirdeki son cihaz (180 m'deki)\n• Ara cihazlar: sonlandırmasız\n\n" +
                "Birçok sürücü ve PLC'de dahili 120 Ω DIP anahtarı vardır; harici direnç takmadan önce bunları kontrol et, " +
                "aksi halde aynı uçta iki direnç paralel olur (60 Ω).", "t2", 2210, 0, 171, null, 5.1, parallel: true)
        ]
    };

    public static OrkSession Small(string title, ChatMode mode) => new()
    {
        Title = title,
        Mode = mode,
        Messages = [User(title, "s"), Reply(ProviderIds.Claude, "claude-sonnet-5-5", "…", "s", 900, 0, 120, 0.002, 3.0)]
    };
}
