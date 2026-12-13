model: sonnet
max_turns: 40
# T90 Site için demo veriyle ekran görüntüsü aracı — MyG JARVIS

## Bu uygulamaya özel notlar
Uygulama: `MyG.JARVIS.App/` (WPF, net10.0-windows, `StartupUri="MainWindow.xaml"`, slnx: `MyG.JARVIS.slnx`).
- ÇOK ÖNEMLİ: hiçbir yapay zekâ sağlayıcısına istek atılmayacak, API anahtarı okunmayacak/gösterilmeyecek, dosya/Git/PowerShell aracı çalıştırılmayacak.
- Demo içerik: örnek bir sohbet/görev akışı ("Delta PLC Modbus register haritasını CSV'den içe aktar" gibi bir görev,
  planlanan adımlar, çağrılan araçlar ve doğrulama sonucu), sağlayıcı listesi (anahtarlar maskeli: `sk-••••`).
- Çekilecek ekranlar: ana pencere (görev/sohbet görünümü), varsa ayarlar/sağlayıcılar ve araç/izin politikası ekranı.

## Amaç
Sitedeki (mygultekin-site) ürün/proje kartı için bu uygulamanın **demo veriyle** ekran görüntülerini üreten,
yalnızca geliştiricinin çalıştırdığı bir araç yaz ve görüntüleri üret. Uygulamanın kendisi BOZULMAYACAK.

## Örnek alınacak hazır uygulama (birebir aynı deseni kullan)
Aynı iş daha önce MyG.SiparisForm, MYG.HmiVncPanel ve MyG.ComManager repolarında yapıldı. Referans dosyalar bu repoya kopyalandı,
önce bunları oku ve uyarla (repo dışını okumaya çalışma):
- `tasks/ref/SiparisForm-screenshots.ps1.txt`      → `tools/screenshots.ps1` örneği
- `tasks/ref/SiparisForm-Screenshots.csproj.txt`   → `tools/Screenshots/Screenshots.csproj` örneği
- `tasks/ref/SiparisForm-Program.cs.txt`           → Demo verisi + sayfa sayfa çekim örneği
- `tasks/ref/Shot.cs.txt`                          → ortak yardımcı (WPF uygulamalarında `tools/Screenshots/Shot.cs` olarak ZATEN yerleştirildi; değiştirmeden kullan)

Desenin özü: uygulamanın `App` nesnesi oluşturulur, `InitializeComponent()` ile kaynaklar yüklenir,
`Shot.SkipAppStartup()` ile gerçek açılış (OnStartup / StartupUri) iptal edilir, ana pencere demo servis/veriyle
kurulur ama HİÇ GÖSTERİLMEZ, `Shot.Adopt()` ile içeriği ekran dışı bir pencereye taşınır, `Shot.Save()` ile 2x PNG alınır.
Private metot/alanlara gerekiyorsa reflection ile erişilir (uygulama koduna public API eklemek yerine).

## Kurallar (kesin)
1. Uygulamanın kaynak koduna DOKUNMA. Tek istisna: demo veri başka türlü verilemiyorsa, davranışı değiştirmeyen
   en küçük ek (ör. `internal` bir kurucu / `InternalsVisibleTo("<AracAdı>")`). Böyle bir ek yaptıysan sonuçta yaz.
2. Araç çözüme (.sln/.slnx) EKLENMEZ; CI/kurulum paketi/release'e girmez. csproj başına SiparisForm'daki açıklama yorumunu koy.
3. Araç gerçek dünyaya hiçbir şey yapmaz: ağ, port, PLC, seri port, sürücü kurulumu, registry, güncelleme denetimi,
   kullanıcı ayar dosyasına yazma, dış API çağrısı YOK. Ayar/veri gerekiyorsa `%TEMP%\myg-screenshots\<Uygulama>-demo-veri`
   altında uydurma veri kur, iş bitince sil.
4. Demo veri gerçekçi ama UYDURMA olsun (Türkçe, endüstriyel otomasyon bağlamı: Delta/Siemens PLC, fırın, pano vb.).
   Gerçek kişi adı, gerçek IP, gerçek müşteri/firma, şifre, token görünmesin. IP gerekiyorsa 192.168.1.x kullan.
5. Watchdog (90 sn) kullan; araç asla ekranda pencere/MessageBox bırakmasın.
6. Hedef çerçeve uygulamanın csproj'undaki `TargetFramework` ile AYNI olsun.

