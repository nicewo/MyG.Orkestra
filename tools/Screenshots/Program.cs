using System.Collections;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MyG.Orkestra.App;

namespace MYG.Screenshots;

/// <summary>
/// MyG Orkestra ekran görüntüleri. Kullanım: MyG.Orkestra.Screenshots.exe &lt;çıktı klasörü&gt;
/// Hiçbir yapay zekâ sağlayıcısına istek atılmaz, gerçek API anahtarı görüntülenmez; sohbetler, görev ve
/// sağlayıcı bilgileri uydurmadır. Sohbet geçmişi dosyasına yazılmaz (kaydetme metotları çağrılmaz).
/// </summary>
internal static class Program
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [STAThread]
    private static int Main(string[] args)
    {
        var outDir = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine("docs", "screenshots"));
        // MainWindow kurucusu geçmiş dosyası yoksa boş bir oturum kaydeder; araç oluşturduysa sonunda siler.
        var historyDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyGTech", "Orkestra");
        var historyFile = Path.Combine(historyDir, "chats.json");
        var historyExisted = File.Exists(historyFile);
        var dirExisted = Directory.Exists(historyDir);
        try
        {
            Shot.Watchdog(90);
            Shot.UseResourcesOf(typeof(App).Assembly);
            var app = new App();
            app.InitializeComponent();
            Shot.SkipAppStartup();

            var window = new MainWindow();
            if (!historyExisted)
            {
                if (File.Exists(historyFile)) File.Delete(historyFile);
                if (!dirExisted && Directory.Exists(historyDir) && !Directory.EnumerateFileSystemEntries(historyDir).Any())
                    Directory.Delete(historyDir);
            }

            var sessions = Field<IList>(window, "_sessions");
            sessions.Clear(); // gerçek geçmiş bellekten de atılır
            var sessionType = typeof(MainWindow).GetNestedType("ChatSession", BindingFlags.NonPublic)!;
            var messageType = typeof(MainWindow).GetNestedType("ChatMessage", BindingFlags.NonPublic)!;
            var first = Session(sessionType, messageType, Demo.TaskTitle, Demo.TaskChat);
            var second = Session(sessionType, messageType, Demo.PolicyTitle, Demo.PolicyChat);
            var third = Session(sessionType, messageType, "S7-1200 DB okuma sınıfı", Demo.OtherChat);
            sessions.Add(first);
            sessions.Add(second);
            sessions.Add(third);

            Demo.ApplyStatus(window);
            SetField(window, "_currentSession", first);
            var host = Shot.Adopt(window, 1440, 900);
            // Adopt kaynakları host'a taşıdı; oturum listesi yeniden çizilirken NavButton stili bulunabilsin
            window.Resources = host.Resources;
            Demo.ReplaceRightPanel(host);
            Invoke(window, "RenderCurrentSession");
            Invoke(window, "RenderSessionList");
            ((ScrollViewer)window.FindName("ChatScrollViewer")!).ScrollToTop(); // görev isteği ve plan görünsün
            Console.WriteLine("adım: görüntü alınıyor");
            Shot.Save(host, Path.Combine(outDir, "01-gorev-akisi.png"));

            SetField(window, "_currentSession", second);
            Demo.SetActiveTask(host, Demo.PolicyTask);
            Invoke(window, "RenderCurrentSession");
            Invoke(window, "RenderSessionList");
            Console.WriteLine("adım: görüntü alınıyor");
            Shot.Save(host, Path.Combine(outDir, "02-arac-izin-politikasi.png"));

            var settings = new ApiSettingsWindow();
            Field<PasswordBox>(settings, "_keyBox").Password = "sk-demo-0000000000000000"; // uydurma; gerçek anahtar silinir
            var status = Field<TextBlock>(settings, "_status");
            status.Foreground = new SolidColorBrush(Color.FromRgb(116, 196, 132));
            status.Text = "Bağlantı başarılı! API anahtarı kaydedildi. Orkestra sohbeti kullanıma hazır.";
            var settingsHost = Shot.Adopt(settings, 560, 300);
            Console.WriteLine("adım: görüntü alınıyor");
            Shot.Save(settingsHost, Path.Combine(outDir, "03-api-ayarlari.png"));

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

    private static object Session(Type sessionType, Type messageType, string title, (bool User, string Text)[] chat)
    {
        var session = Activator.CreateInstance(sessionType)!;
        sessionType.GetProperty("Title")!.SetValue(session, title);
        var messages = (IList)sessionType.GetProperty("Messages")!.GetValue(session)!;
        foreach (var (user, text) in chat)
        {
            var m = Activator.CreateInstance(messageType)!;
            messageType.GetProperty("Sender")!.SetValue(m, user ? "SEN" : "ORKESTRA");
            messageType.GetProperty("Text")!.SetValue(m, text);
            messageType.GetProperty("IsUser")!.SetValue(m, user);
            messages.Add(m);
        }
        return session;
    }

    private static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, Private)!.GetValue(target)!;

    private static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, Private)!.SetValue(target, value);

    private static void Invoke(MainWindow window, string method, params object[] args) =>
        typeof(MainWindow).GetMethod(method, Private)!.Invoke(window, args);
}

internal static class Demo
{
    public const string TaskTitle = "Delta PLC Modbus register haritasını CSV'den içe aktar";
    public const string PolicyTitle = "Araç ve izin politikası";

