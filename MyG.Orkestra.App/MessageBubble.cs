using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MyG.Orkestra.Core;

namespace MyG.Orkestra.App;

internal static class Palette
{
    public static readonly SolidColorBrush Gold = Brush("#E7A94B");
    public static readonly SolidColorBrush Muted = Brush("#92939F");
    public static readonly SolidColorBrush Text = Brush("#E8E8EC");
    public static readonly SolidColorBrush Green = Brush("#74C484");
    public static readonly SolidColorBrush Amber = Brush("#D8A64E");
    public static readonly SolidColorBrush AmberText = Brush("#C9A56C");
    public static readonly SolidColorBrush Red = Brush("#E0626B");
    public static readonly SolidColorBrush Off = Brush("#555660");

    public static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    /// <summary>(arka plan, kenar, başlık rengi)</summary>
    public static (SolidColorBrush Back, SolidColorBrush Border, SolidColorBrush Header) For(OrkMessage m) => m switch
    {
        { IsError: true } => (Brush("#24171A"), Brush("#6B2C33"), Brush("#F08080")),
        { IsUser: true } => (Brush("#302719"), Brush("#6C512B"), Gold),
        { Author: ProviderIds.Claude } => (Brush("#1F1A18"), Brush("#4E3529"), Brush("#E39169")),
        { Author: ProviderIds.OpenAi } => (Brush("#161E1C"), Brush("#2B4C42"), Brush("#62C4A6")),
        _ => (Brush("#18191E"), Brush("#303139"), Brush("#C5C5CE"))
    };
}

/// <summary>Tek bir sohbet balonu. Metin seçilip kopyalanabilir; akış sırasında güncellenir.</summary>
internal sealed class MessageBubble : Border
{
    private readonly TextBlock _header = new() { FontWeight = FontWeights.SemiBold, FontSize = 10, Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBox _body = new()
    {
        IsReadOnly = true,
        BorderThickness = new Thickness(0),
        Background = Brushes.Transparent,
        Padding = new Thickness(0),
        FontSize = 13,
        TextWrapping = TextWrapping.Wrap,
        Foreground = Palette.Text
    };
    private readonly TextBlock _activity = new() { FontSize = 11, Foreground = Palette.Muted, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap, LineHeight = 17 };
    private readonly TextBlock _footer = new() { FontSize = 10, Foreground = Palette.Muted, Margin = new Thickness(0, 9, 0, 0), TextWrapping = TextWrapping.Wrap };

    public MessageBubble(OrkMessage message)
    {
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(14);
        if (message.IsUser)
        {
            HorizontalAlignment = HorizontalAlignment.Right;
            MaxWidth = 620;
        }

        var content = new StackPanel();
        content.Children.Add(_header);
        content.Children.Add(_activity);
        content.Children.Add(_body);
        content.Children.Add(_footer);
        Child = content;
        Update(message, streaming: false);
    }

    public void Update(OrkMessage m, bool streaming)
    {
        var (back, border, header) = Palette.For(m);
        Background = back;
        BorderBrush = border;
        _header.Foreground = header;
        _header.Text = Header(m);

        var activity = m.Activity is { Count: > 0 } list
            ? string.Join("\n", list.Count > 12 ? list.Take(5).Append($"… {list.Count - 10} işlem daha …").Concat(list.TakeLast(5)) : list)
            : "";
        _activity.Text = activity;
        _activity.Visibility = activity.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        var waiting = streaming && m.Text.Length == 0;
        _body.Text = waiting ? (m.Activity is { Count: > 0 } ? "çalışıyor…" : "yazıyor…") : m.Text;
        _body.Foreground = waiting ? Palette.Muted : Palette.Text;

        var footer = streaming ? "" : Footer(m);
        _footer.Text = footer;
        _footer.Visibility = footer.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private static string Header(OrkMessage m)
    {
        if (m.IsUser) return "SEN";
        if (m.Author == ProviderIds.System) return m.IsError ? "HATA" : "BİLGİ";
        var parts = new List<string> { ProviderIds.DisplayName(m.Author).ToUpperInvariant() };
        if (!string.IsNullOrWhiteSpace(m.Model)) parts.Add(m.Model!);
        if (!string.IsNullOrWhiteSpace(m.Backend)) parts.Add(m.Backend!);
        return string.Join("  ·  ", parts);
    }

    private static string Footer(OrkMessage m)
    {
        if (!m.IsAssistant) return "";
        var parts = new List<string>();
        if (m.InputTokens is { } input)
            parts.Add(m.CachedTokens is > 0 ? $"{FormatTokens(input)} giriş ({FormatTokens(m.CachedTokens.Value)} önbellek)" : $"{FormatTokens(input)} giriş");
        if (m.OutputTokens is { } output) parts.Add($"{FormatTokens(output)} çıkış");
        if (m.CostUsd is { } cost)
            parts.Add("≈" + cost.ToString("$0.0000", CultureInfo.InvariantCulture) + (m.Backend == "API" ? "" : " API eşdeğeri"));
        if (m.DurationSeconds is { } sec) parts.Add($"{sec.ToString("0.0", CultureInfo.InvariantCulture)} sn");
        return string.Join("  ·  ", parts);
    }

    public static string FormatTokens(long n) => n switch
    {
        >= 1_000_000 => (n / 1_000_000d).ToString("0.0", CultureInfo.InvariantCulture) + "M",
        >= 1_000 => (n / 1_000d).ToString("0.0", CultureInfo.InvariantCulture) + "k",
        _ => n.ToString(CultureInfo.InvariantCulture)
    };
}
