namespace MyG.Orkestra.Core;

public enum ProviderEventKind
{
    /// <summary>Metnin yeni gelen parçası (sona eklenir).</summary>
    Delta,
    /// <summary>O ana kadarki metnin tamamı (önceki metnin yerine geçer).</summary>
    Snapshot,
    /// <summary>Kullanıcıya gösterilecek ara durum ("yeniden deneniyor" vb.).</summary>
    Status,
    /// <summary>Token ve maliyet bilgisi.</summary>
    Usage,
    /// <summary>Sağlayıcının bildirdiği hata. Akış bu olaydan sonra biter.</summary>
    Error,
    /// <summary>Gerçek model adı (CLI takma ad kullanıldığında).</summary>
    Model,
    /// <summary>Modelin yaptığı bir işlem (dosya okuma, web araması, dosya değiştirme…); balonda listelenir.</summary>
    Activity
}

public sealed record ProviderEvent(ProviderEventKind Kind, string Text = "")
{
    public long? InputTokens { get; init; }
    public long? OutputTokens { get; init; }
    public long? CachedTokens { get; init; }
    public double? CostUsd { get; init; }

    public static ProviderEvent Delta(string text) => new(ProviderEventKind.Delta, text);
    public static ProviderEvent Snapshot(string text) => new(ProviderEventKind.Snapshot, text);
    public static ProviderEvent Status(string text) => new(ProviderEventKind.Status, text);
    public static ProviderEvent Error(string text) => new(ProviderEventKind.Error, text);
    public static ProviderEvent ModelName(string text) => new(ProviderEventKind.Model, text);
    public static ProviderEvent Act(string text) => new(ProviderEventKind.Activity, text);
}

/// <summary>Sağlayıcıyı hazır hale getirmek için kullanıcıya sunulacak adım.</summary>
public enum ProviderAction { None, Install, Login }

public sealed record ProviderStatus(bool Ready, string Summary, ProviderAction Action = ProviderAction.None);

/// <summary>
/// Orkestra'daki her yapay zekâ sağlayıcısının ortak arayüzü. Arkada abonelik CLI'si
/// (claude / codex) ya da API olabilir; arayüz ve modlar bu farkı bilmez.
/// </summary>
public interface IOrkProvider
{
    string Id { get; }
    string DisplayName { get; }
    /// <summary>"Abonelik (CLI)" veya "API".</summary>
    string Backend { get; }
    /// <summary>Ayarlardaki model (boşsa sağlayıcı varsayılanı).</summary>
    string ModelLabel { get; }

    Task<ProviderStatus> CheckAsync(CancellationToken cancellationToken = default);

    IAsyncEnumerable<ProviderEvent> StreamAsync(ProviderRequest request, CancellationToken cancellationToken = default);
}