    public static readonly (string Title, string Detail) TaskInfo =
        ("Modbus haritası içe aktarma", "5 adımın 5'i tamamlandı · doğrulama başarılı · 128 register");
    public static readonly (string Title, string Detail) PolicyTask =
        ("İzin politikası taslağı", "3 adımın 2'si tamamlandı · onay bekleyen araç: PowerShell");

    public static readonly (bool, string)[] TaskChat =
    [
        (true, "Delta DVP28SV PLC'nin Modbus register haritasını pano_fan_haritasi.csv dosyasından içe aktar. Adresleri doğrula, çakışma varsa raporla."),
        (false, "Görevi anladım. Planım:\n\n1. CSV'yi oku ve sütunları doğrula (Ad, Adres, Tip, Ölçek, Birim)\n2. D ve M adreslerini Modbus holding/coil adreslerine çevir (D0 → 4096, M0 → 2048)\n3. Çakışan ve aralık dışı adresleri tara\n4. Haritayı JSON olarak kaydet\n5. Doğrulama: 10 rastgele satırı yeniden hesapla\n\nDosya okuma ve yazma araçları için izin gerekiyor; salt okunur olarak başlıyorum."),
        (false, "Çağrılan araçlar:\n\n• dosya.oku  pano_fan_haritasi.csv  → izin: SALT OKUNUR  ✔\n• csv.dogrula  5 sütun, 128 satır  ✔\n• modbus.adres_cevir  D→4096+, M→2048+  ✔\n• harita.cakisma_tara  0 çakışma, 0 aralık dışı  ✔\n• dosya.yaz  harita.json  → izin: KULLANICI ONAYI  ✔ onaylandı"),
        (false, "Doğrulama sonucu: 128 register içe aktarıldı. 10 örnek satır yeniden hesaplandı, tamamı eşleşti (D100 → 4196, M10 → 2058, D1000 → 5096). Çakışma yok.\n\nNot: Ölçek sütunu boş olan 3 satıra varsayılan 1.0 uygulandı; hangi satırlar olduğunu raporda işaretledim. PLC'ye bağlanılmadı, yalnızca dosya işlendi."),
    ];

    public static readonly (bool, string)[] PolicyChat =
    [
        (true, "Orkestra'nın hangi araçları hangi izinle çalıştırabileceğini özetle."),
        (false, "Araç izin politikası (taslak):\n\n• Dosya okuma: çalışma klasörü içinde serbest\n• Dosya yazma: her işlemde kullanıcı onayı\n• Git: yalnızca durum ve fark okuma serbest; commit ve push kapalı\n• PowerShell: varsayılan KAPALI; açıldığında her komut onaya düşer\n• Ağ ve donanım erişimi: kapalı"),
        (true, "PowerShell için sadece listeleme komutlarına izin ver, silme ve kurulum komutları hep reddedilsin."),
        (false, "Anlaşıldı. Önerilen kural:\n\n• İzinli: Get-ChildItem, Get-Content, Get-Date\n• Reddedilen: Remove-Item, Install-*, Set-ExecutionPolicy, ağ komutları\n• Diğer her şey: kullanıcı onayı\n\nKuralı etkinleştirmeden önce onayına sunuyorum."),
    ];

    public static readonly (bool, string)[] OtherChat =
    [
        (true, "S7-1200 DB bloklarını okuyan C# sınıfının iskeletini hazırla."),
        (false, "Sharp7 tabanlı bir DbReader sınıfı taslağı hazır; bağlantı kodu bilerek boş bırakıldı."),
    ];

    public static void ApplyStatus(MainWindow window)
    {
        var text = (TextBlock)window.FindName("ApiStatusText")!;
        text.Text = "OPENAI HAZIR";
        text.Foreground = new SolidColorBrush(Color.FromRgb(116, 196, 132));
    }

    /// <summary>Sağ paneldeki sabit metinleri demo karşılıklarıyla değiştirir (anahtarlar maskeli).</summary>
    public static void ReplaceRightPanel(Window host)
    {
        var map = new Dictionary<string, string>
        {
            ["API henüz yapılandırılmadı"] = "3 sağlayıcıdan 2'si yapılandırıldı",
            ["Bekleyen görev yok"] = TaskInfo.Title,
            ["Bir sonraki aşamada görev planlama ve adım takibi eklenecek."] = TaskInfo.Detail,
        };
        var providers = new Queue<string>(["sk-••••", "sk-ant-••••", "Yapılandırılmadı"]);
        foreach (var tb in All<TextBlock>(host))
        {
            if (map.TryGetValue(tb.Text, out var repl)) tb.Text = repl;
            else if (tb.Text == "Yapılandırılmadı" && providers.Count > 0) tb.Text = providers.Dequeue();
        }
    }

    public static void SetActiveTask(Window host, (string Title, string Detail) task)
    {
        var tbs = All<TextBlock>(host).ToList();
        var title = tbs.First(t => t.Text == TaskInfo.Title);
        var detail = tbs.First(t => t.Text == TaskInfo.Detail);
        title.Text = task.Title;
        detail.Text = task.Detail;
    }

    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T t) yield return t;
            foreach (var d in All<T>(child)) yield return d;
        }
    }
}
