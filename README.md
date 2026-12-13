<div align="center">
  <a href="https://myusufgultekin.web.app/"><img src="./assets/myg-project-banner.svg" alt="MYG ORKESTRA — MYG Tech" width="100%"></a>
  <p><img src="https://img.shields.io/badge/C%23-.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 10"> <img src="https://img.shields.io/badge/WPF-DESKTOP-0078D4?style=for-the-badge&logo=windows&logoColor=white" alt="WPF"> <img src="https://img.shields.io/badge/AI-AGENTS-7C3AED?style=for-the-badge" alt="AI agents"></p>
  <p><a href="https://myusufgultekin.web.app/">MYG TECH</a> · <a href="https://github.com/nicewo">GitHub Profile</a></p>
</div>

---

# MyG Orkestra

**GPT ve Claude aynı masada: Windows için yerel yapay zekâ orkestratörü.**

MyG Orkestra, OpenAI GPT ve Anthropic Claude modellerini tek bir sohbette birlikte çalıştıran WPF masaüstü uygulamasıdır.
Modeller ister aboneliğin üzerinden (resmi `claude` ve `codex` CLI'leri), ister API anahtarıyla kullanılabilir.

## Özellikler

- **Üç sohbet modu**
  - **Tekli:** Mesaj seçili modele gider; sohbetin ortasında model değiştirilebilir, geçmiş korunur.
  - **Karşılaştır:** Aynı mesaj iki modele paralel gider, cevaplar yan yana gösterilir.
  - **Orkestra:** Önce seçili model yanıtlar, ardından diğeri onun cevabını görüp doğrular, ekler veya düzeltir.
- **`@` ile yönlendirme:** Mesaja `@claude`, `@gpt` veya `@ikisi` yazarak tek seferlik hedef seçilir.
- **İki bağlantı türü (model başına seçilir)**
  - **Abonelik (CLI):** Claude Code (`claude -p`) ve Codex CLI (`codex exec`) arka planda çalıştırılır; ek API ücreti çıkmaz.
    Sohbet için hafif çalışır: araç yok, MCP yok, proje ayarı/CLAUDE.md yüklenmez, oturum diske yazılmaz, kısa sistem talimatı.
  - **API:** Anahtarla, token başına ücretli. Microsoft.Extensions.AI `IChatClient` üzerinden resmi Anthropic ve OpenAI SDK'ları.
- **Ortak geçmiş:** Her model yalnızca kendi mesajlarını "assistant" olarak görür; diğer modelin cevapları etiketlenerek iletilir.
- **Akış (streaming) ve Durdur:** Cevaplar yazıldıkça görünür; Durdur, CLI süreç ağacını sonlandırır.
- **Maliyet ve token sayacı:** Her cevabın altında giriş/çıkış/önbellek token'ı, süre ve (Claude CLI için) API eşdeğeri maliyet; aylık özet.
- **Güvenli kayıt:** Sohbet geçmişi atomik yazılır; bozuk dosya silinmez, yedeklenir. API anahtarları Windows DPAPI ile şifreli saklanır.
- **PowerShell penceresi:** Manuel terminal; her komut onayla çalışır, modeller bilgisayarda işlem yapmaz. PowerShell 7 varsa o kullanılır.

## Ekran görüntüleri

Görüntüler uydurma demo veriyle üretilmiştir (`tools\screenshots.ps1`); gerçek sohbet, anahtar veya sağlayıcı isteği içermez.

![Orkestra modu](docs/screenshots/01-orkestra-modu.png)
![Karşılaştır modu](docs/screenshots/02-karsilastir-modu.png)
![Ayarlar](docs/screenshots/03-ayarlar.png)

## Kurulum

Gereksinimler: Windows 10/11, .NET 10 SDK, Visual Studio 2026 (.NET masaüstü iş yükü) isteğe bağlı.

Abonelikle kullanmak için CLI'leri kurup bir kez giriş yap (PowerShell):

```powershell
irm https://claude.ai/install.ps1 | iex
npm install -g @openai/codex
claude
codex login
```

`claude` ilk açılışta tarayıcıda abonelik girişini ister; giriş bitince `/exit` ile çık.
API ile kullanmak için anahtarı uygulamada **Ayarlar** penceresinden gir.

### Abonelik kullanımı hakkında

- `claude -p`, Anthropic'in resmi CLI'sinin belgelenmiş etkileşimsiz modudur; Orkestra programı değiştirmeden çalıştırır.
  Bu kullanım aboneliğin programatik kullanım hakkından düşer; claude.ai ve etkileşimli Claude Code limitlerini azaltmaz.
- Ortamda `ANTHROPIC_API_KEY` / `OPENAI_API_KEY` tanımlı olsa bile abonelik modunda CLI'ye aktarılmaz; yanlışlıkla API'den ücretlendirme olmaz.
- Sağlayıcıların abonelik koşulları değişebilir; güncel koşulları kendi hesabından kontrol et.

## Derleme, test, çalıştırma

```powershell
dotnet build .\MyG.Orkestra.slnx
dotnet test --project .\MyG.Orkestra.Tests
dotnet run --project .\MyG.Orkestra.App
```

## Mimari

```text
MyG.Orkestra/
├── MyG.Orkestra.Core/        Mesaj/oturum modeli, güvenli kayıt, geçmiş çevirici, @ ayrıştırıcı, tur planlayıcı, IOrkProvider
├── MyG.Orkestra.Providers/   Claude CLI, Codex CLI, API (IChatClient) sağlayıcıları, CLI çalıştırıcı, DPAPI ayarlar
├── MyG.Orkestra.App/         WPF arayüzü (modlar, akış, ayarlar, PowerShell penceresi)
├── MyG.Orkestra.Tests/       xUnit v3 testleri (sahte CLI ile uçtan uca dahil)
└── tools/Screenshots/        Demo veriyle ekran görüntüsü aracı (çözüme dahil değil)
```

Veriler: `%LOCALAPPDATA%\MyGTech\Orkestra\` altında `chats.json` (geçmiş), `settings.json` (ayarlar, anahtarlar şifreli),
`cli-calisma\` (CLI'lerin çalıştığı boş klasör).

## Yol haritası

- Görev modu: modellere sınırlı araç izni (çalışma klasörü, dosya okuma, onaylı PowerShell) ve işlem geçmişi/audit log
- Gemini sağlayıcısı
- Uzun sohbetlerde otomatik özetleme

## Güvenlik

- Modeller sohbet modunda bilgisayarda işlem yapamaz (Claude: `--tools ""`; Codex: salt okunur sandbox, boş klasör).
- PowerShell penceresinde komutları kullanıcı yazar; her komut ayrı onaylanır.
- API anahtarları kaynak koduna, GitHub'a veya ortam değişkenine yazılmaz.

## Lisans

MIT. Ayrıntılar için [LICENSE](LICENSE).

---

**MyGTech · MyG Orkestra**
