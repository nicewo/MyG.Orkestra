---
model: sonnet
max_turns: 40
---
# Arayüz: Gemini ayarları, kartı ve seçimi

Ön koşul: T93, T94. Dosyalar: `MyG.Orkestra.App/SettingsWindow.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `MessageBubble.cs`.

1. Ayarlar: GPT'den sonra "Gemini" bölümü. Yalnız etkin kutusu, API modeli, API anahtarı, anahtarı sil ve "Bağlantıyı test et" görünür; CLI satırları ve bağlantı türü seçimi görünmez. `ProviderSection` buna uygun parametre alır, kopyalanmaz. "CLI araçları"na Gemini satırı eklenmez.
   İpucu metni: "Anahtarını aistudio.google.com/apikey adresinden alırsın. Ücretsiz katman bazı modellerde var; Google ücretsiz katmandaki içeriği ürünlerini geliştirmek için kullanabilir, müşteri ve proje bilgisi gönderme. Google AI Pro/Ultra aboneliği burada kullanılamaz."
2. Sağ panel: Claude ve GPT kartlarıyla aynı biçimde Gemini kartı. Gemini kapalıyken kart gizlenir. Anahtar yoksa "API anahtarı yok" yazar; Kur/Giriş düğmesi çıkmaz.
3. "İLK KONUŞAN / MODEL" seçimine Gemini düğmesi; kapalıyken gizlenir. Kapalı modele ait eski oturum açılırsa program çökmez, açık olan ilk model seçilir.
4. Mesaj balonu: Gemini için temaya uyan ayrı, okunur bir mavi ton (`MessageBubble.cs` renk eşlemesi).
5. İki modele göre yazılmış metinler açık modellere göre kurulur: mod kartı, oturum alt başlığı ("Claude → GPT → Gemini"), Karşılaştır kartındaki "iki model / 2 katı" (açık model sayısı), "Açık bir yapay zekâ sağlayıcısı yok" mesajı, ay özeti (Gemini satırı yalnız açıksa veya o ay yanıtı varsa). Bu metinleri üreten mantık arayüzden ayrı, test edilebilir bir sınıfa alınır ve test edilir.
6. `BuildRequest` açık modelleri `participants` olarak verir.
7. Karşılaştır: üç yanıt yan yana sığmıyorsa (sütun 320 px'in altına düşerse) alt alta dizilir; pencere boyutu değişince de doğru kalır.
8. Klasör/internet izni açıkken, Gemini'nin bu izinleri kullanmadığı erişim kartında adıyla yazılır (mevcut `anyApi` satırı).

## Ortak kurallar
- Arayüz metinleri Türkçe, mevcut tema ve stil kaynakları kullanılır. Yeni NuGet paketi EKLENMEZ.
- `settings.json` ve `chats.json` geriye uyumlu kalır; yeni alanlar isteğe bağlıdır. Eski dosya açılınca davranış bugünkü gibi olur.
- Gemini kapalıyken (varsayılan) program iki modelle AYNEN bugünkü gibi çalışır. Mevcut testler, bu görevin bilerek değiştirdiği beklentiler dışında değiştirilmez.
- Google hesabı/aboneliğiyle giriş, Gemini CLI veya Antigravity CLI (`agy`) KULLANILMAZ: Google kişisel aboneliğin üçüncü taraf programda kullanılmasına izin vermiyor. Yalnız kullanıcının kendi API anahtarı.
- API anahtarı koda, teste, loga, hata metnine veya belgeye yazılmaz. Gerçek anahtarla denenmeyen şey "gerçek Gemini hesabıyla doğrulanmadı" diye raporlanır.
- Hiçbir şey uydurulmaz: emin olunmayan model adı veya API alanı eklenmez.

## Verify
`dotnet build MyG.Orkestra.slnx -v q -nologo` ve `dotnet test --solution MyG.Orkestra.slnx --no-build` (olmazsa `dotnet test --project MyG.Orkestra.Tests`)


## Result (2026-12-27 19:58, sonnet)
Local build: dotnet ok

STATUS: SUCCESS
Files changed: MyG.Orkestra.App/MainWindow.xaml, MyG.Orkestra.App/MainWindow.xaml.cs, MyG.Orkestra.App/MessageBubble.cs, MyG.Orkestra.App/SettingsWindow.cs, MyG.Orkestra.Core/UiTexts.cs (yeni), MyG.Orkestra.Tests/UiTextTests.cs (yeni)
Build/Test: `dotnet build MyG.Orkestra.slnx -v q -nologo --no-incremental`: 0 uyarı, 0 hata. `dotnet test --solution MyG.Orkestra.slnx --no-build`: 84 testin 79'u geçti, 5'i atlandı (sahte betik bash ile yazılmış), 0 hata.
Remaining:
- Arayüz çalıştırılıp gözle denetlenmedi: ayar bölümü, Gemini kartı, balon rengi ve dar pencerede alt alta dizilme.
- Gerçek Gemini hesabıyla doğrulanmadı.
- Başlıktaki "GPT + CLAUDE · TEK MASADA" yazısı görevde sayılmadığı için değiştirilmedi.
