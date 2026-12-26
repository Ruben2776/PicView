using PicView.Core.Localization;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.SettingsManagement;

public static class LanguageUpdater
{
    public static void UpdateLanguage(TranslationViewModel translationViewModel, bool settingsExists)
    {
        if (settingsExists)
        {
            TranslationManager.LoadLanguage(Settings.UIProperties.UserLanguage ?? "en");
        }
        else
        {
            TranslationManager.DetermineAndLoadLanguage();
        }
        
        translationViewModel.UpdateLanguage();
    }

    /// <summary>
    /// Loads the language with the code <paramref name="languageCode"/> on a worker, whatever the settings record holds
    /// by then.
    /// </summary>
    public static Task UpdateLanguageAsync(TranslationViewModel translationViewModel, string languageCode) =>
        Task.Run(() =>
        {
            TranslationManager.LoadLanguage(languageCode);
            translationViewModel.UpdateLanguage();
        });
}
