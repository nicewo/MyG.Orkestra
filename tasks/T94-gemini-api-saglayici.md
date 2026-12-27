---
model: sonnet
max_turns: 35
---
# Gemini API sağlayıcısı ve ayarları

Ön koşul: T93. Dosyalar: `MyG.Orkestra.Providers/OrkSettings.cs`, `ProviderFactory.cs`, `Api/ChatClientProvider.cs`, `MyG.Orkestra.Tests/ProviderTests.cs`.

1. `OrkSettings.Gemini`: `Enabled = false`, `Backend = Api`, `ApiModel = "gemini-4-hydrogen"`. Eski ayar dosyasında alan yoksa bu değerler gelir. `For(id)` açık `switch` olur; bilinmeyen kimlik sessizce GPT'ye düşmez, hata verir.
2. Gemini yalnız API ile çalışır: dosyada `Cli` yazsa bile API kabul edilir. `SetupFor` Gemini için çağrılmaz; çağıran yerler (`MainWindow.xaml.cs`, `SettingsWindow.cs`) kontrol edilir, Gemini için otomatik kurulum/giriş başlamaz.
3. `GetApiKey`: kayıtlı anahtar, yoksa `GEMINI_API_KEY` ortam değişkeni. Saklama aynı DPAPI yoluyla.
4. İstemci: mevcut OpenAI SDK, Google'ın OpenAI uyumlu adresiyle: `new OpenAIClient(new ApiKeyCredential(key), new OpenAIClientOptions { Endpoint = new Uri("https://generativelanguage.googleapis.com/v1beta/openai/") })`. Kaynak: https://ai.google.dev/gemini-api/docs/openai (Google bu uyumluluğu beta sayıyor).
   - Gemini isteğinde `MaxOutputTokens` GÖNDERİLMEZ: belgede bu alan geçmiyor ve düşünme token'ları sınırı yiyip cevabı boş bırakabilir. Claude ve GPT için 8192 aynen kalır.
   - Akış ve token sayacı mevcut kod yolundan gelir. Kullanım bilgisi gelmezse sayaç boş kalır, hata olmaz.
   - Cevap metni tamamen boş biterse anlaşılır hata olayı verilir ("Gemini boş yanıt döndürdü").
5. `FriendlyError` (Gemini): 400/401/403 anahtar hatası -> anahtarı Ayarlar'dan kontrol et; 404 -> model adı bulunamadı, Ayarlar'daki API modelini değiştir; 429 -> kota doldu, biraz bekle veya faturalı anahtar kullan. Hata metninde anahtar görünmez.
6. Testler gerçek ağa çıkmaz: istemciye test için `HttpMessageHandler`/`HttpClient` verilebilsin (`HttpClientPipelineTransport`). Doğrulanacaklar: istek adresi, `Authorization: Bearer`, model adı, `max_tokens`/`max_completion_tokens` alanının OLMAMASI, sahte SSE akışından metin ve token okunması, 401/404/429 mesajları, eski `settings.json` ile Gemini'nin kapalı gelmesi, anahtarın dosyada düz metin olmaması.

## Ortak kurallar
- Arayüz metinleri Türkçe, mevcut tema ve stil kaynakları kullanılır. Yeni NuGet paketi EKLENMEZ.
- `settings.json` ve `chats.json` geriye uyumlu kalır; yeni alanlar isteğe bağlıdır. Eski dosya açılınca davranış bugünkü gibi olur.
- Gemini kapalıyken (varsayılan) program iki modelle AYNEN bugünkü gibi çalışır. Mevcut testler, bu görevin bilerek değiştirdiği beklentiler dışında değiştirilmez.
- Google hesabı/aboneliğiyle giriş, Gemini CLI veya Antigravity CLI (`agy`) KULLANILMAZ: Google kişisel aboneliğin üçüncü taraf programda kullanılmasına izin vermiyor. Yalnız kullanıcının kendi API anahtarı.
- API anahtarı koda, teste, loga, hata metnine veya belgeye yazılmaz. Gerçek anahtarla denenmeyen şey "gerçek Gemini hesabıyla doğrulanmadı" diye raporlanır.
- Hiçbir şey uydurulmaz: emin olunmayan model adı veya API alanı eklenmez.

## Verify
`dotnet build MyG.Orkestra.slnx -v q -nologo` ve `dotnet test --solution MyG.Orkestra.slnx --no-build` (olmazsa `dotnet test --project MyG.Orkestra.Tests`)
