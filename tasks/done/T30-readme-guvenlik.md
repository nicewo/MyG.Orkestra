# README güvenlik bilgisi gerçeği anlatsın
model: haiku
max_turns: 12

README "modeller bilgisayarda işlem yapamaz" diyor, ama program kullanıcı seçerse modele klasör okuma/yazma ve internet erişimi verebiliyor (`MyG.Orkestra.Providers/Cli/ClaudeCliProvider.cs`, `CodexCliProvider.cs`, `MyG.Orkestra.App/MainWindow.xaml` klasör düğmesi). Bu dosyaları okuyup README'de şunları düzelt:
- "Neler yapar" ve "Güvenlik" bölümleri: varsayılan olarak erişim yok; kullanıcı klasör seçip "okuma" ya da "yazma" açarsa o klasörde çalışır; yazmada dosyalar onay sorulmadan değişir; Claude'a kabuk komutu verilmez; GPT (Codex) için geçerli sınırı koddan doğrulayıp yaz.
- "Yol haritası": yapılmış maddeleri çıkar.
Yalnız README.md değişir.

## Ortak kurallar
- Arayüz metinleri Türkçe, mevcut tema ve stil kaynakları kullanılır. Yeni NuGet paketi yalnız görev açıkça isterse.
- Kayıtlı ayar ve dosya biçimleri geriye uyumlu kalır (yeni alanlar isteğe bağlı).
- Yeni mantık arayüzden ayrı bir sınıfta olur ve test edilir.
- Kullanıcıya görünen yeni özellik README'ye 1-2 satırla eklenir. Uydurma teknik veri (register, sipariş no, arıza kodu) yazılmaz.

## Verify
README metnini kodla karşılaştır.


## Result (2026-12-24 21:17, haiku)
Local build: dotnet ok

- **Güvenlik:** Yeniden yazıldı. Kapsam:
  - varsayılan olarak klasör yok, internet açık;
  - okuma ve yazma kapsamı;
  - yazmada dosyaların onaysız değiştiği ve geri alma olmadığı;
  - Claude'da kabuk komutu olmadığı ve kullanılabilir araç listesi;
  - GPT (Codex) için: onaysız komut çalıştırma, `read-only` / `workspace-write` sandbox sınırı;
  - API modunda klasör ve internet izni olmadığı.
**Doğrulama**
- README metni, `ClaudeCliProvider.cs`, `CodexCliProvider.cs`, `Models.cs`, `Conversation.cs`, `OrkSettings.cs`, `MainWindow.xaml(.cs)` ve `PowerShellTerminalWindow.cs` ile tek tek karşılaştırıldı.
- Codex'in Windows'ta okuma kapsamı koddan belirlenemedi. README bunu "donanımda doğrulanmadı" olarak işaretliyor.
- Yalnız README değiştiği için build ve test çalıştırılmadı. Git'te yalnız `README.md` modifiye görünüyor. Yazma/ internet kurallarının çalışma zamanında doğrulanması donanım gerektiriyor.
STATUS: SUCCESS
Files changed: README.md
Build/Test: Kod–README karşılaştırması (manuel, grep ile doğrulandı); dotnet build/test çalıştırılmadı (yalnız .md değişti). `git status`: yalnız README.md modifiye.
Remaining: (1) Yeni oturumlarda internet varsayılanının açık olması, görevin "varsayılan erişim yok" ifadesiyle çelişiyor; README gerçeği yazdı, kodu değiştirmedim — karar sizde. (2) Codex sandbox'ının okuma kapsamı ve Claude'un klasör dışı izin reddi donanımda doğrulanmadı.
