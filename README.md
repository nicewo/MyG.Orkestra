<div align="center">
  <a href="https://myusufgultekin.web.app/"><img src="./assets/myg-project-banner.svg" alt="MYG ORKESTRA — MYG Tech" width="100%"></a>
  <p><img src="https://img.shields.io/badge/C%23-.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 10"> <img src="https://img.shields.io/badge/WPF-DESKTOP-0078D4?style=for-the-badge&logo=windows&logoColor=white" alt="WPF"> <img src="https://img.shields.io/badge/AI-AGENTS-7C3AED?style=for-the-badge" alt="AI agents"></p>
  <p><a href="https://myusufgultekin.web.app/">MYG TECH</a> · <a href="https://github.com/nicewo">GitHub Profile</a></p>
</div>

---

# MyG Orkestra

**GPT, Claude ve Gemini aynı masada: Windows için yerel yapay zekâ orkestratörü.**

MyG Orkestra, OpenAI GPT ve Anthropic Claude modellerini tek bir sohbette birlikte çalıştıran WPF masaüstü uygulamasıdır.
Google Gemini isteğe bağlı üçüncü modeldir; varsayılan olarak kapalıdır ve yalnızca kendi API anahtarınla açılır.
GPT ve Claude ister aboneliğin üzerinden (resmi `claude` ve `codex` CLI'leri), ister API anahtarıyla kullanılabilir.

## Özellikler

- **Üç sohbet modu** (açık model sayısına göre 1, 2 veya 3 model katılır)
  - **Tekli:** Mesaj seçili modele gider; sohbetin ortasında model değiştirilebilir, geçmiş korunur.
  - **Karşılaştır:** Aynı mesaj katılan modellere paralel gider, cevaplar yan yana gösterilir.
  - **Orkestra:** Önce seçili model yanıtlar; diğer katılanlar sırayla önceki cevapları görüp doğrular, ekler veya düzeltir.
- **Sohbet başına katılımcı seçimi:** Karşılaştır ve Orkestra modunda **KATILANLAR** düğmeleriyle hangi açık modellerin konuşacağını seçersin.
  En az bir model seçili kalır; seçim sohbetle birlikte kaydedilir. Eski sohbetler açık olan tüm modellerle açılır.
- **`@` ile yönlendirme:** Mesaja `@claude`, `@gpt` veya `@gemini` yazarak tek seferlik hedef seçilir.
  `@ikisi` Claude ve GPT'yi, `@hepsi` açık olan tüm modelleri çağırır. Etiketlenen modeller Ayarlar'da kapalıysa yok sayılır; hiçbiri açık değilse mesaj seçili modele gider.
- **İki bağlantı türü (model başına seçilir)**
  - **Abonelik (CLI):** Claude Code (`claude -p`) ve Codex CLI (`codex exec`) arka planda çalıştırılır; ek API ücreti çıkmaz.
    Sohbet için hafif çalışır: MCP yok, proje ayarı/CLAUDE.md yüklenmez, oturum diske yazılmaz, kısa sistem talimatı. Araçlar yalnızca izin verilirse açılır (bkz. Güvenlik).
  - **API:** Anahtarla, token başına ücretli. Microsoft.Extensions.AI `IChatClient` üzerinden resmi Anthropic ve OpenAI SDK'ları.
    Gemini yalnızca bu yolla çalışır (OpenAI uyumlu adres üzerinden).
- **Ortak geçmiş:** Her model yalnızca kendi mesajlarını "assistant" olarak görür; diğer modellerin cevapları etiketlenerek iletilir.
- **Akış (streaming) ve Durdur:** Cevaplar yazıldıkça görünür; Durdur, CLI süreç ağacını sonlandırır.
- **Klasör ve internet izni (yalnızca abonelik/CLI):** Erişim kartındaki 📁 ile bir klasör seç, **Okuma** veya **Yazma** ile erişim ver; 🌐 ile internet (web araması, sayfa okuma) açılıp kapatılır. Bu seçimler oturum bazında saklanır.
- **Maliyet ve token sayacı:** Her cevabın altında giriş/çıkış/önbellek token'ı, süre ve (Claude CLI için) API eşdeğeri maliyet; aylık özet.
- **Güvenli kayıt:** Sohbet geçmişi atomik yazılır; bozuk dosya silinmez, yedeklenir. API anahtarları Windows DPAPI ile şifreli saklanır.
- **PowerShell penceresi:** Manuel terminal; komutu sen yazarsın, her komut onayla çalışır. Modeller bu pencereyi kullanmaz. PowerShell 7 varsa o kullanılır.

## Ekran görüntüleri

Görüntüler uydurma demo veriyle üretilmiştir (`tools\screenshots.ps1`); gerçek sohbet, anahtar veya sağlayıcı isteği içermez.

![Orkestra modu](docs/screenshots/01-orkestra-modu.png)
![Karşılaştır modu](docs/screenshots/02-karsilastir-modu.png)
![Ayarlar](docs/screenshots/03-ayarlar.png)

## Kurulum

**[Son sürümü indir (Releases)](https://github.com/nicewo/MyG.Orkestra/releases/latest)** → `MyG.Orkestra-win-Setup.exe` dosyasını çalıştır.
Yönetici yetkisi gerekmez; program kendini otomatik günceller (açılışta denetler, üst çubuktaki yeşil butonla ya da kapanınca kurar).

Abonelikle kullanmak için ayrıca bir şey kurman gerekmez:

- **Claude Code** eksikse ilk açılışta Anthropic'in resmi betiğiyle (`irm https://claude.ai/install.ps1 | iex`) kendiliğinden kurulur.
  Betik indirdiği dosyanın SHA-256'sını doğrular; Claude Code kendini güncel tutar.
- **Codex CLI** eksikse OpenAI'nin npm'de yayınladığı Windows paketi (`@openai/codex@<sürüm>-win32-x64`) indirilir, SHA-512 ile
  doğrulanır ve `%LOCALAPPDATA%\MyGTech\Orkestra\araclar\codex` altına açılır. Node.js gerekmez; günde bir yeni sürüm denetlenir.
- Kurulumdan sonra resmi giriş penceresi (`claude auth login`, `codex login`) kendiliğinden açılır; tarayıcıda aboneliğinle giriş yaparsın.
  Giriş tamamlanınca sağ paneldeki kart yeşile döner. Elle kurmak/güncellemek için: **Ayarlar → CLI araçları**.

API ile kullanmak için anahtarı **Ayarlar** penceresinden gir.

### Gemini'yi açma

Gemini varsayılan olarak kapalıdır; GPT ve Claude'un davranışı değişmez. Açmak için üç adım:

1. [aistudio.google.com/apikey](https://aistudio.google.com/apikey) adresinden bir API anahtarı al.
2. **Ayarlar > Gemini** bölümünde anahtarı **API anahtarı** alanına yapıştır, **Gemini etkin** kutusunu işaretle ve **Kaydet**'e bas.
3. **Bağlantıyı test et** düğmesine bas. Test gerçek ama kısa bir istek gönderir ve çok az token harcar.

Sınırlar:

- Google AI Pro/Ultra aboneliği Orkestra'da kullanılamaz; Gemini yalnızca kendi API anahtarınla çalışır.
- Gemini'de dosya ve internet erişimi yoktur; yalnızca metin yanıtı üretir.
- Google, ücretsiz katmandaki içeriği ürünlerini geliştirmek için kullanabilir. Müşteri veya proje bilgisi gönderme.
- Bağlantı, Google'ın beta saydığı OpenAI uyumlu adresle kurulur; Google bu uyumluluğu değiştirebilir.
- Kullanılan model adı Ayarlar'daki **API modeli** alanından değiştirilebilir. Fiyat ve kota bilgisi Google tarafında değiştiği için burada yazılmaz; güncel değerleri Google'ın sayfalarından kontrol et.
- Gerçek Gemini hesabıyla uçtan uca denenmedi; bağlantı testi ve akış Google'ın yanıtına bağlıdır.

### Abonelik kullanımı hakkında

- `claude -p`, Anthropic'in resmi CLI'sinin belgelenmiş etkileşimsiz modudur; Orkestra programı değiştirmeden çalıştırır.
  Bu kullanım aboneliğin programatik kullanım hakkından düşer; claude.ai ve etkileşimli Claude Code limitlerini azaltmaz.
- Ortamda `ANTHROPIC_API_KEY` / `OPENAI_API_KEY` tanımlı olsa bile abonelik modunda CLI'ye aktarılmaz; yanlışlıkla API'den ücretlendirme olmaz.
- Sağlayıcıların abonelik koşulları değişebilir; güncel koşulları kendi hesabından kontrol et.

## Derleme, test, çalıştırma

Gereksinimler: Windows 10/11, .NET 10 SDK (veya daha yeni).

```powershell
dotnet build .\MyG.Orkestra.slnx
dotnet test --project .\MyG.Orkestra.Tests
dotnet run --project .\MyG.Orkestra.App
```

## Mimari

```text
MyG.Orkestra/
├── MyG.Orkestra.Core/        Mesaj/oturum modeli, güvenli kayıt, geçmiş çevirici, @ ayrıştırıcı, tur planlayıcı, IOrkProvider
├── MyG.Orkestra.Providers/   Claude CLI, Codex CLI, API (IChatClient) sağlayıcıları (Claude, GPT, Gemini), CLI çalıştırıcı, DPAPI ayarlar
├── MyG.Orkestra.App/         WPF arayüzü (modlar, akış, ayarlar, PowerShell penceresi)
├── MyG.Orkestra.Tests/       xUnit v3 testleri (sahte CLI ile uçtan uca dahil)
└── tools/Screenshots/        Demo veriyle ekran görüntüsü aracı (çözüme dahil değil)
```

Veriler: `%LOCALAPPDATA%\MyGTech\Orkestra\` altında `chats.json` (geçmiş), `settings.json` (ayarlar, anahtarlar şifreli),
`cli-calisma\` (CLI'lerin çalıştığı boş klasör).

Çökme kaydı: yakalanmayan hatalar `%LOCALAPPDATA%\MyGTech\Orkestra\crash.log` dosyasına yazılır; arayüz hatasında program açık kalır.

## Sürüm yayınlama

`main`'e uygulama dosyalarını değiştiren her push'ta GitHub Actions paketi Velopack ile üretip `v1.0.<çalıştırma no>` adıyla
Release olarak yayınlar (`.github/workflows/build.yml`). Yalnız README/docs/tools değişikliklerinde release çıkmaz.
Elle yayın: Actions → build → Run workflow.

## Yol haritası

- Görev modu: modellere onaylı PowerShell komutu, görev planlama
- İşlem geçmişi ve audit log
- Uzun sohbetlerde otomatik özetleme

## Güvenlik

Aşağıdaki maddeler kaynak koddan (`MyG.Orkestra.Providers/Cli/ClaudeCliProvider.cs`, `CodexCliProvider.cs`) çıkarılmıştır; gerçek CLI davranışı donanımda doğrulanmadı.

- **Varsayılan:** Yeni oturumda çalışma klasörü seçili değildir; modeller hiçbir klasöre erişmez.
- **İnternet varsayılan olarak açıktır.** Ayarlar'daki "Yeni oturumlarda internet açık başlasın" seçeneği varsayılan olarak işaretlidir; oturumda 🌐 ile kapatabilirsin. İnternet yalnızca web araması ve sayfa okumayı kapsar.
- **Klasör okuma:** Klasör seçip **Okuma** verirsen modeller o klasördeki dosyaları okuyabilir ve arayabilir.
- **Klasör yazma:** **Yazma** verirsen modeller yalnızca o klasörün içinde dosya oluşturup değiştirebilir. Yazma açarken bir kez onay penceresi çıkar; sonrasında dosyalar **onay sorulmadan değişir**. Model değiştirdiği dosyaları yanıtında listelemesi istenir, ama bu bir güvence değildir; program geri alma sunmaz. Önemli klasörü yedekle veya git deposu içinde kullan.
- **Claude:** Kabuk (Bash/PowerShell) komutu verilmez. Kullanabildiği araçlar: klasör okuma için `Read`, `Glob`, `Grep`; yazma için ek olarak `Edit`, `Write`; internet için `WebSearch`, `WebFetch`. İzin istemeyi gerektiren her işlem (ör. klasör dışı okuma) onaysız olarak reddedilir.
- **GPT (Codex):** Codex kendi araçlarıyla sandbox içinde komut çalıştırabilir; onay sorulmaz (`approval_policy="never"`). Sınır sandbox'tır: klasör okuma modunda salt okunur (`read-only`), yazma modunda yalnızca seçilen klasörde (`workspace-write`). Klasör seçilmezse çalışma dizini boş `cli-calisma` klasörüdür. Windows'ta sandbox türü Codex ayarındaki `[windows] sandbox` değerinden alınır, yoksa `unelevated` kullanılır; klasör izni yoksa komutlar kapalı kalır. Yazma sınırı Windows'ta denendi; **okuma klasörle sınırlı değildir**, GPT klasör dışındaki dosyaları da okuyabilir.
- **API modu (Claude, GPT ve Gemini):** Klasör ve internet izni verilmez; modeller yalnızca metin yanıtı üretir.
- **Gemini:** Yalnızca API modunda çalışır; klasör, internet ve komut erişimi yoktur. Anahtar DPAPI ile şifreli saklanır.
- PowerShell penceresinde komutları kullanıcı yazar; her komut ayrı onaylanır. Modeller bu pencereyi kullanmaz.
- API anahtarları kaynak koduna, GitHub'a veya ortam değişkenine yazılmaz.

## Lisans

MIT. Ayrıntılar için [LICENSE](LICENSE). © 2026 Muhammed Yusuf Gültekin (MYG TECH). Üçüncü taraf bileşenler: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

---

**MyGTech · MyG Orkestra**
