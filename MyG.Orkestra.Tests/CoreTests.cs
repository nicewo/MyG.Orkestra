using MyG.Orkestra.Core;

namespace MyG.Orkestra.Tests;

public class HistoryBuilderTests
{
    private static OrkMessage U(string t) => new() { Author = ProviderIds.User, Text = t };
    private static OrkMessage C(string t) => new() { Author = ProviderIds.Claude, Text = t };
    private static OrkMessage G(string t) => new() { Author = ProviderIds.OpenAi, Text = t };

    [Fact]
    public void Diger_modelin_cevabi_kullanici_tarafina_etiketli_gider()
    {
        var log = new[] { U("Soru"), G("GPT cevabı") };
        var req = HistoryBuilder.BuildFor(ProviderIds.Claude, log, ChatMode.Orkestra);

        var only = Assert.Single(req.History);
        Assert.Equal(HistoryRole.User, only.Role);
        Assert.Contains("Soru", only.Text);
        Assert.Contains("[GPT yanıtı]\nGPT cevabı", only.Text);
    }

    [Fact]
    public void Kendi_cevabi_assistant_olarak_gider()
    {
        var log = new[] { U("S1"), C("C1"), G("G1"), U("S2") };
        var req = HistoryBuilder.BuildFor(ProviderIds.Claude, log, ChatMode.Orkestra);

        Assert.Equal([HistoryRole.User, HistoryRole.Assistant, HistoryRole.User], req.History.Select(h => h.Role));
        Assert.Equal("C1", req.History[1].Text);
        Assert.Contains("[GPT yanıtı]\nG1", req.History[2].Text);
        Assert.EndsWith("S2", req.History[2].Text);

        var forGpt = HistoryBuilder.BuildFor(ProviderIds.OpenAi, log, ChatMode.Orkestra);
        Assert.Equal([HistoryRole.User, HistoryRole.Assistant, HistoryRole.User], forGpt.History.Select(h => h.Role));
        Assert.Contains("[Claude yanıtı]\nC1", forGpt.History[0].Text);
        Assert.Equal("G1", forGpt.History[1].Text);
    }

    [Fact]
    public void Hatalar_gonderilmez_ve_kirpilan_gecmis_assistant_ile_baslamaz()
    {
        var log = new List<OrkMessage> { U("S1"), C("C1"), new() { Author = ProviderIds.System, Text = "hata", IsError = true }, U("S2") };
        var req = HistoryBuilder.BuildFor(ProviderIds.Claude, log, ChatMode.Tekli, maxMessages: 2);

        Assert.DoesNotContain(req.History, h => h.Text.Contains("hata"));
        Assert.Equal(HistoryRole.User, req.History[0].Role);
        Assert.Equal("S2", Assert.Single(req.History).Text);
    }

    [Fact]
    public void Transcript_tek_mesajda_duz_metindir()
    {
        var req = HistoryBuilder.BuildFor(ProviderIds.Claude, [U("Merhaba")], ChatMode.Tekli);
        Assert.Equal("Merhaba", req.ToTranscript(includeSystemPrompt: false));
        Assert.StartsWith("<talimat>", req.ToTranscript(includeSystemPrompt: true));
    }

    [Fact]
    public void Orkestra_talimati_yalnizca_orkestra_modunda()
    {
        Assert.Contains("Orkestra modu", HistoryBuilder.SystemPrompt(ProviderIds.Claude, ChatMode.Orkestra));
        Assert.DoesNotContain("Orkestra modu", HistoryBuilder.SystemPrompt(ProviderIds.Claude, ChatMode.Tekli));
    }

    [Fact]
    public void Iki_katilimcida_talimat_eskisi_gibi()
    {
        var prompt = HistoryBuilder.SystemPrompt(ProviderIds.Claude, ChatMode.Orkestra);

        Assert.Contains("Sohbette GPT modeli de bulunabilir; onun mesajları [GPT yanıtı] etiketiyle gelir.", prompt);
        Assert.Contains("Orkestra modu: Son mesaj GPT yanıtıysa onu değerlendir.", prompt);
        Assert.DoesNotContain("Gemini", prompt);
    }

