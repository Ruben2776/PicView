using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using PicView.Avalonia.Services;
using PicView.Avalonia.Views.Main;
using PicView.Core.ColorHandling;
using PicView.Core.Config;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ViewModels;

namespace PicView.Tests.Views;

/// <summary>
/// Opening the Settings window shows the settings record and changes none of it (ADR-0058).
/// </summary>
[Collection("Sequential")]
public class SettingsOpeningTests : IDisposable
{
    private readonly object? _previousDataContext = Application.Current?.DataContext;
    private readonly ThemeVariant? _previousTheme = Application.Current?.RequestedThemeVariant;
    private int _saves;

    public SettingsOpeningTests()
    {
        SetDefaults();
        Assert.True(TranslationManager.LoadLanguage("en"));
    }

    public void Dispose()
    {
        if (Application.Current is not { } application)
        {
            return;
        }

        application.DataContext = _previousDataContext;
        application.RequestedThemeVariant = _previousTheme;
    }

    // The bindables read the record as they are made, so a test sets its values before this
    private CoreViewModel CreateCore()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), saveSettings: () =>
        {
            _saves++;
            return ValueTask.FromResult(true);
        });
        var main = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        core.MainWindows.MainWindows.Add(main);
        core.MainWindows.ActiveWindow.Value = main;
        core.GallerySettings.Start();
        core.SettingsViewModel = new SettingsViewModel(core.Translation, core.AppSettings.Activate());
        core.SettingsViewModel.Initialize(new ThemeService(core.MainWindows), new LanguageService(),
            new ImageSettingsService(core.MainWindows));
        // The language service finds the core view model here
        Application.Current!.DataContext = core;
        return core;
    }

    private static void OpenAndClose(CoreViewModel core)
    {
        var window = new Window { Width = 1000, Height = 700, Content = new SettingsView { DataContext = core } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    private static string Record() => JsonSerializer.Serialize(Settings, SettingsGenerationContext.Default.AppSettings);

    [AvaloniaFact]
    public void OpenAndClose_EverySettingOffItsDefault_ChangesAndSavesNothing()
    {
        var ui = Settings.UIProperties;
        var zoom = Settings.Zoom;
        ui.ShowPermanentDeletionConfirmation = !ui.ShowPermanentDeletionConfirmation;
        ui.ShowRecycleConfirmation = !ui.ShowRecycleConfirmation;
        ui.RecycleOnSave = !ui.RecycleOnSave;
        ui.AutoRecognizePanorama = !ui.AutoRecognizePanorama;
        ui.AutoPlayMotionPhotos = !ui.AutoPlayMotionPhotos;
        ui.ShowConfirmationOnEsc = !ui.ShowConfirmationOnEsc;
        Settings.WindowProperties.EscLeavesFullscreen = !Settings.WindowProperties.EscLeavesFullscreen;
        zoom.ResetZoomOnChange = !zoom.ResetZoomOnChange;
        zoom.AvoidZoomingOut = !zoom.AvoidZoomingOut;
        zoom.IsZoomAnimated = !zoom.IsZoomAnimated;
        zoom.IsShowingZoomPercentagePopup = !zoom.IsShowingZoomPercentagePopup;
        zoom.IsShowingZoomPreviewer = !zoom.IsShowingZoomPreviewer;
        Settings.Navigation.IsNavigatingByClicking = !Settings.Navigation.IsNavigatingByClicking;
        Settings.Navigation.IsRespectingArchiveStructure = !Settings.Navigation.IsRespectingArchiveStructure;
        Settings.Navigation.IsNavigatingBackwardsWhenDeleting = !Settings.Navigation.IsNavigatingBackwardsWhenDeleting;
        ui.NavSpeed = 0.33;
        zoom.ZoomSpeed = 0.77;
        ui.DoubleClickBehavior = 3;
        Settings.StartUp.Behavior = StartUpBehavior.ContinueSession;
        ThemeChoices.Write(Settings.Theme, ThemeChoice.Light);
        WindowBackdrops.Write(Settings.Theme, WindowBackdrop.Transparent);
        Settings.Theme.ColorTheme = (int)ColorOptions.Purple;
        Settings.ImageScaling.IsScalingSetToNearestNeighbor = true;
        ui.UserLanguage = "da";
        var before = Record();

        OpenAndClose(CreateCore());

        Assert.Equal(before, Record());
        Assert.Equal(0, _saves);
    }

    // The drop-down has no item for it, so it has no selection
    [AvaloniaFact]
    public void Open_StoredLanguageNotOffered_KeepsIt()
    {
        Settings.UIProperties.UserLanguage = "en-US";
        var before = Record();

        OpenAndClose(CreateCore());

        Assert.Equal(before, Record());
        Assert.Equal(0, _saves);
    }

    // Review Focus 5
    [AvaloniaFact]
    public void Open_SpeedPastItsSlider_StoresTheLimitOnce()
    {
        Settings.UIProperties.NavSpeed = 0.95;
        var limited = Record();
        Settings.UIProperties.NavSpeed = 3;
        var core = CreateCore();

        OpenAndClose(core);

        Assert.Equal(limited, Record());
        Assert.Equal(1, _saves);

        OpenAndClose(core);

        Assert.Equal(limited, Record());
        Assert.Equal(1, _saves);
    }
}
