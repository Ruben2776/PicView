using PicView.Core.Localization;

namespace PicView.Tests.Localization;

/// <summary>
/// The loaded language says whether it is written right to left, which the interface is mirrored for.
/// </summary>
[Collection("Sequential")]
public sealed class LanguageDirectionTests : IDisposable
{
    private readonly LanguageModel _previous = TranslationManager.Translation;

    public void Dispose()
    {
        TranslationManager.LoadLanguage("en");
        TranslationManager.Swap(_previous);
    }

    [Theory]
    [InlineData("he", true)]
    [InlineData("ar", true)]
    [InlineData("fa", true)]
    [InlineData("en", false)]
    [InlineData("sr-Cyrl", false)]
    [InlineData("zh-TW", false)]
    public void LoadLanguage_SaysWhetherTheLanguageIsRightToLeft(string language, bool expected)
    {
        Assert.True(TranslationManager.LoadLanguage(language));

        Assert.Equal(expected, TranslationManager.IsRightToLeft);
    }

    // Urdu is right to left but has no translation, so the English text it falls back to is laid out as English
    [Fact]
    public void LoadLanguage_NoFileForARightToLeftLanguage_FollowsTheFallbackLanguage()
    {
        TranslationManager.LoadLanguage("he");

        TranslationManager.LoadLanguage("ur");

        Assert.False(TranslationManager.IsRightToLeft);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a language")]
    public void IsRightToLeftLanguage_NoLanguage_IsLeftToRight(string? language) =>
        Assert.False(TranslationManager.IsRightToLeftLanguage(language));
}