    [Fact]
    public void Uc_katilimcida_talimat_diger_ikisini_sayar()
    {
        var req = HistoryBuilder.BuildFor(ProviderIds.Gemini, [U("Soru")], ChatMode.Orkestra, participants: ProviderIds.All);

        Assert.Contains("konuşan Gemini modelisin", req.SystemPrompt);
        Assert.Contains("Sohbette Claude ve GPT modelleri de bulunabilir", req.SystemPrompt);
        Assert.Contains("[Claude yanıtı] ve [GPT yanıtı]", req.SystemPrompt);
        Assert.Contains("TÜM yanıtları değerlendir", req.SystemPrompt);
    }

    [Fact]
    public void Tek_katilimcida_diger_modelden_soz_edilmez()
    {
        var prompt = HistoryBuilder.SystemPrompt(ProviderIds.Claude, ChatMode.Orkestra, participants: [ProviderIds.Claude]);

        Assert.DoesNotContain("GPT", prompt);
        Assert.DoesNotContain("Gemini", prompt);
        Assert.DoesNotContain("Orkestra modu", prompt);
    }

    [Fact]
    public void Gemini_mesaji_etiketli_gider()
    {
        var gemini = new OrkMessage { Author = ProviderIds.Gemini, Text = "Gm1" };
        Assert.True(gemini.IsAssistant);

        var req = HistoryBuilder.BuildFor(ProviderIds.Claude, [U("S1"), gemini], ChatMode.Orkestra, participants: ProviderIds.All);

        Assert.Contains("[Gemini yanıtı]\nGm1", Assert.Single(req.History).Text);
    }
}

public class MentionAndPlanTests
{
    private static readonly string[] Both = [ProviderIds.Claude, ProviderIds.OpenAi];

    [Theory]
    [InlineData("@claude bunu incele", new[] { "claude" }, "bunu incele")]
    [InlineData("@GPT ve @Claude ne dersiniz", new[] { "openai", "claude" }, "ve ne dersiniz")]
    [InlineData("@ikisi karşılaştırın", new[] { "claude", "openai" }, "karşılaştırın")]
    [InlineData("@gemini sen bak", new[] { "gemini" }, "sen bak")]
    [InlineData("@hepsi yanıtlayın", new[] { "claude", "openai", "gemini" }, "yanıtlayın")]
    [InlineData("mail@claude.com adresine yaz", new string[0], "mail@claude.com adresine yaz")]
    public void Etiketler_cozulur(string text, string[] targets, string clean)
    {
        var (t, c) = MentionParser.Parse(text);
        Assert.Equal(targets, t);
        Assert.Equal(clean, c);
    }

    [Fact]
    public void Tekli_sadece_secili_model()
    {
        var plan = TurnPlanner.Plan(ChatMode.Tekli, ProviderIds.OpenAi, [], Both);
        Assert.Equal([ProviderIds.OpenAi], plan.Order);
        Assert.False(plan.Parallel);
    }

    [Fact]
    public void Orkestra_once_secili_sonra_digeri_sirayla()
    {
        var plan = TurnPlanner.Plan(ChatMode.Orkestra, ProviderIds.OpenAi, [], Both);
        Assert.Equal([ProviderIds.OpenAi, ProviderIds.Claude], plan.Order);
        Assert.False(plan.Parallel);
    }

    [Fact]
    public void Karsilastir_paralel()
    {
        var plan = TurnPlanner.Plan(ChatMode.Karsilastir, ProviderIds.Claude, [], Both);
        Assert.Equal(2, plan.Order.Count);
        Assert.True(plan.Parallel);
    }

    [Fact]
    public void Etiket_modu_gecersiz_kilar_ve_kapali_saglayici_atlanir()
    {
        var plan = TurnPlanner.Plan(ChatMode.Karsilastir, ProviderIds.Claude, [ProviderIds.OpenAi], Both);
        Assert.Equal([ProviderIds.OpenAi], plan.Order);
        Assert.False(plan.Parallel);

        var onlyClaude = TurnPlanner.Plan(ChatMode.Orkestra, ProviderIds.OpenAi, [], [ProviderIds.Claude]);
        Assert.Equal([ProviderIds.Claude], onlyClaude.Order);
    }

