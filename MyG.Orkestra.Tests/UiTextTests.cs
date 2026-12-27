using MyG.Orkestra.Core;

namespace MyG.Orkestra.Tests;

public class UiTextTests
{
    private static readonly string[] Two = [ProviderIds.Claude, ProviderIds.OpenAi];
    private static readonly string[] Three = [ProviderIds.Claude, ProviderIds.OpenAi, ProviderIds.Gemini];

    [Fact]
    public void TwoModelTextsAreUnchanged()
    {
        var compare = UiTexts.Mode(ChatMode.Karsilastir, ProviderIds.Claude, Two);
        Assert.Equal("Aynı mesaj iki modele paralel gider, cevaplar yan yana görünür. Token kullanımı yaklaşık 2 katıdır.", compare.Detail);
        Assert.Equal("Karşılaştır modu · iki model paralel yanıtlıyor", compare.Subtitle);

        var orchestra = UiTexts.Mode(ChatMode.Orkestra, ProviderIds.OpenAi, Two);
        Assert.Equal("Önce GPT yanıtlar, ardından Claude onun cevabını görüp ekler veya düzeltir.", orchestra.Detail);
        Assert.Equal("Orkestra modu · GPT → Claude", orchestra.Subtitle);
        Assert.Equal("@claude, @gpt veya @ikisi", UiTexts.Mentions(Two, " veya "));
    }

    [Fact]
    public void ThreeModelTexts()
    {
        Assert.Equal("Orkestra modu · Claude → GPT → Gemini",
            UiTexts.Mode(ChatMode.Orkestra, ProviderIds.Claude, Three).Subtitle);
        var compare = UiTexts.Mode(ChatMode.Karsilastir, ProviderIds.Claude, Three);
        Assert.Contains("üç modele", compare.Detail);
        Assert.Contains("3 katıdır", compare.Detail);
        Assert.Equal("@claude, @gpt, @gemini, @hepsi", UiTexts.Mentions(Three, ", "));
    }

    [Fact]
    public void DisabledPrimaryFallsBackToFirstEnabled()
    {
        Assert.Equal(ProviderIds.Claude, UiTexts.EffectivePrimary(ProviderIds.Gemini, Two));
        Assert.Equal("Tekli mod · Claude yanıtlıyor", UiTexts.Mode(ChatMode.Tekli, ProviderIds.Gemini, Two).Subtitle);
        Assert.Equal(ProviderIds.Gemini, UiTexts.EffectivePrimary(ProviderIds.Gemini, []));
        Assert.Contains("açık model yok", UiTexts.Mode(ChatMode.Orkestra, ProviderIds.Claude, []).Subtitle);
    }

    [Fact]
    public void ApiAccessNoteNamesGemini()
    {
        Assert.Equal("", UiTexts.ApiAccessNote(Two, []));
        Assert.Equal("\nAPI modundaki sağlayıcı bu yetkileri kullanmaz.", UiTexts.ApiAccessNote(Two, [ProviderIds.OpenAi]));
        Assert.Equal("\nAPI modundaki Gemini bu yetkileri kullanmaz.", UiTexts.ApiAccessNote(Three, [ProviderIds.Gemini]));
        Assert.Contains("Gemini", UiTexts.ApiAccessNote([ProviderIds.Gemini], [ProviderIds.Gemini]));
    }

    [Fact]
    public void MonthDetailShowsGeminiOnlyWhenEnabledOrUsed()
    {
        Assert.DoesNotContain("Gemini", UiTexts.MonthDetail([], geminiEnabled: false));
        Assert.Contains("Gemini: henüz yanıt yok", UiTexts.MonthDetail([], geminiEnabled: true));
        var used = new OrkMessage { Author = ProviderIds.Gemini, InputTokens = 1000, OutputTokens = 500 };
        Assert.Contains("Gemini: 1 yanıt · 1.5k token", UiTexts.MonthDetail([used], geminiEnabled: false));
    }

    [Theory]
    [InlineData(983, 3, true)]
    [InlineData(984, 3, false)]
    [InlineData(400, 2, false)]
    [InlineData(0, 3, false)]
    public void ParallelRepliesStackWhenColumnsAreNarrow(double width, int count, bool expected) =>
        Assert.Equal(expected, UiTexts.StackParallel(width, count));
}
