using System.Text.Json.Serialization;

namespace MyG.Orkestra.Core;

/// <summary>Sağlayıcı kimlikleri. Sohbet geçmişinde mesajın yazarı olarak saklanır.</summary>
public static class ProviderIds
{
    public const string User = "user";
    public const string Claude = "claude";
    public const string OpenAi = "openai";
    public const string Gemini = "gemini";
    public const string System = "system";

    public static readonly IReadOnlyList<string> All = [Claude, OpenAi, Gemini];

    public static string DisplayName(string id) => id switch
    {
        Claude => "Claude",
        OpenAi => "GPT",
        Gemini => "Gemini",
        User => "Sen",
        _ => id
    };
}

/// <summary>Bir oturumun mesajları kime ve hangi sırayla gönderdiği.</summary>
public enum ChatMode
{
    /// <summary>Mesaj sadece seçili modele gider.</summary>
    Tekli,
    /// <summary>Aynı mesaj açık modellere paralel gider, cevaplar yan yana gösterilir.</summary>
    Karsilastir,
    /// <summary>Önce seçili model cevaplar, ardından diğerleri sırayla önceki cevapları da görerek ekler/düzeltir.</summary>
    Orkestra
}

/// <summary>Sağlayıcıdan bağımsız sohbet mesajı.</summary>
public sealed class OrkMessage
{
    /// <summary>"user", "claude", "openai", "gemini" veya "system" (hata/bilgi).</summary>
    public string Author { get; set; } = "";
    public string? Model { get; set; }
    /// <summary>"Abonelik (CLI)" veya "API".</summary>
    public string? Backend { get; set; }
    public string Text { get; set; } = "";
    public DateTime Time { get; set; } = DateTime.Now;
    public bool IsError { get; set; }
    /// <summary>Aynı kullanıcı mesajına verilen cevaplar aynı tur kimliğini taşır.</summary>
    public string? TurnId { get; set; }
    /// <summary>Karşılaştır modunda paralel üretilen cevaplar (yan yana çizilir).</summary>
    public bool Parallel { get; set; }
    public long? InputTokens { get; set; }
    public long? OutputTokens { get; set; }
    public long? CachedTokens { get; set; }
    public double? CostUsd { get; set; }
    public double? DurationSeconds { get; set; }
    /// <summary>Modelin yaptığı işlemler (okunan dosya, web araması, değiştirilen dosya…).</summary>
    public List<string>? Activity { get; set; }

    // --- Eski (MyG JARVIS / ilk Orkestra) kayıt biçimi; sadece okumada kullanılır ---
    [JsonPropertyName("Sender"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacySender { get; set; }

    [JsonPropertyName("IsUser"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? LegacyIsUser { get; set; }

    [JsonIgnore] public bool IsUser => Author == ProviderIds.User;
    [JsonIgnore] public bool IsAssistant => Author is ProviderIds.Claude or ProviderIds.OpenAi or ProviderIds.Gemini;

    /// <summary>Eski biçimle kaydedilmiş mesajı yeni alanlara taşır.</summary>
    public void Normalize()
    {
        if (string.IsNullOrEmpty(Author))
        {
            if (LegacyIsUser == true)
                Author = ProviderIds.User;
            else if (LegacySender is "BAĞLANTI HATASI")
            {
                Author = ProviderIds.System;
                IsError = true;
            }
            else
            {
                // Eski sürüm yalnızca OpenAI API ile konuşuyordu ("ORKESTRA" / "JARVIS").
                Author = ProviderIds.OpenAi;
                Backend ??= "API";
            }
        }
        LegacySender = null;
        LegacyIsUser = null;
    }
}

/// <summary>Modellerin seçilen klasöre erişim düzeyi.</summary>
public enum FolderAccess
{
    /// <summary>Klasör erişimi yok.</summary>
    Yok,
    /// <summary>Dosyaları okuyabilir, arayabilir.</summary>
    Okuma,
    /// <summary>Okuma + yalnızca bu klasörün içinde dosya oluşturma/değiştirme.</summary>
    Yazma
}

/// <summary>Bir oturumda modellere verilen yetkiler (yalnızca abonelik/CLI sağlayıcılarında uygulanır).</summary>
public sealed record Workspace(string? Folder, FolderAccess Access, bool Internet)
{
    public static readonly Workspace None = new(null, FolderAccess.Yok, false);
    public bool HasFolder => Access != FolderAccess.Yok && !string.IsNullOrWhiteSpace(Folder);
    public bool HasAnyTool => HasFolder || Internet;
}

public sealed class OrkSession
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "Yeni sohbet";
    public ChatMode Mode { get; set; } = ChatMode.Orkestra;
    /// <summary>Tekli modda konuşan, Orkestra modunda ilk konuşan model.</summary>
    public string Primary { get; set; } = ProviderIds.Claude;
    public DateTime Created { get; set; } = DateTime.Now;
    public List<OrkMessage> Messages { get; set; } = [];
    /// <summary>Modellerin çalışacağı klasör (boşsa yok).</summary>
    public string? WorkFolder { get; set; }
    public FolderAccess FolderAccess { get; set; } = FolderAccess.Yok;
    public bool Internet { get; set; }
    /// <summary>Karşılaştır/Orkestra modunda katılan modeller; null = Ayarlar'da açık olanların tümü.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Participants { get; set; }

    public Workspace GetWorkspace() => new(WorkFolder, FolderAccess, Internet);
}