    [Theory]
    [InlineData(ChatMode.Tekli, new[] { "openai" }, false)]
    [InlineData(ChatMode.Karsilastir, new[] { "openai", "claude", "gemini" }, true)]
    [InlineData(ChatMode.Orkestra, new[] { "openai", "claude", "gemini" }, false)]
    public void Uc_modelle_sira(ChatMode mode, string[] order, bool parallel)
    {
        var plan = TurnPlanner.Plan(mode, ProviderIds.OpenAi, [], ProviderIds.All);
        Assert.Equal(order, plan.Order);
        Assert.Equal(parallel, plan.Parallel);
    }

    [Fact]
    public void Gemini_kapaliyken_hepsi_iki_modele_gider()
    {
        var (mentions, _) = MentionParser.Parse("@hepsi bakın");
        var plan = TurnPlanner.Plan(ChatMode.Orkestra, ProviderIds.Claude, mentions, Both);
        Assert.Equal([ProviderIds.Claude, ProviderIds.OpenAi], plan.Order);
    }
}

public class ChatParticipantsTests : IDisposable
{
    private static readonly string[] Two = [ProviderIds.Claude, ProviderIds.OpenAi];
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ork-test-" + Guid.NewGuid().ToString("N"));

    public ChatParticipantsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Secim_yoksa_acik_modellerin_tumu()
    {
        Assert.Equal(ProviderIds.All, ChatParticipants.Effective(null, ProviderIds.All));
        Assert.Equal(Two, ChatParticipants.Effective(null, Two));
    }

    [Fact]
    public void Tek_modelli_secim_yalniz_onu_konusturur()
    {
        var plan = TurnPlanner.Plan(ChatMode.Karsilastir, ProviderIds.Claude, [], ProviderIds.All, [ProviderIds.Gemini]);
        Assert.Equal([ProviderIds.Gemini], plan.Order);
        Assert.False(plan.Parallel);
    }

    [Fact]
    public void Kapatilan_model_secimde_olsa_da_konusmaz()
    {
        string[] selected = [ProviderIds.Claude, ProviderIds.Gemini];
        Assert.Equal([ProviderIds.Claude], TurnPlanner.Plan(ChatMode.Orkestra, ProviderIds.Gemini, [], Two, selected).Order);
        // Seçilenlerin hiçbiri açık değilse açık olanlar konuşur.
        Assert.Equal(Two, ChatParticipants.Effective([ProviderIds.Gemini], Two));
    }

    [Fact]
    public void Etiket_secimden_once_gelir_ama_kapali_modeli_acmaz()
    {
        string[] selected = [ProviderIds.Claude];
        Assert.Equal([ProviderIds.Gemini],
            TurnPlanner.Plan(ChatMode.Orkestra, ProviderIds.Claude, [ProviderIds.Gemini], ProviderIds.All, selected).Order);
        Assert.Equal([ProviderIds.Claude],
            TurnPlanner.Plan(ChatMode.Orkestra, ProviderIds.Claude, [ProviderIds.Gemini], Two, selected).Order);
        Assert.Equal([ProviderIds.Claude, ProviderIds.Gemini],
            ChatParticipants.ForTurn(ChatMode.Orkestra, selected, ProviderIds.All, [ProviderIds.Gemini]));
    }

    [Fact]
    public void Ilk_konusan_cikarilirsa_kalan_ilk_model_baslar()
    {
        var plan = TurnPlanner.Plan(ChatMode.Orkestra, ProviderIds.Claude, [], ProviderIds.All, [ProviderIds.OpenAi, ProviderIds.Gemini]);
        Assert.Equal([ProviderIds.OpenAi, ProviderIds.Gemini], plan.Order);
    }

