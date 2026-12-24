using Avalonia;
using PicView.Avalonia.Services;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ViewModels;

namespace PicView.Tests.Services;

[Collection("Sequential")]
public class LanguageServiceTests
{
    public LanguageServiceTests()
    {
        SetDefaults();
    }

    // The record can hold a later pick by the time a load reads its file
    [AvaloniaFact]
    public async Task ApplyLanguageAsync_AnotherLanguageInTheRecord_ShowsTheOneItIsGiven()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(),
            saveSettings: static () => ValueTask.FromResult(true));
        var application = Application.Current!;
        var previous = application.DataContext;
        application.DataContext = core;
        try
        {
            Settings.UIProperties.UserLanguage = "de";

            await new LanguageService().ApplyLanguageAsync("da");

            Assert.Equal("Billede", core.Translation.Image.Value);
            Assert.Equal("de", Settings.UIProperties.UserLanguage);
        }
        finally
        {
            application.DataContext = previous;
            TranslationManager.LoadLanguage("en");
        }
    }
}
