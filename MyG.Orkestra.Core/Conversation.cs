using System.Text;
using System.Text.RegularExpressions;

namespace MyG.Orkestra.Core;

public enum HistoryRole { User, Assistant }

public sealed record HistoryItem(HistoryRole Role, string Text);

/// <summary>Bir sağlayıcıya gönderilecek hazır istek.</summary>
public sealed record ProviderRequest(string SystemPrompt, IReadOnlyList<HistoryItem> History)
{
    /// <summary>Klasör / internet yetkileri. Yalnızca CLI sağlayıcıları uygular; API sağlayıcıları yok sayar.</summary>
    public Workspace Workspace { get; init; } = Workspace.None;

    /// <summary>
    /// Tek parça metin isteyen CLI'ler için sohbeti düz metne çevirir. Geçmiş sadece sona eklenerek
    /// büyüdüğü için önek değişmez; sağlayıcının prompt önbelleği çalışmaya devam eder.
    /// </summary>
    public string ToTranscript(bool includeSystemPrompt)
    {
        var sb = new StringBuilder();
        if (includeSystemPrompt)
        {
            sb.AppendLine("<talimat>");
            sb.AppendLine(SystemPrompt);
            sb.AppendLine("</talimat>");
            sb.AppendLine();
        }

        if (History.Count == 1 && History[0].Role == HistoryRole.User)
        {
            sb.Append(History[0].Text);
            return sb.ToString();
        }

        sb.AppendLine("<sohbet>");
        foreach (var item in History)
        {
            sb.AppendLine(item.Role == HistoryRole.User ? "[Kullanıcı tarafı]" : "[Sen]");
            sb.AppendLine(item.Text);
            sb.AppendLine();
        }
        sb.AppendLine("</sohbet>");
        sb.Append("Yukarıdaki sohbetin devamı olarak son mesaja yanıt ver. Yalnızca yanıt metnini yaz.");
        return sb.ToString();
    }
}

/// <summary>
/// Ortak sohbet geçmişini hedef modele göre çevirir. Her model yalnızca kendi mesajlarını
/// "assistant" olarak görür; diğer modellerin mesajları etiketlenip kullanıcı tarafına konur.
/// Böylece Claude, GPT'nin cevabını kendisi yazmış sanmaz (ve tersi).
/// </summary>
public static class HistoryBuilder
{
    public const int DefaultMaxMessages = 40;

    /// <summary>Katılımcı listesi verilmezse sohbette açık sayılan modeller.</summary>
    private static readonly IReadOnlyList<string> DefaultParticipants = [ProviderIds.Claude, ProviderIds.OpenAi];

    public static ProviderRequest BuildFor(string targetId, IEnumerable<OrkMessage> log, ChatMode mode,
        int maxMessages = DefaultMaxMessages, Workspace? workspace = null, bool toolsSupported = true,
        IReadOnlyList<string>? participants = null)
    {
        var ws = toolsSupported ? workspace ?? Workspace.None : Workspace.None;
        var items = new List<HistoryItem>();
        foreach (var m in log.Where(m => !m.IsError && m.Author != ProviderIds.System).TakeLast(maxMessages))
        {
            HistoryItem item = m.IsUser
                ? new(HistoryRole.User, m.Text)
                : m.Author == targetId
                    ? new(HistoryRole.Assistant, m.Text)
                    : new(HistoryRole.User, $"[{ProviderIds.DisplayName(m.Author)} yanıtı]\n{m.Text}");

            if (items.Count > 0 && items[^1].Role == item.Role)
                items[^1] = items[^1] with { Text = items[^1].Text + "\n\n" + item.Text };
            else
                items.Add(item);
        }

        // Kesilmiş geçmiş "assistant" ile başlamasın (API'ler ilk mesajın kullanıcıdan gelmesini bekler).
        while (items.Count > 0 && items[0].Role == HistoryRole.Assistant)
            items.RemoveAt(0);

        return new ProviderRequest(SystemPrompt(targetId, mode, ws, participants), items) { Workspace = ws };
    }

