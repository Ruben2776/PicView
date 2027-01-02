using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Data;
using PicView.Avalonia.Services;
using PicView.Avalonia.SettingsManagement;
using PicView.Core.Config;
using PicView.Core.Localization;
using PicView.Core.ViewModels;
using R3;
using ZLinq;

namespace PicView.Tests;

[Collection("Sequential")]
public class LanguageAndSettingsUnitTest
{
    public LanguageAndSettingsUnitTest()
    {
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
    }

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }

    [Fact]
    public async Task CheckIfSettingsWorks()
    {
        LoadSettings();
        Assert.NotNull(Settings);
        var testSave = await SaveSettingsAsync();
        Assert.True(testSave);
    }

    [Fact]
    public void EscLeavesFullscreen_TurnedOff_StaysOffAfterSavingAndLoading()
    {
        var settings = GetDefaults();
        settings.WindowProperties!.EscLeavesFullscreen = false;

        var json = JsonSerializer.Serialize(settings, SettingsGenerationContext.Default.AppSettings);
        var loaded = JsonSerializer.Deserialize(json, SettingsGenerationContext.Default.AppSettings);

        Assert.False(loaded!.WindowProperties!.EscLeavesFullscreen);
    }

    [Fact]
    public void DoubleClickBehavior_ToggleZoomTo100_StaysAfterSavingAndLoading()
    {
        var settings = GetDefaults();
        settings.UIProperties!.DoubleClickBehavior = 3;

        var json = JsonSerializer.Serialize(settings, SettingsGenerationContext.Default.AppSettings);
        var loaded = JsonSerializer.Deserialize(json, SettingsGenerationContext.Default.AppSettings);

        Assert.Equal(3, EnsureSettings(loaded!).UIProperties!.DoubleClickBehavior);
    }

    [Fact]
    public void EscLeavesFullscreen_MissingFromSavedSettings_IsOn()
    {
        const string json = """{ "WindowProperties": { "Fullscreen": true } }""";

        var loaded = JsonSerializer.Deserialize(json, SettingsGenerationContext.Default.AppSettings);

        Assert.True(EnsureSettings(loaded!).WindowProperties!.EscLeavesFullscreen);
    }

    [Fact]
    public void HideGalleryAtFileCount_MissingFromSavedSettings_IsNoLimit()
    {
        const string json = """{ "Gallery": { "IsGalleryDocked": true } }""";

        var loaded = JsonSerializer.Deserialize(json, SettingsGenerationContext.Default.AppSettings);

        Assert.Equal(0, EnsureSettings(loaded!).Gallery!.HideGalleryAtFileCount);
    }

    [Fact]
    public void HideGalleryAtFileCount_Set_StaysAfterSavingAndLoading()
    {
        var settings = GetDefaults();
        settings.Gallery!.HideGalleryAtFileCount = 100_000;

        var json = JsonSerializer.Serialize(settings, SettingsGenerationContext.Default.AppSettings);
        var loaded = JsonSerializer.Deserialize(json, SettingsGenerationContext.Default.AppSettings);

        Assert.Equal(100_000, loaded!.Gallery!.HideGalleryAtFileCount);
    }

    [Fact]
    public void CheckLanguages()
    {
        // Load the keys from the en.json file
        var enJsonPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config/Languages/en.json");
        var enKeys = GetJsonKeys(enJsonPath);
    
        var languages = TranslationManager.GetLanguages();
    
        // Check each language file against en.json keys
        foreach (var language in languages)
        {
            if (language.FullName.Equals(enJsonPath, StringComparison.OrdinalIgnoreCase))
            {
                continue; // Skip the en.json file itself
            }

            var languageKeys = GetJsonKeys(language.FullName);
            var missingKeys = enKeys.Except(languageKeys).ToList();
            var extraKeys = languageKeys.Except(enKeys).ToList();

            Assert.False(missingKeys.Count != 0,
                $"Missing keys in {Path.GetFileName(language.FullName)}: {string.Join(", ", missingKeys)}");
            Assert.True(extraKeys.Count == 0,
                $"Extra keys in {Path.GetFileName(language.FullName)}: {string.Join(", ", extraKeys)}");
            Assert.True(enKeys.SetEquals(languageKeys), $"Key mismatch in {Path.GetFileName(language.FullName)}");
        }
    }

    private HashSet<string> GetJsonKeys(string filePath)
    {
        var jsonString = File.ReadAllText(filePath);
        var jsonDocument = JsonDocument.Parse(jsonString);
        var root = jsonDocument.RootElement;
    
        var keys = new HashSet<string>();
        foreach (var property in root.EnumerateObject())
        {
            keys.Add(property.Name);
        }
    
        return keys;
    }

    [Fact]
    public void ChangeLanguage()
    {
        LoadSettings();
        Assert.NotNull(Settings);

        var loadedEn = TranslationManager.LoadLanguage("en");
        Assert.True(loadedEn);
        Assert.Equal("Image", TranslationManager.Translation.Image);

        var loadedDa = TranslationManager.LoadLanguage("da");
        Assert.True(loadedDa);
        Assert.Equal("Billede", TranslationManager.Translation.Image);
    }

    [Fact]
    public void GetLanguageModel_English_HasTheGalleryDisplayModeTexts()
    {
        var en = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));

        Assert.Equal("Gallery display mode", en.GalleryDisplayMode);
        Assert.Equal("Grid", en.Grid);
        Assert.Equal("Masonry", en.Masonry);
        Assert.Equal("Rows", en.Rows);
        Assert.Equal("Switch gallery display mode", en.ToggleGalleryDisplayMode);
    }

    [Fact]
    public void UpdateLanguage_English_PublishesTheGalleryDisplayModeTexts()
    {
        TranslationManager.GetLanguageModel(new CultureInfo("en-US"));
        var vm = new TranslationViewModel();

        vm.UpdateLanguage();

        Assert.Equal("Gallery display mode", vm.GalleryDisplayMode.Value);
        Assert.Equal("Grid", vm.Grid.Value);
        Assert.Equal("Masonry", vm.Masonry.Value);
        Assert.Equal("Rows", vm.Rows.Value);
        Assert.Equal("Switch gallery display mode", vm.ToggleGalleryDisplayMode.Value);
    }

    [Fact]
    public void LanguageFiles_GalleryKeys_HaveText()
    {
        string[] keys = ["GalleryDisplayMode", "Grid", "Masonry", "Rows", "ToggleGalleryDisplayMode",
            "ToggleImageGallery", "ToggleDockedGallery"];

        foreach (var language in TranslationManager.GetLanguages())
        {
            using var document = JsonDocument.Parse(File.ReadAllText(language.FullName));
            foreach (var key in keys)
            {
                Assert.True(document.RootElement.TryGetProperty(key, out var value) &&
                            !string.IsNullOrWhiteSpace(value.GetString()),
                    $"{key} has no text in {language.Name}");
            }
        }
    }

    [Fact]
    public void GetLanguageModel_LoadsExpectedTranslations()
    {
        var enModel = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));
        Assert.NotNull(enModel);
        Assert.Equal("Image", enModel.Image);
        Assert.Equal("Hotkey", enModel.Hotkey);

        var daModel = TranslationManager.GetLanguageModel(new CultureInfo("da-DK"));
        Assert.NotNull(daModel);
        Assert.Equal("Billede", daModel.Image);
        Assert.Equal("Genvejstast", daModel.Hotkey);
    }

    [Theory]
    [InlineData("zh-CN")]
    [InlineData("tr-TR")]
    [InlineData("en-US")]
    public void NativeLanguageName_DoesNotFollowTheSystemLanguage(string systemLanguage)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(systemLanguage);
            Assert.Equal("English", LanguageService.NativeLanguageName("en"));
            Assert.Equal("Türkçe", LanguageService.NativeLanguageName("tr"));
            Assert.Equal("Deutsch", LanguageService.NativeLanguageName("de"));
            Assert.StartsWith("中文", LanguageService.NativeLanguageName("zh-CN"), StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void NativeLanguageName_CapitalizesLanguagesThatNameThemselvesInLowerCase()
    {
        Assert.Equal("Español", LanguageService.NativeLanguageName("es"));
        Assert.Equal("Français", LanguageService.NativeLanguageName("fr"));
    }

    [Fact]
    public void LanguageItem_ToString_ReturnsDisplayName()
    {
        var item = new LanguageItem("da", "Danish");
        Assert.Equal("Danish", item.ToString());
    }

    [Fact]
    public void ComboBox_WithDisplayMemberBinding_PopulatesSelectionBoxItemTemplate()
    {
        var cb = new ComboBox();
        var items = new List<LanguageItem>
        {
            new("da", "Danish"),
            new("en", "English")
        };
        cb.ItemsSource = items;
        cb.DisplayMemberBinding = new Binding("DisplayName");
        cb.SelectedIndex = 0;

        Assert.NotNull(cb.SelectionBoxItemTemplate);
        Assert.Equal(items[0], cb.SelectionBoxItem);
    }

    [Theory]
    // Chinese variants
    [InlineData("zh-CN", "zh-CN")]
    [InlineData("zh-SG", "zh-CN")]
    [InlineData("zh-Hans", "zh-CN")]
    [InlineData("zh-TW", "zh-TW")]
    [InlineData("zh-HK", "zh-TW")]
    [InlineData("zh-MO", "zh-TW")]
    [InlineData("zh-Hant", "zh-TW")]
    [InlineData("zh-Hant-TW", "zh-TW")]
    // Serbian variants
    [InlineData("sr-Cyrl", "sr-Cyrl")]
    [InlineData("sr-Cyrl-RS", "sr-Cyrl")]
    [InlineData("sr-Latn", "sr-Latn")]
    [InlineData("sr-Latn-RS", "sr-Latn")]
    [InlineData("sr-Latn-BA", "sr-Latn")]
    // German regions
    [InlineData("de", "de")]
    [InlineData("de-DE", "de")]
    [InlineData("de-AT", "de")]
    [InlineData("de-CH", "de")]
    [InlineData("de-LI", "de")]
    // Portuguese
    [InlineData("pt-BR", "pt-br")]
    [InlineData("pt-PT", "pt-br")]
    [InlineData("pt", "pt-br")]
    // Supported standard cultures
    [InlineData("da-DK", "da")]
    [InlineData("fr-FR", "fr")]
    [InlineData("fr-CA", "fr")]
    [InlineData("es-ES", "es")]
    [InlineData("es-MX", "es")]
    [InlineData("it-IT", "it")]
    [InlineData("ja-JP", "ja")]
    [InlineData("ko-KR", "ko")]
    [InlineData("nl-NL", "nl")]
    [InlineData("pl-PL", "pl")]
    [InlineData("ro-RO", "ro")]
    [InlineData("ru-RU", "ru")]
    [InlineData("sv-SE", "sv")]
    [InlineData("tr-TR", "tr")]
    [InlineData("ca-ES", "ca")]
    [InlineData("he-IL", "he")]
    [InlineData("hu-HU", "hu")]
    [InlineData("sl-SI", "sl")]
    [InlineData("en-US", "en")]
    [InlineData("en-GB", "en")]
    [InlineData("ar-SA", "ar")]
    [InlineData("ar-EG", "ar")]
    [InlineData("fa-IR", "fa")]
    [InlineData("fa-AF", "fa")]
    // Unsupported/custom cultures fallback to English
    [InlineData("fi-FI", "en")]
    [InlineData("is-IS", "en")]
    [InlineData("sw-KE", "en")]
    [InlineData("xx-YY", "en")]
    public void DetermineCorrectLanguage_WithSpecificCultures_ReturnsExpectedAvailableLanguage(
        string cultureName,
        string expectedLanguageCode)
    {
        var availableLanguages = TranslationManager.GetLanguages()
            .Select(x => Path.GetFileNameWithoutExtension(x.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Contains(expectedLanguageCode, availableLanguages);

        var customCulture = new CultureInfo(cultureName);
        var originalCulture = CultureInfo.CurrentUICulture;

        try
        {
            // Simulate startup where thread UI culture reflects the user's culture
            CultureInfo.CurrentUICulture = customCulture;

            var chosenFromStartup = TranslationManager.DetermineCorrectLanguage();
            Assert.Equal(expectedLanguageCode, chosenFromStartup);
            Assert.Contains(chosenFromStartup, availableLanguages);

            // Also test explicit parameter passing
            var chosenFromParameter = TranslationManager.DetermineCorrectLanguage(customCulture);
            Assert.Equal(expectedLanguageCode, chosenFromParameter);
            Assert.Contains(chosenFromParameter, availableLanguages);
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [Fact]
    public void EveryAvailableLanguageFile_CanBeDetermined_OrFallsBackToValidAvailableLanguage()
    {
        var availableLanguages = TranslationManager.GetLanguages()
            .Select(x => Path.GetFileNameWithoutExtension(x.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.NotEmpty(availableLanguages);

        foreach (var file in TranslationManager.GetLanguages())
        {
            var code = Path.GetFileNameWithoutExtension(file.Name);
            var culture = new CultureInfo(code);
            var chosen = TranslationManager.DetermineCorrectLanguage(culture);

            Assert.Contains(chosen, availableLanguages);
        }
    }

    [Theory]
    [InlineData("da-DK", "da")]
    [InlineData("de-DE", "de")]
    [InlineData("zh-TW", "zh-TW")]
    [InlineData("pt-BR", "pt-br")]
    [InlineData("sr-Latn-RS", "sr-Latn")]
    [InlineData("fi-FI", "en")]
    public void DetermineAndLoadLanguage_UponStartup_SetsUserLanguageAndLoadsTranslations(
        string cultureName,
        string expectedLanguageCode)
    {
        LoadSettings();
        Assert.NotNull(Settings);

        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(cultureName);

            TranslationManager.DetermineAndLoadLanguage();

            Assert.Equal(expectedLanguageCode, Settings.UIProperties.UserLanguage);
            Assert.NotNull(TranslationManager.Translation);
            Assert.False(string.IsNullOrWhiteSpace(TranslationManager.Translation.Image));
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [Fact]
    public void LanguageUpdater_StartupWithNoSettings_SelectsCorrectLanguageAndUpdatesViewModel()
    {
        LoadSettings();
        Assert.NotNull(Settings);

        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("da-DK");

            var vm = new TranslationViewModel();
            LanguageUpdater.UpdateLanguage(vm, settingsExists: false);

            Assert.Equal("da", Settings.UIProperties.UserLanguage);
            Assert.Equal("Billede", vm.Image.Value);
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }
}
