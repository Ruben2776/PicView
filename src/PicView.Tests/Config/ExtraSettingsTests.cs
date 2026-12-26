using PicView.Core.ColorHandling;
using PicView.Core.Config;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Tests.Config;

/// <summary>
/// The settings only the Settings window changes, on <see cref="GlobalSettingsViewModel.Extra"/> (ADR-0058).
/// </summary>
[Collection("Sequential")]
public class ExtraSettingsTests
{
    private int _saves;

    public ExtraSettingsTests()
    {
        SetDefaults();
        // Turning on unrestricted panning turns these off, which would be two changes more
        Settings.Zoom.AvoidZoomingOut = false;
        Settings.Navigation.IsNavigatingByClicking = false;
    }

    private ValueTask<bool> CountingSave()
    {
        Interlocked.Increment(ref _saves);
        return ValueTask.FromResult(true);
    }

    private GlobalSettingsViewModel New() => StartedSettings.New(CountingSave);

    [Fact]
    public void Extra_BeforeInitializeExtraSettings_IsNull()
    {
        var settings = new GlobalSettingsViewModel(new CoalescedSave(CountingSave));
        settings.InitializeActionSettings();
        Assert.Null(settings.Extra);

        Assert.Same(settings.InitializeExtraSettings(), settings.InitializeExtraSettings());

        Assert.Same(settings.Extra, settings.InitializeExtraSettings());
        Assert.Equal(0, _saves);
    }

    public static TheoryData<string, Func<ExtraSettings, BindableReactiveProperty<bool>>, Func<bool>> Published => new()
    {
        { "PermanentDeletionDialog", e => e.IsShowingPermanentDeletionDialog,
            () => Settings.UIProperties.ShowPermanentDeletionConfirmation },
        { "RecycleDialog", e => e.IsShowingRecycleDialog, () => Settings.UIProperties.ShowRecycleConfirmation },
        { "RecyclingOnSave", e => e.IsRecyclingOnSave, () => Settings.UIProperties.RecycleOnSave },
        { "Panoramas", e => e.IsAutoRecognizingPanoramas, () => Settings.UIProperties.AutoRecognizePanorama },
        { "MotionPhotos", e => e.IsAutoPlayingMotionPhotos, () => Settings.UIProperties.AutoPlayMotionPhotos },
        { "ConfirmationOnEsc", e => e.IsShowingConfirmationOnEsc,
            () => Settings.UIProperties.ShowConfirmationOnEsc },
        { "EscLeavingFullscreen", e => e.IsEscLeavingFullscreen,
            () => Settings.WindowProperties.EscLeavesFullscreen },
        { "ResettingZoom", e => e.IsResettingZoomOnImageChange, () => Settings.Zoom.ResetZoomOnChange },
        { "ZoomAnimated", e => e.IsZoomAnimated, () => Settings.Zoom.IsZoomAnimated },
        { "ZoomPercentagePopup", e => e.IsShowingZoomPercentagePopup,
            () => Settings.Zoom.IsShowingZoomPercentagePopup },
        { "ZoomPreviewer", e => e.IsShowingZoomPreviewer, () => Settings.Zoom.IsShowingZoomPreviewer },
        { "NavigatingByClicking", e => e.IsNavigatingByClicking, () => Settings.Navigation.IsNavigatingByClicking },
        { "ArchiveStructure", e => e.IsRespectingArchiveStructure,
            () => Settings.Navigation.IsRespectingArchiveStructure },
        { "PanningUnrestricted", e => e.IsPanningUnrestricted, () => Settings.Zoom.IsPanningUnrestricted },
    };

    [Theory, MemberData(nameof(Published))]
    public void Setting_Changed_WritesTheRecordAndSavesOnce(string _,
        Func<ExtraSettings, BindableReactiveProperty<bool>> pick, Func<bool> stored)
    {
        var setting = pick(New().Extra!);
        var before = stored();
        Assert.Equal(before, setting.Value);

        setting.Value = !before;

        Assert.Equal(!before, stored());
        Assert.Equal(1, _saves);
    }