    public static string SystemPrompt(string targetId, ChatMode mode, Workspace? workspace = null,
        IReadOnlyList<string>? participants = null)
    {
        var ws = workspace ?? Workspace.None;
        var me = ProviderIds.DisplayName(targetId);
        var others = (participants ?? DefaultParticipants)
            .Where(id => id != targetId)
            .Distinct()
            .Select(ProviderIds.DisplayName)
            .ToList();
        var sb = new StringBuilder();
        sb.AppendLine($"Sen MyG Orkestra adlı masaüstü uygulamasında konuşan {me} modelisin.");
        sb.AppendLine("Kullanıcı Türkçe konuşan bir elektronik/otomasyon mühendisi (PLC, gömülü sistemler, C#, makine elektriği).");
        sb.AppendLine("Türkçe, pratik ve saha koşullarını gözeten yanıt ver; gerçek bağlantı, parametre ve protokol detaylarını teoriden önde tut.");
        sb.AppendLine("Bilmediğin şeyi uydurma; emin olmadığın yeri belirt.");
        if (!ws.HasAnyTool)
        {
            sb.AppendLine("Bu sohbette bilgisayarda işlem yapma ve internete erişme yetkin yok; yalnızca yanıt yaz.");
        }
        else
        {
            if (ws.HasFolder)
                sb.AppendLine(ws.Access == FolderAccess.Yazma
                    ? $"Çalışma klasörün: {ws.Folder}. Bu klasördeki dosyaları okuyabilir, arayabilir ve yalnızca bu klasörün içinde dosya oluşturup değiştirebilirsin. Klasör dışına yazma. Değiştirdiğin her dosyayı yanıtında listele; büyük veya geri alınması zor değişikliklerden önce ne yapacağını açıkla."
                    : $"Çalışma klasörün: {ws.Folder}. Bu klasördeki dosyaları okuyabilir ve arayabilirsin; dosya değiştirme yetkin yok.");
            else
                sb.AppendLine("Bilgisayardaki dosyalara erişimin yok.");
            sb.AppendLine(ws.Internet
                ? "İnternette arama yapabilir ve sayfa okuyabilirsin; güncel bilgi gerektiğinde kullan ve kaynağını belirt."
                : "İnternet erişimin yok.");
        }
        if (others.Count == 1)
        {
            var other = others[0];
            sb.AppendLine($"Sohbette {other} modeli de bulunabilir; onun mesajları [{other} yanıtı] etiketiyle gelir.");
            if (mode == ChatMode.Orkestra)
            {
                sb.AppendLine($"Orkestra modu: Son mesaj {other} yanıtıysa onu değerlendir. Doğru ve yeterliyse bunu tek cümleyle söyle ve");
                sb.AppendLine("yalnızca eksik kalanı ekle; hatalıysa nedenini açıklayıp düzelt. Aynı içeriği tekrar yazma.");
            }
        }
        else if (others.Count > 1)
        {
            var names = string.Join(" ve ", others);
            var labels = string.Join(" ve ", others.Select(o => $"[{o} yanıtı]"));
            sb.AppendLine($"Sohbette {names} modelleri de bulunabilir; onların mesajları {labels} etiketiyle gelir.");
            if (mode == ChatMode.Orkestra)
            {
                sb.AppendLine("Orkestra modu: Son mesajda başka modellerin yanıtları varsa, senden önceki TÜM yanıtları değerlendir. Doğru ve yeterliyse");
                sb.AppendLine("bunu tek cümleyle söyle ve yalnızca eksik kalanı ekle; hatalıysa nedenini açıklayıp düzelt. İçeriği tekrar yazma.");
            }
        }
        return sb.ToString().TrimEnd();
    }
}

