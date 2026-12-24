namespace PicView.Core.Localization;

public interface ILanguageService
{
    /// <summary>
    /// Loads a language and shows PicView in it. The settings record is neither read nor written.
    /// </summary>
    /// <param name="languageCode">The code of the language.</param>
    ValueTask ApplyLanguageAsync(string languageCode);

    IEnumerable<(string Code, string DisplayName)> GetAvailableLanguages();
}
