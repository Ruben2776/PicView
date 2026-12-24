using System.Windows.Input;
using PicView.Core.Config;
using PicView.Core.ColorHandling;
using PicView.Core.ISettings;
using PicView.Core.Localization;
using PicView.Core.SettingsSearch;
using PicView.Core.ViewModels;
using PicView.Tests.Config;
using R3;

namespace PicView.Tests;

[Collection("Sequential")]
public class SettingsViewModelTests
{
    public SettingsViewModelTests()
    {
        SetDefaults();
        TranslationManager.Init();
    }

    [Fact]
    public void RestoreLastTab_Zero_SetsOverview()
    {
        using var vm = new SettingsViewModel(new TranslationViewModel(), NewSettings());
        vm.RestoreLastTab(0);
        Assert.True(vm.IsOverviewVisible.Value);
    }

    [Fact]
    public void RestoreLastTab_One_SetsGeneral()
    {
        using var vm = new SettingsViewModel(new TranslationViewModel(), NewSettings());
        vm.RestoreLastTab(1);
        Assert.False(vm.IsOverviewVisible.Value);
        Assert.Equal(SettingsCategory.General, vm.SelectedCategory.Value);
    }

    [Fact]
    public void RestoreLastTab_CategoryWithScrollOffset_LeavesTheOffsetForTheViewOnce()
    {
        using var vm = new SettingsViewModel(new TranslationViewModel(), NewSettings());
        vm.RestoreLastTab(4, 820);

        Assert.True(vm.TryTakePendingScrollOffset(out var offset));
        Assert.Equal(820, offset);
        Assert.False(vm.TryTakePendingScrollOffset(out _));
    }

    [Fact]
    public void RestoreLastTab_Overview_LeavesNoScrollOffset()
    {
        using var vm = new SettingsViewModel(new TranslationViewModel(), NewSettings());
        vm.RestoreLastTab(0, 820);

        Assert.False(vm.TryTakePendingScrollOffset(out _));
    }

    [Fact]
    public void Navigation_History_Works()
    {
        using var vm = new SettingsViewModel(new TranslationViewModel(), NewSettings());
        vm.RestoreLastTab(0); // Start at Overview
        
        // Go to General
        // Simulate what happens when user clicks or scrolls
        // The VM subscribes to changes.
        vm.SelectedCategory.Value = SettingsCategory.General;
        vm.IsOverviewVisible.Value = false;
        
        // Expect Back enabled
        // Wait, subscriptions are synchronous? R3 usually is.
        Assert.True(vm.IsBackButtonEnabled.Value, "Back button should be enabled after navigation");
        
        // Go Back
        // Assert.True(vm.GoBackCommand.CanExecute(Unit.Default)); // CanExecute might take different args or ICommand interface
        Assert.True(((ICommand)vm.GoBackCommand).CanExecute(null));
        vm.GoBackCommand.Execute(Unit.Default);
        
        Assert.True(vm.IsOverviewVisible.Value, "Should be back at Overview");
        Assert.False(vm.IsBackButtonEnabled.Value, "Back button should be disabled at start");
        Assert.True(vm.IsForwardButtonEnabled.Value, "Forward button should be enabled");
        
        // Go Forward
        vm.GoForwardCommand.Execute(Unit.Default);
        Assert.False(vm.IsOverviewVisible.Value, "Should be forward at General");
        Assert.Equal(SettingsCategory.General, vm.SelectedCategory.Value);
    }
    
    [Fact]
    public void Constructor_UnstartedSettings_StartsTheExtraSettingsOnly()
    {
        var saves = 0;
        var settings = new GlobalSettingsViewModel(new CoalescedSave(() => { saves++; return ValueTask.FromResult(true); }));
        using var vm = new SettingsViewModel(new TranslationViewModel(), settings);
        using var again = new SettingsViewModel(new TranslationViewModel(), settings);
        var history = Settings.Navigation.IsFileHistoryEnabled;

        settings.WindowMargin.Value = 42;
        settings.IsFileHistoryEnabled.Value = !history;

        Assert.Equal(42, Settings.WindowProperties.Margin);
        Assert.Equal(1, saves);
        Assert.Equal(history, Settings.Navigation.IsFileHistoryEnabled);
    }

