# Çökme kaydı
model: haiku
max_turns: 15

Program çökünce iz bırakmıyor. `MyG.Orkestra.App/Services/CrashLog.cs` dosyasını aşağıdaki kodla oluştur (NAMESPACE = `MyG.Orkestra.App.Services`):

```csharp
using System.IO;
using System.Windows;

namespace MyG.Orkestra.App.Services;

/// <summary>Yakalanmayan hataları crash.log'a yazar. Arayüz hatasında program açık kalır.</summary>
internal static class CrashLog
{
    private static readonly object Gate = new();
    private static string _file = "";

    public static void Install(Application app, string folder)
    {
        _file = Path.Combine(folder, "crash.log");
        app.DispatcherUnhandledException += (_, e) => { Write("Arayüz", e.Exception); e.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write("Program", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { Write("Görev", e.Exception); e.SetObserved(); };
    }

    private static void Write(string source, Exception? ex)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                if (File.Exists(_file) && new FileInfo(_file).Length > 1_000_000) File.Move(_file, _file + ".old", true);
                File.AppendAllText(_file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{source}] {ex}{Environment.NewLine}");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
```

`MyG.Orkestra.App/App.xaml.cs` içinde `OnStartup`'ta `base.OnStartup(e);` satırından hemen sonra `CrashLog.Install(this, <klasör>);` çağır. Klasör: `Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyGTech", "Orkestra")`
`App` sınıfında `OnStartup` yoksa `protected override void OnStartup(StartupEventArgs e)` ekle; `App.xaml` içindeki `StartupUri` aynen kalır.
Başka dosyaya dokunma.

## Ortak kurallar
- Arayüz metinleri Türkçe, mevcut tema ve stil kaynakları kullanılır. Yeni NuGet paketi yalnız görev açıkça isterse.
- Kayıtlı ayar ve dosya biçimleri geriye uyumlu kalır (yeni alanlar isteğe bağlı).
- Yeni mantık arayüzden ayrı bir sınıfta olur ve test edilir.
- Kullanıcıya görünen yeni özellik README'ye 1-2 satırla eklenir. Uydurma teknik veri (register, sipariş no, arıza kodu) yazılmaz.

## Verify
`dotnet build MyG.Orkestra.slnx -v q -nologo` ve `dotnet test --solution MyG.Orkestra.slnx --no-build` (olmazsa `dotnet test --project MyG.Orkestra.Tests`)


## Result (2026-12-24 21:18, haiku)
Local build: dotnet ok

Çökme kaydı eklendi; build ve testler geçti. Ancak `CrashLog.cs` satır sonları LF, repodaki diğer dosyalar CRLF. Bunu düzeltmeye çalıştım, sandbox satır sonu komutlarını engelledi; derlemeyi etkilemiyor.
**Yapılanlar**
- `MyG.Orkestra.App/Services/CrashLog.cs`: görevdeki kodla oluşturuldu. Dosya SDK-stil csproj'da olduğu için ayrıca `<Compile Include>` gerekmedi.
- `MyG.Orkestra.App/App.xaml.cs`: `OnStartup` eklendi, `base.OnStartup(e)` sonrası `CrashLog.Install(...)` çağrılıyor. Dosyaya `using MyG.Orkestra.App.Services;` eklendi, yoksa derleme hata verdi. `App.xaml` ve `StartupUri` değişmedi.
- `README.md`: kullanıcıya görünen özellik için 1 satır (`crash.log` konumu). Görevin "başka dosyaya dokunma" kuralıyla çakışıyor. Ortak kurallardaki README zorunluluğunu uyguladım; istemezsen bu satırı kaldırabilirsin.
**Karar/notlar**
- `docs/AUDIT.md` yok, okunmadı.
- `CrashLog` için birim test eklemedim. Görev yalnızca belirtilen dosyalara dokunmamı istiyor ve mantık statik event handler'larında olduğu için test yazmak ek dosya/refactor gerektirir.
- Donanım testi yapılmadı; çökme yolu gerçek bir kaza ile denenmedi.
Build: `dotnet build MyG.Orkestra.slnx -v q -nologo` → başarılı, 0 uyarı, 0 hata.
Test: `dotnet test --solution MyG.Orkestra.slnx --no-build` → 48 toplam, 43 başarılı, 0 başarısız, 5 atlandı (CLI entegrasyon testleri, sahte betik bash gerektiriyor).
STATUS: SUCCESS
Files changed: MyG.Orkestra.App/Services/CrashLog.cs (yeni), MyG.Orkestra.App/App.xaml.cs, README.md
Build/Test: `dotnet build MyG.Orkestra.slnx -v q -nologo` → başarılı (0 uyarı, 0 hata); `dotnet test --solution MyG.Orkestra.slnx --no-build` → 43 başarılı, 0 başarısız, 5 atlandı
Remaining: CrashLog.cs satır sonları LF (repo CRLF); CrashLog için birim test yok; çökme yolu donanımda doğrulanmadı.
