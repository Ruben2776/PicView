namespace PicView.Core.Localization;

public interface ILanguageService
{
    /// <summary>
    /// Loads the language the settings record holds.
    /// </summary>
    ValueTask ApplyLanguageAsync();

    IEnumerable<(string Code, string DisplayName)> GetAvailableLanguages();
}
