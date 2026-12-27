using System.Globalization;

namespace MyG.Orkestra.Core;

/// <summary>Mod kartının başlığı, açıklaması ve oturum alt başlığı.</summary>
public sealed record ModeText(string Title, string Detail, string Subtitle);

/// <summary>
/// Açık modellere göre değişen arayüz metinleri ve yerleşim kararları. Arayüzden ayrıdır, test edilebilir.
/// "enabled" listeleri Ayarlar'da açık olan sağlayıcı kimlikleridir.
/// </summary>
public static class UiTexts
{
    /// <summary>Paralel cevap sütunu bundan darsa cevaplar alt alta dizilir.</summary>
    public const double MinParallelColumnWidth = 320;

    /// <summary>Yan yana duran iki cevap balonu arasındaki boşluk.</summary>
    public const double ParallelColumnGap = 12;

    public const string NoProviderMessage =
        "Açık bir yapay zekâ sağlayıcısı yok. Ayarlar'dan Claude, GPT veya Gemini'yi etkinleştir.";

    /// <summary>Oturumun modeli kapalıysa açık olan ilk model.</summary>
    public static string EffectivePrimary(string primary, IReadOnlyCollection<string> enabled) =>
        enabled.Count == 0 || enabled.Contains(primary) ? primary : Ordered(enabled).First();

    /// <param name="enabled">Sohbetin katılımcıları (seçim yapılmadıysa açık modellerin tümü).</param>
    /// <param name="narrowed">Katılımcılar, kullanıcının sohbet seçimi yüzünden açık modellerden az.</param>
    public static ModeText Mode(ChatMode mode, string primary, IReadOnlyCollection<string> enabled, bool narrowed = false)
    {
        var title = mode switch { ChatMode.Tekli => "Tekli", ChatMode.Karsilastir => "Karşılaştır", _ => "Orkestra" };
        if (enabled.Count == 0)
            return new(title, "Açık model yok. Ayarlar'dan bir model etkinleştir.", $"{title} modu · açık model yok");

        var first = EffectivePrimary(primary, enabled);
        var name = ProviderIds.DisplayName(first);
        if (mode == ChatMode.Tekli)
        {
            var suffix = first == ProviderIds.Gemini ? "'ye" : "'a";
            return new(title, $"Mesajlar yalnızca {name}{suffix} gider. Sohbetin ortasında model değiştirebilirsin; geçmiş korunur.",
                $"Tekli mod · {name} yanıtlıyor");
        }

        if (enabled.Count == 1)
            return new(title, narrowed
                    ? $"Bu sohbete yalnızca {name} katılıyor. KATILANLAR düğmelerinden model ekleyebilirsin."
                    : $"Yalnızca {name} açık. Ayarlar'dan bir model daha etkinleştirebilirsin.",
                $"{title} modu · {name} yanıtlıyor");

        if (mode == ChatMode.Karsilastir)
        {
            var count = CountWord(enabled.Count);
            return new(title, $"Aynı mesaj {count} modele paralel gider, cevaplar yan yana görünür. Token kullanımı yaklaşık {enabled.Count} katıdır.",
                $"Karşılaştır modu · {count} model paralel yanıtlıyor");
        }

        var others = Ordered(enabled).Where(id => id != first).Select(ProviderIds.DisplayName).ToList();
        var rest = others.Count == 1
            ? $"{others[0]} onun cevabını görüp ekler veya düzeltir."
            : $"{string.Join(" ve ", others)} sırayla önceki cevapları görüp ekler veya düzeltir.";
        return new(title, $"Önce {name} yanıtlar, ardından {rest}",
            "Orkestra modu · " + string.Join(" → ", others.Prepend(name)));
    }

    public static string CompareToolTip(IReadOnlyCollection<string> enabled) => enabled.Count > 2
        ? $"Aynı mesaj {CountWord(enabled.Count)} modele paralel gider"
        : "Aynı mesaj iki modele paralel gider, cevaplar yan yana görünür";