    [Fact]
    public void Tekli_modda_secim_uygulanmaz()
    {
        var plan = TurnPlanner.Plan(ChatMode.Tekli, ProviderIds.OpenAi, [], Two, [ProviderIds.Claude]);
        Assert.Equal([ProviderIds.OpenAi], plan.Order);
    }

    [Fact]
    public void Son_model_cikarilamaz_ve_tumu_secilince_null_olur()
    {
        var one = ChatParticipants.Toggle(null, Two, ProviderIds.OpenAi, include: false);
        Assert.Equal([ProviderIds.Claude], one);
        Assert.Same(one, ChatParticipants.Toggle(one, Two, ProviderIds.Claude, include: false));
        Assert.Null(ChatParticipants.Toggle(one, Two, ProviderIds.OpenAi, include: true));
    }

    [Fact]
    public void Secim_kaydedilip_acilir_ve_eski_sohbet_null_kalir()
    {
        var store = new SessionStore(Path.Combine(_dir, "chats.json"));
        store.Save([new OrkSession { Participants = [ProviderIds.Gemini] }, new OrkSession()]);

        var (sessions, warning) = store.Load();

        Assert.Null(warning);
        Assert.Equal([ProviderIds.Gemini], sessions[0].Participants);
        Assert.Null(sessions[1].Participants);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(store.FilePath), "\"Participants\""));
    }

    [Fact]
    public void Secimle_tek_kalan_modelin_mod_metni_ayarlari_suclamaz()
    {
        var text = UiTexts.Mode(ChatMode.Orkestra, ProviderIds.Claude, [ProviderIds.Claude], narrowed: true);
        Assert.Contains("KATILANLAR", text.Detail);
    }
}

public class SessionStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ork-test-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "chats.json");

    public SessionStoreTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Eski_bicim_tasinir()
    {
        File.WriteAllText(FilePath, """
            [{"Title":"Eski","Messages":[
              {"Sender":"SEN","Text":"Merhaba","IsUser":true},
              {"Sender":"JARVIS","Text":"Selam","IsUser":false},
              {"Sender":"ORKESTRA","Text":"Nasılsın","IsUser":false}]}]
            """);
        var (sessions, warning) = new SessionStore(FilePath).Load();

        Assert.Null(warning);
        var msgs = Assert.Single(sessions).Messages;
        Assert.Equal([ProviderIds.User, ProviderIds.OpenAi, ProviderIds.OpenAi], msgs.Select(m => m.Author));
        Assert.All(msgs, m => Assert.Null(m.LegacySender));
    }

    [Fact]
    public void Bozuk_dosya_uzerine_yazilmaz_yedeklenir()
    {
        File.WriteAllText(FilePath, "{ bozuk json");
        var store = new SessionStore(FilePath);
        var (sessions, warning) = store.Load();

        Assert.Empty(sessions);
        Assert.NotNull(warning);
        var backup = Assert.Single(Directory.GetFiles(_dir, "chats.corrupt-*.json"));
        Assert.Equal("{ bozuk json", File.ReadAllText(backup));

        store.Save([new OrkSession { Title = "Yeni" }]);
        Assert.Equal("{ bozuk json", File.ReadAllText(backup));
    }

    [Fact]
    public void Kaydet_ve_yukle_gidis_donus()
    {
        var store = new SessionStore(FilePath);
        var session = new OrkSession { Title = "T", Mode = ChatMode.Karsilastir, Primary = ProviderIds.OpenAi };
        session.Messages.Add(new OrkMessage { Author = ProviderIds.Claude, Text = "ç ğ ı ö ş ü", CostUsd = 0.0123, TurnId = "t1", Parallel = true });
        store.Save([session]);

        var loaded = Assert.Single(store.Load().Sessions);
        Assert.Equal(ChatMode.Karsilastir, loaded.Mode);
        var m = Assert.Single(loaded.Messages);
        Assert.Equal("ç ğ ı ö ş ü", m.Text);
        Assert.Equal(0.0123, m.CostUsd);
        Assert.True(m.Parallel);
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp", SearchOption.AllDirectories));
    }
}