/// <summary>Mesajdaki @claude, @gpt, @gemini, @ikisi, @hepsi gibi etiketleri çözer.</summary>
public static partial class MentionParser
{
    [GeneratedRegex(@"(?<![\w@])@(claude|gpt|openai|codex|chatgpt|gemini|ikisi|hepsi)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MentionRegex();

    public static (IReadOnlyList<string> Targets, string CleanText) Parse(string text)
    {
        var targets = new List<string>();
        foreach (Match match in MentionRegex().Matches(text))
        {
            var ids = match.Groups[1].Value.ToLowerInvariant() switch
            {
                "claude" => [ProviderIds.Claude],
                "gemini" => [ProviderIds.Gemini],
                "ikisi" => [ProviderIds.Claude, ProviderIds.OpenAi],
                "hepsi" => ProviderIds.All,
                _ => (IReadOnlyList<string>)[ProviderIds.OpenAi]
            };
            foreach (var id in ids)
                if (!targets.Contains(id)) targets.Add(id);
        }

        var clean = MentionRegex().Replace(text, "").Trim();
        clean = Regex.Replace(clean, @"[ \t]{2,}", " ");
        return (targets, string.IsNullOrWhiteSpace(clean) ? text.Trim() : clean);
    }
}

/// <summary>
/// Sohbet başına katılımcı seçimi. "selected" sohbette saklanan seçimdir (null = açık olan tüm modeller),
/// "enabled" Ayarlar'da açık olan modellerdir. Arayüzden ayrıdır, test edilebilir.
/// </summary>
public static class ChatParticipants
{
    /// <summary>Seçili ve açık modeller. Seçilenlerin hiçbiri açık değilse açık olanların tümü.</summary>
    public static IReadOnlyList<string> Effective(IReadOnlyCollection<string>? selected, IReadOnlyCollection<string> enabled)
    {
        var all = ProviderIds.All.Where(enabled.Contains).ToList();
        if (selected is null) return all;
        var chosen = all.Where(selected.Contains).ToList();
        return chosen.Count > 0 ? chosen : all;
    }

    /// <summary>Moda göre geçerli katılımcılar; Tekli modda seçim uygulanmaz.</summary>
    public static IReadOnlyList<string> Active(ChatMode mode, IReadOnlyCollection<string>? selected, IReadOnlyCollection<string> enabled) =>
        Effective(mode == ChatMode.Tekli ? null : selected, enabled);

    /// <summary>Sistem talimatına giden liste: sohbetin katılımcıları ve bu mesajda etiketle çağrılanlar.</summary>
    public static IReadOnlyList<string> ForTurn(ChatMode mode, IReadOnlyCollection<string>? selected,
        IReadOnlyCollection<string> enabled, IReadOnlyCollection<string> order)
    {
        var active = Active(mode, selected, enabled);
        return ProviderIds.All.Where(id => active.Contains(id) || order.Contains(id)).ToList();
    }

    /// <summary>
    /// Bir modeli ekler veya çıkarır ve saklanacak yeni seçimi döner. Son model çıkarılamaz (seçim değişmez);
    /// açık modellerin tümü seçiliyse null döner.
    /// </summary>
    public static List<string>? Toggle(List<string>? selected, IReadOnlyCollection<string> enabled, string id, bool include)
    {
        if (!enabled.Contains(id)) return selected;
        var current = Effective(selected, enabled);
        var next = ProviderIds.All.Where(x => x == id ? include : current.Contains(x)).ToList();
        if (next.Count == 0) return selected;
        return enabled.All(next.Contains) ? null : next;
    }
}

/// <summary>Bir kullanıcı mesajı için hangi modellerin, hangi sırayla, paralel mi cevap vereceğini belirler.</summary>
public sealed record TurnPlan(IReadOnlyList<string> Order, bool Parallel);

public static class TurnPlanner
{
    /// <param name="available">Ayarlar'da açık modeller. Açık etiketler bunlara göre süzülür.</param>
    /// <param name="selected">Sohbetin katılımcı seçimi (null = tümü).</param>
    public static TurnPlan Plan(ChatMode mode, string primary, IReadOnlyList<string> mentions, IReadOnlyCollection<string> available,
        IReadOnlyCollection<string>? selected = null)
    {
        if (available.Count == 0)
            return new TurnPlan([], false);

        var participants = ChatParticipants.Active(mode, selected, available);
        if (!participants.Contains(primary))
            primary = participants[0];

        List<string> order;
        if (mentions.Count > 0)
        {
            order = mentions.Where(available.Contains).ToList();
            if (order.Count == 0) order = [primary];
            // Birden fazla etiket varsa ve seçili model aralarındaysa önce o konuşsun.
            if (order.Remove(primary)) order.Insert(0, primary);
        }
        else
        {
            order = mode == ChatMode.Tekli
                ? [primary]
                : [primary, .. participants.Where(id => id != primary)];
        }

        var parallel = order.Count > 1 && mode == ChatMode.Karsilastir;
        return new TurnPlan(order, parallel);
    }
}