    public static string OrchestraToolTip(IReadOnlyCollection<string> enabled) => enabled.Count > 2
        ? "Önce seçili model cevaplar, diğerleri sırayla önceki cevapları görüp ekler veya düzeltir"
        : "Önce seçili model cevaplar, diğeri onun cevabını görüp ekler veya düzeltir";

    /// <summary>Tek seferlik yönlendirme etiketleri.</summary>
    public static string Mentions(IReadOnlyCollection<string> enabled, string lastSeparator) =>
        enabled.Contains(ProviderIds.Gemini)
            ? $"@claude, @gpt, @gemini{lastSeparator}@hepsi"
            : $"@claude, @gpt{lastSeparator}@ikisi";

    /// <summary>
    /// Erişim kartında, yetkileri kullanmayan API sağlayıcıları için eklenen satır (yoksa boş).
    /// </summary>
    public static string ApiAccessNote(IReadOnlyCollection<string> enabled, IReadOnlyCollection<string> apiIds)
    {
        if (apiIds.Count == 0) return "";
        var gemini = apiIds.Contains(ProviderIds.Gemini);
        if (apiIds.Count == enabled.Count)
            return "\nUyarı: API modunda bu yetkiler uygulanmaz (yalnızca abonelik/CLI)." +
                   (gemini ? "\nGemini bu yetkileri kullanmaz." : "");
        return gemini
            ? $"\nAPI modundaki {string.Join(" ve ", Ordered(apiIds).Select(ProviderIds.DisplayName))} bu yetkileri kullanmaz."
            : "\nAPI modundaki sağlayıcı bu yetkileri kullanmaz.";
    }

    /// <summary>"Bu ay" kartının açıklaması. <paramref name="replies"/> o ayın hatasız model yanıtlarıdır.</summary>
    public static string MonthDetail(IReadOnlyCollection<OrkMessage> replies, bool geminiEnabled)
    {
        var showGemini = geminiEnabled || replies.Any(m => m.Author == ProviderIds.Gemini);

        string Line(string id)
        {
            var list = replies.Where(m => m.Author == id).ToList();
            if (list.Count == 0) return $"{ProviderIds.DisplayName(id)}: henüz yanıt yok";
            var tokens = list.Sum(m => (m.InputTokens ?? 0) + (m.OutputTokens ?? 0));
            var cost = list.Sum(m => m.CostUsd ?? 0);
            var costText = list.Any(m => m.CostUsd is not null) ? " · " + cost.ToString("$0.00", CultureInfo.InvariantCulture) : "";
            return $"{ProviderIds.DisplayName(id)}: {list.Count} yanıt · {FormatTokens(tokens)} token{costText}";
        }

        var lines = ProviderIds.All.Where(id => id != ProviderIds.Gemini || showGemini).Select(Line);
        return string.Join("\n", lines) + "\n" +
               "Bu tutar senden çekilmez: istekler API'den yapılsaydı ne tutacağını gösterir (Claude CLI bildirir). " +
               "Abonelikte Claude'un aylık programatik kullanım kredisinden düşer; Codex maliyet bildirmez." +
               (showGemini ? " Gemini maliyeti bu tutara dahil değildir." : "");
    }

    public static string FormatTokens(long n) => n switch
    {
        >= 1_000_000 => (n / 1_000_000d).ToString("0.0", CultureInfo.InvariantCulture) + "M",
        >= 1_000 => (n / 1_000d).ToString("0.0", CultureInfo.InvariantCulture) + "k",
        _ => n.ToString(CultureInfo.InvariantCulture)
    };

    /// <summary>
    /// Üç ve daha fazla paralel cevap verilen genişliğe yan yana sığmıyorsa true. İki cevap hep yan yana kalır.
    /// </summary>
    public static bool StackParallel(double width, int count) =>
        count > 2 && width > 0 && (width - ParallelColumnGap * (count - 1)) / count < MinParallelColumnWidth;

    private static IEnumerable<string> Ordered(IReadOnlyCollection<string> ids) => ProviderIds.All.Where(ids.Contains);

    private static string CountWord(int count) => count switch { 2 => "iki", 3 => "üç", _ => count.ToString(CultureInfo.InvariantCulture) };
}
