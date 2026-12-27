---
model: sonnet
max_turns: 35
---
# Sohbet başına katılımcı seçimi

Ön koşul: T93-T95. Üç model her mesajda konuşursa süre ve token artar. Kullanıcı her sohbette kimlerin konuşacağını seçebilsin.

1. `OrkSession.Participants` (`List<string>?`, isteğe bağlı). `null` = Ayarlar'da açık olan tüm modeller; eski sohbetler böyle açılır.
2. Araç çubuğunda, Karşılaştır ve Orkestra modunda görünen "KATILANLAR" düğmeleri (Claude / GPT / Gemini; yalnız açık modeller). En az bir model seçili kalır. İkiden az açık model varsa gösterilmez. Yanıt üretilirken kilitlenir.
3. `TurnPlanner` seçili ve açık modellerle çalışır. `@gemini` gibi açık etiket, o mesaj için katılımcı seçiminden önce gelir (model Ayarlar'da açıksa).
4. İlk konuşan katılımcılardan çıkarılırsa ilk konuşan kalan ilk modele geçer.
5. `participants` olarak sistem talimatına ve mod metinlerine o sohbetin gerçek katılımcıları gider.
6. Seçim sohbetle birlikte kaydedilir. Seçim mantığı arayüzden ayrı ve testlidir: null, tek model, kapatılmış model, etiket önceliği, ilk konuşanın düşmesi, kaydet/aç.

## Ortak kurallar
- Arayüz metinleri Türkçe, mevcut tema ve stil kaynakları kullanılır. Yeni NuGet paketi EKLENMEZ.
- `settings.json` ve `chats.json` geriye uyumlu kalır; yeni alanlar isteğe bağlıdır. Eski dosya açılınca davranış bugünkü gibi olur.
- Gemini kapalıyken (varsayılan) program iki modelle AYNEN bugünkü gibi çalışır. Mevcut testler, bu görevin bilerek değiştirdiği beklentiler dışında değiştirilmez.
- Google hesabı/aboneliğiyle giriş, Gemini CLI veya Antigravity CLI (`agy`) KULLANILMAZ: Google kişisel aboneliğin üçüncü taraf programda kullanılmasına izin vermiyor. Yalnız kullanıcının kendi API anahtarı.
- API anahtarı koda, teste, loga, hata metnine veya belgeye yazılmaz. Gerçek anahtarla denenmeyen şey "gerçek Gemini hesabıyla doğrulanmadı" diye raporlanır.
- Hiçbir şey uydurulmaz: emin olunmayan model adı veya API alanı eklenmez.

## Verify
`dotnet build MyG.Orkestra.slnx -v q -nologo` ve `dotnet test --solution MyG.Orkestra.slnx --no-build` (olmazsa `dotnet test --project MyG.Orkestra.Tests`)


## Result (2026-12-27 20:00, sonnet)
Local build: dotnet ok

KATILANLAR seçimi eklendi. Build ve testler geçti; arayüz ekranda açılıp gözle denenmedi.
STATUS: SUCCESS
Files changed: MyG.Orkestra.App/MainWindow.xaml, MyG.Orkestra.App/MainWindow.xaml.cs, MyG.Orkestra.Core/Conversation.cs, MyG.Orkestra.Core/Models.cs, MyG.Orkestra.Core/UiTexts.cs, MyG.Orkestra.Tests/CoreTests.cs
Build/Test: `dotnet build MyG.Orkestra.slnx -v q -nologo` 0 uyarı, 0 hata; `dotnet test --solution MyG.Orkestra.slnx --no-build` 93 testten 88 başarılı, 0 başarısız, 5 atlandı (bash ile yazılmış sahte betik testleri)
Remaining: Arayüz görsel olarak denenmedi (KATILANLAR ayrı bir satırda); gerçek Gemini hesabıyla doğrulanmadı