    private static GlobalSettingsViewModel NewSettings() => StartedSettings.New();

    [Fact]
    public void SetFadeButtons_WritesThePublishedSetting()
    {
        var settings = NewSettings();
        using var vm = Started(settings);
        var show = !settings.ShowFadeButtons.Value;

        vm.SetFadeButtonsCommand.Execute(show);

        Assert.Equal(show, settings.ShowFadeButtons.Value);
        Assert.Equal(show, Settings.UIProperties.ShowAltInterfaceButtons);
    }

    private static SettingsViewModel Started(GlobalSettingsViewModel settings)
    {
        var vm = new SettingsViewModel(new TranslationViewModel(), settings);
        vm.Initialize(new NoThemeService(), new NoLanguageService(), new NoImageSettingsService());
        return vm;
    }

    [Fact]
    public void WindowBackdropIndex_StartsFromTheSavedFlags()
    {
        Settings.Theme.UseAcrylic = false;
        var settings = NewSettings();

        using var vm = Started(settings);

        Assert.Equal((int)WindowBackdrop.Transparent, settings.Extra!.WindowBackdropIndex.Value);
    }

    [Fact]
    public void WindowBackdropIndex_SavedMicaWithoutSupport_ShowsBlur()
    {
        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Mica);
        var settings = NewSettings();

        using var vm = Started(settings);

