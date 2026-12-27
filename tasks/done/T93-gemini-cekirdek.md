---
model: sonnet
max_turns: 30
---
# Çekirdek: ikiden fazla modele hazırlık

Amaç: `MyG.Orkestra.Core` "Claude ve diğeri GPT" varsayımından kurtulsun, üçüncü model olarak Gemini tanınsın. Bu görevde arayüz değişmez.

Dosyalar: `MyG.Orkestra.Core/Models.cs`, `MyG.Orkestra.Core/Conversation.cs`, `MyG.Orkestra.Tests/CoreTests.cs`.

1. `ProviderIds`: `Gemini = "gemini"`, görünen ad "Gemini". `All` sırası: Claude, OpenAi, Gemini. `OrkMessage.IsAssistant` üç modeli de tanır.
2. `HistoryBuilder.BuildFor` ve `SystemPrompt`: isteğe bağlı `IReadOnlyList<string>? participants` parametresi eklenir (sohbette açık olan modeller). Verilmezse Claude + GPT sayılır.
   - "diğer model" cümleleri, hedefin kendisi dışındaki katılımcı adlarıyla kurulur: tek model varsa bugünkü cümle AYNEN kalır; iki model varsa ikisi de sayılır ve etiket biçimi `[<ad> yanıtı]` anlatılır.
   - Orkestra talimatı: üçüncü konuşan kendinden önceki TÜM yanıtları değerlendirir. Doğru ve yeterliyse tek cümle söyler, yalnız eksiği ekler, hatayı düzeltir, içeriği tekrar yazmaz.
   - Başka katılımcı yoksa diğer modelden söz edilmez.
3. `MentionParser`: `@gemini` eklenir. `@hepsi` = `ProviderIds.All`. `@ikisi` = Claude + GPT (anlamı değişmez).
4. `TurnPlanner`: mantık zaten `available` ile çalışıyor; üç modelde sıra ilk konuşan + kalanlar `All` sırasında olmalı. Yorumlardaki "iki model" ifadeleri düzeltilir.
5. Testler: üç modelle sıra (Tekli/Karşılaştır/Orkestra), `@gemini`, `@hepsi`, `@ikisi`, Gemini kapalıyken iki modelli eski sonuç, üç katılımcılı sistem talimatı, başka modelin mesajının `[Gemini yanıtı]` diye etiketlenmesi.

## Ortak kurallar
- Arayüz metinleri Türkçe, mevcut tema ve stil kaynakları kullanılır. Yeni NuGet paketi EKLENMEZ.
- `settings.json` ve `chats.json` geriye uyumlu kalır; yeni alanlar isteğe bağlıdır. Eski dosya açılınca davranış bugünkü gibi olur.
- Gemini kapalıyken (varsayılan) program iki modelle AYNEN bugünkü gibi çalışır. Mevcut testler, bu görevin bilerek değiştirdiği beklentiler dışında değiştirilmez.
- Google hesabı/aboneliğiyle giriş, Gemini CLI veya Antigravity CLI (`agy`) KULLANILMAZ: Google kişisel aboneliğin üçüncü taraf programda kullanılmasına izin vermiyor. Yalnız kullanıcının kendi API anahtarı.
- API anahtarı koda, teste, loga, hata metnine veya belgeye yazılmaz. Gerçek anahtarla denenmeyen şey "gerçek Gemini hesabıyla doğrulanmadı" diye raporlanır.
- Hiçbir şey uydurulmaz: emin olunmayan model adı veya API alanı eklenmez.

## Verify
`dotnet build MyG.Orkestra.slnx -v q -nologo` ve `dotnet test --solution MyG.Orkestra.slnx --no-build` (olmazsa `dotnet test --project MyG.Orkestra.Tests`)


## Result (2026-12-27 19:53, sonnet)
Local build: dotnet ok

STATUS: SUCCESS
Files changed: `MyG.Orkestra.Core/Models.cs`, `MyG.Orkestra.Core/Conversation.cs`, `MyG.Orkestra.Tests/CoreTests.cs`, `MyG.Orkestra.Providers/ProviderFactory.cs`, `MyG.Orkestra.App/SettingsWindow.cs`
Build/Test: `dotnet build MyG.Orkestra.slnx -v q -nologo` başarılı (0 uyarı, 0 hata); `dotnet test --solution MyG.Orkestra.slnx --no-build` 65 testten 60 başarılı, 0 hata, 5 atlandı (sahte betik bash ile yazılmış). Gerçek Gemini hesabıyla doğrulanmadı.
Remaining:
- Görev dosyası listesi dışında iki geçici satır ekledim. `All` listesine Gemini girince, Gemini GPT ayarlarıyla sağlayıcı olarak açılıyor ve Ayarlar'daki "ilk konuşan" listesinde görünüyordu.
- `ProviderFactory.CreateAll` içindeki Gemini filtresi T94'te kaldırılmalı.
- `SettingsWindow` açılır listesindeki filtre T95'te kaldırılmalı; T95 metni bunu ayrıca söylemiyor.