    [Fact]
    public void NavSpeed_Changed_WritesTheRecordAndSavesOnce()
    {
        var extra = New().Extra!;
        Assert.Equal(Settings.UIProperties.NavSpeed, extra.NavSpeed.Value);

        extra.NavSpeed.Value = 0.5;

        Assert.Equal(0.5, Settings.UIProperties.NavSpeed);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public void ZoomSpeed_Changed_WritesTheRecordAndSavesOnce()
    {
        var extra = New().Extra!;
        Assert.Equal(Settings.Zoom.ZoomSpeed, extra.ZoomSpeed.Value);

        extra.ZoomSpeed.Value = 0.75;

        Assert.Equal(0.75, Settings.Zoom.ZoomSpeed);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public void MouseDoubleClickBehaviorIndex_Changed_WritesTheRecordAndSavesOnce()
    {
        var extra = New().Extra!;
        Assert.Equal(Settings.UIProperties.DoubleClickBehavior, extra.MouseDoubleClickBehaviorIndex.Value);

        extra.MouseDoubleClickBehaviorIndex.Value = 3;

        Assert.Equal(3, Settings.UIProperties.DoubleClickBehavior);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public void DeletionIndex_Changed_WritesTheRecordAndSavesOnce()
    {
        Settings.Navigation.IsNavigatingBackwardsWhenDeleting = false;
        var extra = New().Extra!;
        Assert.Equal(0, extra.DeletionIndex.Value);

        extra.DeletionIndex.Value = 1;

        Assert.True(Settings.Navigation.IsNavigatingBackwardsWhenDeleting);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public void WindowSystemIndex_Changed_WritesTheRecordAndSavesOnce()
    {
        var extra = New().Extra!;
        Assert.Equal((int)LinuxWindowSystem.Automatic, extra.WindowSystemIndex.Value);

        extra.WindowSystemIndex.Value = (int)LinuxWindowSystem.X11;
        // As a drop-down without a selection gives
        extra.WindowSystemIndex.Value = -1;

        Assert.Equal(LinuxWindowSystem.X11, Settings.WindowProperties.WindowSystem);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public void ImageScalingIndex_Changed_WritesTheRecordAndSavesOnce()
    {
        Settings.ImageScaling.IsScalingSetToNearestNeighbor = false;
        var extra = New().Extra!;
        Assert.Equal(0, extra.ImageScalingIndex.Value);

        extra.ImageScalingIndex.Value = 1;

        Assert.True(Settings.ImageScaling.IsScalingSetToNearestNeighbor);
        Assert.Equal(1, _saves);
    }

    public static TheoryData<string, Func<ExtraSettings, BindableReactiveProperty<int>>, Func<int>> Indexes => new()
    {
        { "DoubleClick", e => e.MouseDoubleClickBehaviorIndex, () => Settings.UIProperties.DoubleClickBehavior },
        { "Deletion", e => e.DeletionIndex, () => Settings.Navigation.IsNavigatingBackwardsWhenDeleting ? 1 : 0 },
        { "StartUp", e => e.StartUpIndex, () => (int)Settings.StartUp.Behavior },
        { "Theme", e => e.ThemeIndex, () => (int)ThemeChoices.Of(Settings.Theme) },
        { "WindowBackdrop", e => e.WindowBackdropIndex, () => (int)WindowBackdrops.Current },
        { "ImageScaling", e => e.ImageScalingIndex,
            () => Settings.ImageScaling.IsScalingSetToNearestNeighbor ? 1 : 0 },
    };

    [Theory, MemberData(nameof(Indexes))]
    public void Index_NoSelection_StoresAndSavesNothing(string _,
        Func<ExtraSettings, BindableReactiveProperty<int>> pick, Func<int> stored)
    {
        Settings.Navigation.IsFileHistoryEnabled = true;
        var setting = pick(New().Extra!);
        var before = stored();

        setting.Value = -1;

        Assert.Equal(before, stored());
        Assert.Equal(0, _saves);
    }

    [Theory, MemberData(nameof(Indexes))]
    public void Index_ClearedAndPutBack_SavesNothing(string _,
        Func<ExtraSettings, BindableReactiveProperty<int>> pick, Func<int> stored)
    {
        Settings.Navigation.IsFileHistoryEnabled = true;
        var setting = pick(New().Extra!);
        var before = stored();

        setting.Value = -1;
        setting.Value = before;

        Assert.Equal(before, stored());
        Assert.Equal(0, _saves);
    }

    [Fact]
    public void Index_ChangedThenClearedAndTheFirstPutBack_SavesBothChanges()
    {
        Settings.Navigation.IsNavigatingBackwardsWhenDeleting = false;
        var extra = New().Extra!;

        extra.DeletionIndex.Value = 1;
        extra.DeletionIndex.Value = -1;
        extra.DeletionIndex.Value = 0;

        Assert.False(Settings.Navigation.IsNavigatingBackwardsWhenDeleting);
        Assert.Equal(2, _saves);
    }

    [Fact]
    public void ThemeIndex_ClearedAndPutBack_KeepsFollowingTheSystem()
    {
        Settings.Theme.UseSystemTheme = true;
        var extra = New().Extra!;
        var before = extra.ThemeIndex.Value;

        extra.ThemeIndex.Value = -1;
        extra.ThemeIndex.Value = before;

        Assert.True(Settings.Theme.UseSystemTheme);
    }

    // The glass theme shows a blur whatever is stored, so the stored flags cannot tell what was picked last
    [Fact]
    public void WindowBackdropIndex_ChangedAndBackInTheGlassTheme_StoresTheLastPick()
    {
        Settings.Theme.GlassTheme = true;
        var extra = New().Extra!;
        Assert.Equal((int)WindowBackdrop.Blur, extra.WindowBackdropIndex.Value);

        extra.WindowBackdropIndex.Value = (int)WindowBackdrop.None;
        extra.WindowBackdropIndex.Value = (int)WindowBackdrop.Blur;

        Assert.True(Settings.Theme.UseAcrylic);
        Assert.False(Settings.Theme.UseNoTransparency);
        Assert.Equal(2, _saves);
    }

    [Theory]
    [InlineData(ThemeChoice.Light, false, false)]
    [InlineData(ThemeChoice.Glass, true, true)]
    public void ThemeIndex_Set_WritesTheThemeAndStopsFollowingTheSystem(ThemeChoice choice, bool dark, bool glass)
    {
        Settings.Theme.Dark = true;
        Settings.Theme.GlassTheme = false;
        Settings.Theme.UseSystemTheme = true;
        var extra = New().Extra!;
        Assert.Equal((int)ThemeChoice.Dark, extra.ThemeIndex.Value);

        extra.ThemeIndex.Value = (int)choice;

        Assert.Equal(dark, Settings.Theme.Dark);
        Assert.Equal(glass, Settings.Theme.GlassTheme);
        Assert.False(Settings.Theme.UseSystemTheme);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public void ThemeIndex_LeavingGlassForDark_TurnsGlassOff()
    {
        Settings.Theme.Dark = false;
        Settings.Theme.GlassTheme = true;
        Settings.Theme.UseSystemTheme = true;
        var extra = New().Extra!;

        extra.ThemeIndex.Value = (int)ThemeChoice.Dark;

        Assert.True(Settings.Theme.Dark);
        Assert.False(Settings.Theme.GlassTheme);
        Assert.False(Settings.Theme.UseSystemTheme);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public void WindowBackdropIndex_None_WritesTheFlags()
    {
        var extra = New().Extra!;

        extra.WindowBackdropIndex.Value = (int)WindowBackdrop.None;

        Assert.True(Settings.Theme.UseNoTransparency);
        Assert.False(Settings.Theme.UseMica);
        Assert.False(Settings.Theme.UseAcrylic);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public void ColorThemeIndex_Set_StopsMatchingTheSystemAccent()
    {
        Settings.Theme.UseSystemAccent = true;
        var extra = New().Extra!;

        extra.ColorThemeIndex.Value = (int)ColorOptions.Pink;

        Assert.Equal((int)ColorOptions.Pink, Settings.Theme.ColorTheme);
        Assert.False(Settings.Theme.UseSystemAccent);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public void PickColorTheme_TheColorShown_StopsMatchingTheSystemAccentAndSavesOnce()
    {
        Settings.Theme.UseSystemAccent = true;
        var extra = New().Extra!;
        var shown = (ColorOptions)extra.ColorThemeIndex.Value;

        extra.PickColorTheme(shown);

        Assert.False(Settings.Theme.UseSystemAccent);
        Assert.Equal(1, _saves);

        extra.PickColorTheme(shown);

        Assert.Equal(1, _saves);
    }

    [Fact]
    public void UserLanguage_Set_WritesTheRecord()
    {
        Settings.UIProperties.UserLanguage = "en";
        var extra = New().Extra!;

        extra.UserLanguage.Value = "da";

        Assert.Equal("da", Settings.UIProperties.UserLanguage);
        Assert.Equal(1, _saves);
    }

    // The language drop-down does this while its page loads
    [Fact]
    public void UserLanguage_ClearedAndPutBack_StoresAndSavesNothing()
    {
        Settings.UIProperties.UserLanguage = "da";
        var extra = New().Extra!;

        extra.UserLanguage.Value = null!;
        extra.UserLanguage.Value = "da";

        Assert.Equal("da", Settings.UIProperties.UserLanguage);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public void StartUpIndex_HistoryOffAndOn_ShowsNoneThenTheStoredChoice_AndSavesOnlyTheHistory()
    {
        Settings.Navigation.IsFileHistoryEnabled = true;
        Settings.StartUp.Behavior = StartUpBehavior.ContinueSession;
        var settings = New();

        settings.IsFileHistoryEnabled.Value = false;
        Assert.Equal(0, settings.Extra!.StartUpIndex.Value);
        settings.IsFileHistoryEnabled.Value = true;

        Assert.Equal(2, settings.Extra!.StartUpIndex.Value);
        Assert.Equal(StartUpBehavior.ContinueSession, Settings.StartUp.Behavior);
        Assert.Equal(2, _saves);
    }

    [Fact]
    public void StartUpIndex_StoredContinueSession_IsKeptOnSubscribe()
    {
        Settings.Navigation.IsFileHistoryEnabled = true;
        Settings.StartUp.Behavior = StartUpBehavior.ContinueSession;

        var settings = New();

        Assert.Equal(2, settings.Extra!.StartUpIndex.Value);
        Assert.Equal(StartUpBehavior.ContinueSession, Settings.StartUp.Behavior);
    }

    [Fact]
    public void StartUpIndex_HistoryOff_ShowsNone_AndKeepsStoredBehavior()
    {
        Settings.Navigation.IsFileHistoryEnabled = true;
        Settings.StartUp.Behavior = StartUpBehavior.ContinueSession;
        var settings = New();

        settings.IsFileHistoryEnabled.Value = false;

        Assert.Equal(0, settings.Extra!.StartUpIndex.Value);
        Assert.Equal(StartUpBehavior.ContinueSession, Settings.StartUp.Behavior);
    }

    [Fact]
    public void StartUpIndex_HistoryOff_ChangeWritesNothing()
    {
        Settings.Navigation.IsFileHistoryEnabled = true;
        Settings.StartUp.Behavior = StartUpBehavior.OpenLastFile;
        var settings = New();
        settings.IsFileHistoryEnabled.Value = false;

        settings.Extra!.StartUpIndex.Value = 2;

        Assert.Equal(StartUpBehavior.OpenLastFile, Settings.StartUp.Behavior);
    }

    [Fact]
    public void StartUpIndex_HistoryBackOn_ShowsStoredBehavior()
    {
        Settings.Navigation.IsFileHistoryEnabled = true;
        Settings.StartUp.Behavior = StartUpBehavior.ContinueSession;
        var settings = New();
        settings.IsFileHistoryEnabled.Value = false;

        settings.IsFileHistoryEnabled.Value = true;

        Assert.Equal(2, settings.Extra!.StartUpIndex.Value);
        Assert.Equal(StartUpBehavior.ContinueSession, Settings.StartUp.Behavior);
    }

    [Fact]
    public void StartUpIndex_Set2_WritesContinueSession()
    {
        Settings.Navigation.IsFileHistoryEnabled = true;
        Settings.StartUp.Behavior = StartUpBehavior.None;
        var settings = New();

        settings.Extra!.StartUpIndex.Value = 2;

        Assert.Equal(StartUpBehavior.ContinueSession, Settings.StartUp.Behavior);
    }

    [Fact]
    public void StartUpIndex_SetMinus1_WritesNothing()
    {
        Settings.Navigation.IsFileHistoryEnabled = true;
        Settings.StartUp.Behavior = StartUpBehavior.OpenLastFile;
        var settings = New();

        settings.Extra!.StartUpIndex.Value = -1;

        Assert.Equal(StartUpBehavior.OpenLastFile, Settings.StartUp.Behavior);
    }

    [Fact]
    public void IsPanningUnrestricted_TurnedOn_WritesItAndTurnsOffClickNavigationAndAvoidZoomingOut()
    {
        Settings.Navigation.IsNavigatingByClicking = true;
        Settings.Zoom.AvoidZoomingOut = true;
        var settings = New();
        settings.Extra!.IsNavigatingByClicking.Value = true;
        settings.IsAvoidingZoomingOut.Value = true;

        settings.Extra!.IsPanningUnrestricted.Value = true;

        Assert.True(Settings.Zoom.IsPanningUnrestricted);
        Assert.False(settings.Extra!.IsNavigatingByClicking.Value);
        Assert.False(settings.IsAvoidingZoomingOut.Value);
        Assert.False(Settings.Navigation.IsNavigatingByClicking);
        Assert.False(Settings.Zoom.AvoidZoomingOut);
    }

    // PicView can be ended between two saves, which leaves the first one's file
    [Fact]
    public void IsPanningUnrestricted_TurnedOn_NoSaveHoldsItWithASettingItConflictsWith()
    {
        Settings.Navigation.IsNavigatingByClicking = true;
        Settings.Zoom.AvoidZoomingOut = true;
        var saved = new List<(bool Panning, bool Clicking, bool AvoidingZoomingOut)>();
        var settings = StartedSettings.New(() =>
        {
            saved.Add((Settings.Zoom.IsPanningUnrestricted, Settings.Navigation.IsNavigatingByClicking,
                Settings.Zoom.AvoidZoomingOut));
            return ValueTask.FromResult(true);
        });

        settings.Extra!.IsPanningUnrestricted.Value = true;

        Assert.DoesNotContain(saved, x => x.Panning && (x.Clicking || x.AvoidingZoomingOut));
        Assert.Equal((true, false, false), saved[^1]);
    }

    [Fact]
    public void IsPanningUnrestricted_TurnedOff_LeavesTheOtherTwoAsTheyAre()
    {
        var settings = New();
        settings.Extra!.IsPanningUnrestricted.Value = true;
        settings.IsAvoidingZoomingOut.Value = true;
        Settings.Zoom.AvoidZoomingOut = true;

        settings.Extra!.IsPanningUnrestricted.Value = false;

        Assert.False(Settings.Zoom.IsPanningUnrestricted);
        Assert.True(settings.IsAvoidingZoomingOut.Value);
        Assert.True(Settings.Zoom.AvoidZoomingOut);
    }
}