        var expected = WindowBackdrops.IsMicaSupported ? WindowBackdrop.Mica : WindowBackdrop.Blur;
        Assert.Equal((int)expected, settings.Extra!.WindowBackdropIndex.Value);
    }

    [Fact]
    public void ThemeColorAndBackdrop_Changed_AreAppliedAfterTheRecordIsWritten()
    {
        Settings.Theme.Dark = true;
        Settings.Theme.GlassTheme = false;
        var themeService = new RecordingThemeService();
        var settings = NewSettings();
        using var vm = new SettingsViewModel(new TranslationViewModel(), settings);
        vm.Initialize(themeService, new NoLanguageService(), new NoImageSettingsService());
        Assert.Empty(themeService.Applied);

        settings.Extra!.ThemeIndex.Value = (int)ThemeChoice.Light;
        vm.SetColorThemeCommand.Execute(ColorOptions.Pink);
        settings.Extra!.WindowBackdropIndex.Value = (int)WindowBackdrop.None;

        Assert.Equal(["Theme Light", $"Color {(int)ColorOptions.Pink}", "Backdrop None"], themeService.Applied);
    }

    [Fact]
    public void WindowBackdropIndex_NoSelection_AppliesNothing()
    {
        var themeService = new RecordingThemeService();
        var settings = NewSettings();
        using var vm = new SettingsViewModel(new TranslationViewModel(), settings);
        vm.Initialize(themeService, new NoLanguageService(), new NoImageSettingsService());

        settings.Extra!.WindowBackdropIndex.Value = -1;

        Assert.True(Settings.Theme.UseAcrylic);
        Assert.Empty(themeService.Applied);
    }

    [Fact]
    public void ImageScalingIndex_Changed_IsAppliedAfterTheRecordIsWritten()
    {
        Settings.ImageScaling.IsScalingSetToNearestNeighbor = false;
        var imageSettingsService = new RecordingImageSettingsService();
        var settings = NewSettings();
        using var vm = new SettingsViewModel(new TranslationViewModel(), settings);
        vm.Initialize(new NoThemeService(), new NoLanguageService(), imageSettingsService);
        Assert.Empty(imageSettingsService.Applied);

        settings.Extra!.ImageScalingIndex.Value = 1;
        settings.Extra!.ImageScalingIndex.Value = 0;

        Assert.Equal([true, false], imageSettingsService.Applied);
    }

    [Fact]
    public void ImageScalingIndex_NoSelection_AppliesNothing()
    {
        var imageSettingsService = new RecordingImageSettingsService();
        var settings = NewSettings();
        using var vm = new SettingsViewModel(new TranslationViewModel(), settings);
        vm.Initialize(new NoThemeService(), new NoLanguageService(), imageSettingsService);

        settings.Extra!.ImageScalingIndex.Value = -1;

        Assert.Empty(imageSettingsService.Applied);
    }

    [Fact]
    public void UserLanguage_Changed_LoadsItOnce()
    {
        Settings.UIProperties.UserLanguage = "en";
        var languageService = new RecordingLanguageService();
        var settings = NewSettings();
        using var vm = new SettingsViewModel(new TranslationViewModel(), settings);
        vm.Initialize(new NoThemeService(), languageService, new NoImageSettingsService());

        settings.Extra!.UserLanguage.Value = "da";
        settings.Extra!.UserLanguage.Value = "DA";

        Assert.Equal(["da"], languageService.Loaded);
    }

    [Fact]
    public void UserLanguage_ClearedAndPutBack_LoadsNothing()
    {
        Settings.UIProperties.UserLanguage = "da";
        var languageService = new RecordingLanguageService();
        var settings = NewSettings();
        using var vm = new SettingsViewModel(new TranslationViewModel(), settings);
        vm.Initialize(new NoThemeService(), languageService, new NoImageSettingsService());

        settings.Extra!.UserLanguage.Value = null!;
        settings.Extra!.UserLanguage.Value = "da";

        Assert.Empty(languageService.Loaded);
    }

    [Fact]
    public async Task UserLanguage_ChangedDuringALoad_LoadsTheLastOneAfterIt()
    {
        Settings.UIProperties.UserLanguage = "en";
        var languageService = new HeldLanguageService();
        var settings = NewSettings();
        using var vm = new SettingsViewModel(new TranslationViewModel(), settings);
        vm.Initialize(new NoThemeService(), languageService, new NoImageSettingsService());

        settings.Extra!.UserLanguage.Value = "da";
        settings.Extra!.UserLanguage.Value = "de";
        Assert.Equal(["da"], languageService.Loaded);
        languageService.FirstLoad.SetResult();
        await languageService.SecondLoadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10),
            TestContext.Current.CancellationToken);

        Assert.Equal(["da", "de"], languageService.Loaded);
        Assert.False(languageService.Overlapped);
    }

    [Fact]
    public void UserLanguage_ChangedAndBackBeforeALoadEnds_ShowsTheStoredOne()
    {
        Settings.UIProperties.UserLanguage = "en";
        var languageService = new SlowLanguageService();
        var settings = NewSettings();
        using var vm = new SettingsViewModel(new TranslationViewModel(), settings);
        vm.Initialize(new NoThemeService(), languageService, new NoImageSettingsService());

        settings.Extra!.UserLanguage.Value = "da";
        settings.Extra!.UserLanguage.Value = "de";
        languageService.Worker.SetResult();
        settings.Extra!.UserLanguage.Value = "da";
        languageService.File.SetResult();

        Assert.Equal("da", Settings.UIProperties.UserLanguage);
        Assert.Equal("da", languageService.Shown);
    }

    /// <summary>Loads as the real one does: on a worker, which starts later, and from a file, which takes a while.</summary>
    private sealed class SlowLanguageService : ILanguageService
    {
        public TaskCompletionSource Worker { get; } = new();
        public TaskCompletionSource File { get; } = new();
        public string? Shown { get; private set; }

        public async ValueTask ApplyLanguageAsync(string languageCode)
        {
            await Worker.Task;
            await File.Task;
            Shown = languageCode;
        }

        public IEnumerable<(string Code, string DisplayName)> GetAvailableLanguages() => [];
    }

    /// <summary>Holds its first load until the test ends it, and notes a load that starts before then.</summary>
    private sealed class HeldLanguageService : ILanguageService
    {
        public List<string> Loaded { get; } = [];
        public bool Overlapped { get; private set; }
        public TaskCompletionSource FirstLoad { get; } = new();
        public TaskCompletionSource SecondLoadStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask ApplyLanguageAsync(string languageCode)
        {
            Loaded.Add(languageCode);
            if (Loaded.Count is 1)
            {
                return new ValueTask(FirstLoad.Task);
            }

            Overlapped = !FirstLoad.Task.IsCompleted;
            SecondLoadStarted.TrySetResult();
            return ValueTask.CompletedTask;
        }

        public IEnumerable<(string Code, string DisplayName)> GetAvailableLanguages() => [];
    }

    /// <summary>Notes what the record says each time the settings are applied.</summary>
    private sealed class RecordingThemeService : IThemeService
    {
        public List<string> Applied { get; } = [];
        public void ApplyTheme() => Applied.Add($"Theme {ThemeChoices.Of(Settings.Theme)}");
        public void ApplyColorTheme() => Applied.Add($"Color {Settings.Theme.ColorTheme}");
        public void ApplyBackdrop() => Applied.Add($"Backdrop {WindowBackdrops.Current}");
        public void SetBackground(int backgroundIndex) { }
    }

    private sealed class NoThemeService : IThemeService
    {
        public void ApplyTheme() { }
        public void ApplyColorTheme() { }
        public void ApplyBackdrop() { }
        public void SetBackground(int backgroundIndex) { }
    }

    /// <summary>Notes each language it is told to load.</summary>
    private sealed class RecordingLanguageService : ILanguageService
    {
        public List<string> Loaded { get; } = [];

        public ValueTask ApplyLanguageAsync(string languageCode)
        {
            Loaded.Add(languageCode);
            return ValueTask.CompletedTask;
        }

        public IEnumerable<(string Code, string DisplayName)> GetAvailableLanguages() => [];
    }

    private sealed class NoLanguageService : ILanguageService
    {
        public ValueTask ApplyLanguageAsync(string languageCode) => ValueTask.CompletedTask;
        public IEnumerable<(string Code, string DisplayName)> GetAvailableLanguages() => [];
    }

    private sealed class NoImageSettingsService : IImageSettingsService
    {
        public void ApplyScaling() { }
    }

    /// <summary>Notes whether the record says nearest neighbor each time the scaling is applied.</summary>
    private sealed class RecordingImageSettingsService : IImageSettingsService
    {
        public List<bool> Applied { get; } = [];
        public void ApplyScaling() => Applied.Add(Settings.ImageScaling.IsScalingSetToNearestNeighbor);
    }

    // A language where every text is its key and a suffix, so a test can tell which language a text is in.
    private static LanguageModel Language(string suffix)
    {
        var model = new LanguageModel();
        foreach (var property in typeof(LanguageModel).GetProperties())
        {
            if (property.PropertyType == typeof(string))
            {
                property.SetValue(model, $"{property.Name}-{suffix}");
            }
        }

        return model;
    }

    [Fact]
    public void LanguageChanges_SearchKeywords_AreInTheNewLanguage()
    {
        var previous = TranslationManager.Swap(Language("a"));
        try
        {
            var translation = new TranslationViewModel();
            using var vm = new SettingsViewModel(translation, NewSettings());
            vm.SearchQuery.Value = "ContinueWhereYouLeftOff-a";
            Assert.Equal(SettingKey.ApplicationStartup, Assert.Single(vm.Suggestions.Value).Key);

            TranslationManager.Swap(Language("b"));
            translation.UpdateLanguage();

            Assert.Empty(vm.Suggestions.Value);
            vm.SearchQuery.Value = "ContinueWhereYouLeftOff-b";
            Assert.Equal(SettingKey.ApplicationStartup, Assert.Single(vm.Suggestions.Value).Key);
        }
        finally
        {
            TranslationManager.Swap(previous);
        }
    }

    [Fact]
    public void SetSettingsOnPage_ASettingNotOnThePage_IsNotSuggested()
    {
        var previous = TranslationManager.Swap(Language("a"));
        try
        {
            using var vm = new SettingsViewModel(new TranslationViewModel(), NewSettings());
            vm.SetSettingsOnPage(new HashSet<SettingKey> { SettingKey.Theme },
                new HashSet<SettingsCategory> { SettingsCategory.Appearance });

            vm.SearchQuery.Value = "Theme-a";
            Assert.Equal(SettingKey.Theme, Assert.Single(vm.Suggestions.Value).Key);

            vm.SearchQuery.Value = "WindowBackdrop-a";
            Assert.Empty(vm.Suggestions.Value);
        }
        finally
        {
            TranslationManager.Swap(previous);
        }
    }

    [Fact]
    public void SetSettingsOnPage_ACategoryNotOnThePage_IsNotSuggested()
    {
        var previous = TranslationManager.Swap(Language("a"));
        try
        {
            using var vm = new SettingsViewModel(new TranslationViewModel(), NewSettings());
            vm.SearchQuery.Value = "FileAssociations-a";
            Assert.Contains(vm.Suggestions.Value, item => item.IsCategory);

            vm.SetSettingsOnPage(new HashSet<SettingKey>(), new HashSet<SettingsCategory>());

            Assert.Empty(vm.Suggestions.Value);
        }
        finally
        {
            TranslationManager.Swap(previous);
        }
    }

    [Fact]
    public void LanguageChanges_WithAQueryTyped_SuggestsInTheNewLanguage()
    {
        var previous = TranslationManager.Swap(Language("a"));
        try
        {
            var translation = new TranslationViewModel();
            using var vm = new SettingsViewModel(translation, NewSettings());
            vm.SearchQuery.Value = "OpenLastFile";
            Assert.NotEmpty(vm.Suggestions.Value);

            TranslationManager.Swap(Language("b"));
            translation.UpdateLanguage();

            Assert.Equal("OpenLastFile", vm.SearchQuery.Value);
            Assert.NotEmpty(vm.Suggestions.Value);
            Assert.All(vm.Suggestions.Value, item => Assert.EndsWith("-b", item.Name, StringComparison.Ordinal));
        }
        finally
        {
            TranslationManager.Swap(previous);
        }
    }

    [Fact]
    public void LanguageChanges_WithNoQuery_SuggestsNothing()
    {
        var previous = TranslationManager.Swap(Language("a"));
        try
        {
            var translation = new TranslationViewModel();
            using var vm = new SettingsViewModel(translation, NewSettings());

            TranslationManager.Swap(Language("b"));
            translation.UpdateLanguage();

            Assert.Empty(vm.Suggestions.Value);
            Assert.False(vm.IsSearchVisible.Value);
        }
        finally
        {
            TranslationManager.Swap(previous);
        }
    }

    [Fact]
    public void LanguageChanges_TextsAreMissing_DoesNotThrow()
    {
        var previous = TranslationManager.Swap(Language("a"));
        try
        {
            var translation = new TranslationViewModel();
            using var vm = new SettingsViewModel(translation, NewSettings());
            vm.SearchQuery.Value = "OpenLastFile";

            // A language file that has only the two texts UpdateLanguage cannot do without
            TranslationManager.Swap(new LanguageModel { File = "file", Files = "files" });
            var exception = Record.Exception(translation.UpdateLanguage);

            Assert.Null(exception);
            Assert.Empty(vm.Suggestions.Value);
        }
        finally
        {
            TranslationManager.Swap(previous);
        }
    }

    [Fact]
    public void LanguageChanges_AfterDispose_DoesNotRebuild()
    {
        var previous = TranslationManager.Swap(Language("a"));
        try
        {
            var translation = new TranslationViewModel();
            var vm = new SettingsViewModel(translation, NewSettings());
            vm.SearchQuery.Value = "OpenLastFile";
            var before = vm.Suggestions.Value;
            vm.Dispose();

            TranslationManager.Swap(Language("b"));
            translation.UpdateLanguage();

            Assert.Same(before, vm.Suggestions.Value);
        }
        finally
        {
            TranslationManager.Swap(previous);
        }
    }

    [Fact]
    public void LanguageChanges_DoubleClickBehavior_KeepsItsIndexAndItsSetting()
    {
        var previous = TranslationManager.Swap(Language("a"));
        try
        {
            Settings.UIProperties.DoubleClickBehavior = 2;
            var translation = new TranslationViewModel();
            var settings = NewSettings();
            using var vm = new SettingsViewModel(translation, settings);

            TranslationManager.Swap(Language("b"));
            translation.UpdateLanguage();

            Assert.Equal(2, settings.Extra!.MouseDoubleClickBehaviorIndex.Value);
            Assert.Equal(2, Settings.UIProperties.DoubleClickBehavior);
        }
        finally
        {
            TranslationManager.Swap(previous);
        }
    }
}
