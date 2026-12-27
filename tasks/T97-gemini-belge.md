---
model: haiku
max_turns: 15
---
# README ve son kontrol

Ön koşul: T93-T96. Dosyalar: `README.md`, gerekirse `tools/Screenshots/Program.cs` (yalnız derlenmesi için).

1. README'yi koda göre güncelle: üçüncü model olarak Gemini (varsayılan kapalı, yalnız API anahtarı), `@gemini` ve `@hepsi`, üç modlu çalışma, sohbet başına katılımcı seçimi.
2. "Gemini'yi açma" bölümü, 3 adım: https://aistudio.google.com/apikey adresinden anahtar al; Ayarlar > Gemini'ye yapıştır ve etkinleştir; "Bağlantıyı test et".
3. Sınırlar açıkça yazılır: Google AI Pro/Ultra aboneliği kullanılamaz; dosya ve internet erişimi yok; ücretsiz katmanda Google içeriği ürün geliştirmede kullanabilir; bağlantı Google'ın beta saydığı OpenAI uyumlu adresle kurulur; model adı Ayarlar'dan değiştirilebilir. Fiyat veya kota sayısı yazma, çünkü değişiyor.
4. Ekran görüntüsü ÇEKME. `tools/Screenshots` derleniyorsa dokunma.
5. Kodda kalmış "iki model", "diğer model" gibi üç modele uymayan kullanıcı metni var mı `grep` ile bak; varsa düzelt.

## Ortak kurallar
- Arayüz metinleri Türkçe, mevcut tema ve stil kaynakları kullanılır. Yeni NuGet paketi EKLENMEZ.
- `settings.json` ve `chats.json` geriye uyumlu kalır; yeni alanlar isteğe bağlıdır. Eski dosya açılınca davranış bugünkü gibi olur.
- Gemini kapalıyken (varsayılan) program iki modelle AYNEN bugünkü gibi çalışır. Mevcut testler, bu görevin bilerek değiştirdiği beklentiler dışında değiştirilmez.
- Google hesabı/aboneliğiyle giriş, Gemini CLI veya Antigravity CLI (`agy`) KULLANILMAZ: Google kişisel aboneliğin üçüncü taraf programda kullanılmasına izin vermiyor. Yalnız kullanıcının kendi API anahtarı.
- API anahtarı koda, teste, loga, hata metnine veya belgeye yazılmaz. Gerçek anahtarla denenmeyen şey "gerçek Gemini hesabıyla doğrulanmadı" diye raporlanır.
- Hiçbir şey uydurulmaz: emin olunmayan model adı veya API alanı eklenmez.

## Verify
`dotnet build MyG.Orkestra.slnx -v q -nologo` ve `dotnet test --solution MyG.Orkestra.slnx --no-build` (olmazsa `dotnet test --project MyG.Orkestra.Tests`)