## Çıktılar
- `tools/Screenshots/Screenshots.csproj`, `tools/Screenshots/Program.cs`, `tools/Screenshots/Shot.cs`
- `tools/screenshots.ps1` (SiparisForm'dakinin uyarlanmışı; sahibi çift tıklayıp tekrar üretebilsin)
- `docs/screenshots/NN-kisa-ad.png` — 2 ile 4 arası görüntü, uygulamanın en anlamlı ekranları (aşağıdaki listeye bak).
  Pencere boyutu 1440x900 (uygulamaya uymuyorsa makul başka bir boyut), Scale=2.
- `docs/screenshots/captions.txt` — her satır: `dosya-adı.png | Kısa Türkçe açıklama` (site galerisinde başlık olacak).
- README'de "Ekran görüntüleri" bölümü yoksa ekle (docs/screenshots'taki PNG'leri gösteren markdown).

## Verify
- `dotnet build <uygulamanın sln/slnx'i>` hâlâ geçmeli (araç çözümde olmadığı için etkilenmemeli).
- `dotnet run --project tools/Screenshots -c Release -- docs/screenshots` çalışmalı ve çıkış kodu 0 olmalı.
- Üretilen HER PNG'yi Read ile aç ve bak: boş/siyah değil, demo veri görünüyor, yazılar okunuyor, gerçek veri/ayar yok.
  Bozuk görüntü varsa düzelt ve yeniden üret.
- `git status` ile uygulama kaynak dosyalarında (tools/, docs/, README dışında) değişiklik olmadığını doğrula.


## Result (2026-12-13 21:07, sonnet)
Local build: dotnet ok

T90'ın üç ekran görüntüsü demo veriyle üretildi ve açıp tek tek baktım: boş ya da siyah değiller, yazılar okunuyor, gerçek veri görünmüyor. Uygulama kaynağına dokunmadım.
- **Görüntüler (1440x900, 2x):**
  - `01-gorev-akisi.png`: Delta PLC Modbus haritası görevi; plan, çağrılan araçlar ve doğrulama sonucu.
  - `02-arac-izin-politikasi.png`: araç ve izin politikası sohbeti.
  - `03-api-ayarlari.png`: API ayarları penceresi, anahtar maskeli.
- **Sağlayıcı kartları:** `sk-••••`, `sk-ant-••••` ve Gemini için "Yapılandırılmadı" gösteriliyor. API Ayarları penceresindeki anahtar uydurma ve maskeli.
- **İstek ve araç çağrısı:** AI sağlayıcısına istek atılmıyor ve PowerShell/dosya/Git aracı çalıştırılmıyor. PowerShell penceresini bilerek çekmedim.
- **Sohbet geçmişi dosyası:** `MainWindow` kurucusu `%LOCALAPPDATA%\MyGTech\JARVIS\chats.json` dosyasını okuyor ve dosya yoksa oluşturuyor. Araç bu dosyayı kendi oluşturduysa siliyor; gerçek geçmiş bellekten atılıp yerine demo oturumlar konuyor. Önceden vardıysa dosyayı değiştirmiyor.
- **Uygulama kaynağı:** `git status`'ta `MyG.JARVIS.App/` altında değişiklik yok; yalnızca `tools/`, `docs/screenshots/`, `README.md` ve `tasks/` var. `InternalsVisibleTo` ya da başka bir ek de yapmadım, reflection yetti.
Hepsi `tools/` ve `docs/screenshots/` altında. Çözüm dosyasına eklenmedi. README'ye "Ekran görüntüleri" bölümü eklendi.
STATUS: SUCCESS
Files changed: tools/Screenshots/Screenshots.csproj, tools/Screenshots/Program.cs, tools/screenshots.ps1, docs/screenshots/01-gorev-akisi.png, docs/screenshots/02-arac-izin-politikasi.png, docs/screenshots/03-api-ayarlari.png, docs/screenshots/captions.txt, README.md (tools/Screenshots/Shot.cs önceden vardı, değiştirilmedi)
Build/Test: `dotnet build MyG.JARVIS.slnx` geçti (0 uyarı, 0 hata); `dotnet run --project tools/Screenshots -c Release -- docs/screenshots` çalıştı, 3 PNG üretildi, hata yok; 3 PNG Read ile kontrol edildi. `tools/screenshots.ps1`'i çalıştırmadım, yalnızca yazdım.
Remaining: none
