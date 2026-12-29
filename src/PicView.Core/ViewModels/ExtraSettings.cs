using PicView.Core.ColorHandling;
using PicView.Core.Config;
using PicView.Core.DebugTools;
using R3;

namespace PicView.Core.ViewModels;

/// <summary>
/// The App Settings only the Settings window changes (ADR-0058). Each starts at its stored value and is the one writer
/// of it, followed by one coalesced save. No Action writes them, so their controls bind two-way. Made by
/// <see cref="GlobalSettingsViewModel.InitializeExtraSettings"/>.
/// </summary>
public sealed class ExtraSettings
{
    private readonly CoalescedSave _save;

    public BindableReactiveProperty<double> NavSpeed { get; } = new(Settings.UIProperties.NavSpeed);

    public BindableReactiveProperty<double> ZoomSpeed { get; } = new(Settings.Zoom.ZoomSpeed);

    public BindableReactiveProperty<bool> IsShowingPermanentDeletionDialog { get; } =
        new(Settings.UIProperties.ShowPermanentDeletionConfirmation);

    public BindableReactiveProperty<bool> IsShowingRecycleDialog { get; } =
        new(Settings.UIProperties.ShowRecycleConfirmation);

    public BindableReactiveProperty<bool> IsRecyclingOnSave { get; } = new(Settings.UIProperties.RecycleOnSave);

    public BindableReactiveProperty<bool> IsAutoRecognizingPanoramas { get; } =
        new(Settings.UIProperties.AutoRecognizePanorama);

    public BindableReactiveProperty<bool> IsAutoPlayingMotionPhotos { get; } =
        new(Settings.UIProperties.AutoPlayMotionPhotos);

    public BindableReactiveProperty<bool> IsShowingConfirmationOnEsc { get; } =
        new(Settings.UIProperties.ShowConfirmationOnEsc);

    public BindableReactiveProperty<bool> IsEscLeavingFullscreen { get; } =
        new(Settings.WindowProperties.EscLeavesFullscreen);

    public BindableReactiveProperty<bool> IsResettingZoomOnImageChange { get; } = new(Settings.Zoom.ResetZoomOnChange);

    public BindableReactiveProperty<bool> IsZoomAnimated { get; } = new(Settings.Zoom.IsZoomAnimated);

    public BindableReactiveProperty<bool> IsShowingZoomPercentagePopup { get; } =
        new(Settings.Zoom.IsShowingZoomPercentagePopup);

    public BindableReactiveProperty<bool> IsShowingZoomPreviewer { get; } = new(Settings.Zoom.IsShowingZoomPreviewer);

    public BindableReactiveProperty<bool> IsNavigatingByClicking { get; } =
        new(Settings.Navigation.IsNavigatingByClicking);

    public BindableReactiveProperty<bool> IsRespectingArchiveStructure { get; } =
        new(Settings.Navigation.IsRespectingArchiveStructure);

    public BindableReactiveProperty<bool> IsPanningUnrestricted { get; } = new(Settings.Zoom.IsPanningUnrestricted);

    public BindableReactiveProperty<int> MouseDoubleClickBehaviorIndex { get; } =
        new(Settings.UIProperties.DoubleClickBehavior);

    /// <summary>Which way to navigate after deleting a file: 1 is backwards, 0 is forwards.</summary>
    public BindableReactiveProperty<int> DeletionIndex { get; } =
        new(Settings.Navigation.IsNavigatingBackwardsWhenDeleting ? 1 : 0);

    /// <summary>
    /// The start-up choice, the index of <see cref="StartUpBehavior"/>. It shows <see cref="StartUpBehavior.None"/> while
    /// file history is off, without touching the stored behavior.
    /// </summary>
    public BindableReactiveProperty<int> StartUpIndex { get; }

    /// <summary>The theme, the index of <see cref="ThemeChoice"/>.</summary>
    public BindableReactiveProperty<int> ThemeIndex { get; } = new((int)ThemeChoices.Of(Settings.Theme));

    /// <summary>The window backdrop, the index of <see cref="WindowBackdrop"/>.</summary>
    public BindableReactiveProperty<int> WindowBackdropIndex { get; } = new((int)WindowBackdrops.Current);

    /// <summary>
    /// The color theme, the index of <see cref="ColorOptions"/>. Changing it stops matching the system accent.
    /// </summary>
    public BindableReactiveProperty<int> ColorThemeIndex { get; } = new(Settings.Theme.ColorTheme);

    /// <summary>How an image is scaled: 1 is nearest neighbor, 0 is high quality.</summary>
    public BindableReactiveProperty<int> ImageScalingIndex { get; } =
        new(Settings.ImageScaling.IsScalingSetToNearestNeighbor ? 1 : 0);

    /// <summary>The window system PicView starts with on Linux, the index of <see cref="LinuxWindowSystem"/>.</summary>
    public BindableReactiveProperty<int> WindowSystemIndex { get; } = new((int)Settings.WindowProperties.WindowSystem);

    /// <summary>The code of the language.</summary>
    public BindableReactiveProperty<string> UserLanguage { get; } =
        new(Settings.UIProperties.UserLanguage, StringComparer.OrdinalIgnoreCase);

    internal ExtraSettings(BindableReactiveProperty<bool> isFileHistoryEnabled,
        BindableReactiveProperty<bool> isAvoidingZoomingOut, CoalescedSave save)
    {
        _save = save;
        StartUpIndex = new BindableReactiveProperty<int>(StartUpIndexFor(isFileHistoryEnabled.Value));

        save.WriteThrough(NavSpeed, value => Settings.UIProperties.NavSpeed = value);
        save.WriteThrough(ZoomSpeed, value => Settings.Zoom.ZoomSpeed = value);
        save.WriteThrough(IsShowingPermanentDeletionDialog,
            value => Settings.UIProperties.ShowPermanentDeletionConfirmation = value);
        save.WriteThrough(IsShowingRecycleDialog, value => Settings.UIProperties.ShowRecycleConfirmation = value);
        save.WriteThrough(IsRecyclingOnSave, value => Settings.UIProperties.RecycleOnSave = value);
        save.WriteThrough(IsAutoRecognizingPanoramas, value => Settings.UIProperties.AutoRecognizePanorama = value);
        save.WriteThrough(IsAutoPlayingMotionPhotos, value => Settings.UIProperties.AutoPlayMotionPhotos = value);
        save.WriteThrough(IsShowingConfirmationOnEsc, value => Settings.UIProperties.ShowConfirmationOnEsc = value);
        save.WriteThrough(IsEscLeavingFullscreen, value => Settings.WindowProperties.EscLeavesFullscreen = value);
        save.WriteThrough(IsResettingZoomOnImageChange, value => Settings.Zoom.ResetZoomOnChange = value);
        save.WriteThrough(IsZoomAnimated, value => Settings.Zoom.IsZoomAnimated = value);
        save.WriteThrough(IsShowingZoomPercentagePopup, value => Settings.Zoom.IsShowingZoomPercentagePopup = value);
        save.WriteThrough(IsShowingZoomPreviewer, value => Settings.Zoom.IsShowingZoomPreviewer = value);
        save.WriteThrough(IsNavigatingByClicking, value => Settings.Navigation.IsNavigatingByClicking = value);
        save.WriteThrough(IsRespectingArchiveStructure,
            value => Settings.Navigation.IsRespectingArchiveStructure = value);
        // Unrestricted panning takes the left press and zooming out of the way, so it turns off what would conflict.
        // It is written after them, so no save made in between holds it together with one of them
        save.WriteThrough(IsPanningUnrestricted, value =>
        {
            if (value)
            {
                IsNavigatingByClicking.Value = false;
                isAvoidingZoomingOut.Value = false;
            }

            Settings.Zoom.IsPanningUnrestricted = value;
        });
        save.WriteChoiceThrough(MouseDoubleClickBehaviorIndex,
            value => Settings.UIProperties.DoubleClickBehavior = value,
            static value => value is >= 0 and <= 3);
        save.WriteChoiceThrough(DeletionIndex,
            value => Settings.Navigation.IsNavigatingBackwardsWhenDeleting = value == 1,
            static value => value is 0 or 1);
        save.WriteChoiceThrough(ThemeIndex,
            value => ThemeChoices.Write(Settings.Theme, (ThemeChoice)value),
            static value => Enum.IsDefined((ThemeChoice)value));
        save.WriteChoiceThrough(WindowBackdropIndex,
            value => WindowBackdrops.Write(Settings.Theme, (WindowBackdrop)value),
            static value => Enum.IsDefined((WindowBackdrop)value));
        save.WriteChoiceThrough(WindowSystemIndex,
            value => Settings.WindowProperties.WindowSystem = (LinuxWindowSystem)value,
            static value => Enum.IsDefined((LinuxWindowSystem)value));
        // A color picked by hand is kept, not matched to the system accent again on the next start
        save.WriteThrough(ColorThemeIndex, value =>
        {
            Settings.Theme.ColorTheme = value;
            Settings.Theme.UseSystemAccent = false;
        });
        save.WriteChoiceThrough(ImageScalingIndex,
            value => Settings.ImageScaling.IsScalingSetToNearestNeighbor = value == 1,
            static value => value is 0 or 1);
        // The drop-down clears the language and puts it back while its page loads, which changes nothing
        save.WriteThrough(UserLanguage,
            value => Settings.UIProperties.UserLanguage = value,
            static value => !string.IsNullOrEmpty(value) &&
                            !string.Equals(value, Settings.UIProperties.UserLanguage,
                                StringComparison.OrdinalIgnoreCase));
        // History off shows None and stores nothing, so a stored choice survives until history is back on. An index
        // with no behavior, as -1 when the combobox has no selection, stores nothing either
        save.WriteThrough(StartUpIndex,
            value => Settings.StartUp.Behavior = (StartUpBehavior)value,
            value => isFileHistoryEnabled.Value && value != (int)Settings.StartUp.Behavior &&
                     Enum.IsDefined((StartUpBehavior)value));

        // Followed after the write-through subscribes (ADR-0020)
        isFileHistoryEnabled.Subscribe(this,
            static (isEnabled, self) => self.StartUpIndex.Value = StartUpIndexFor(isEnabled),
            DebugHelper.LogError<ExtraSettings>(nameof(ExtraSettings), nameof(StartUpIndex)));
    }

    /// <summary>
    /// Picks a color theme by hand. Picking the one already shown keeps it too, from then on.
    /// </summary>
    public void PickColorTheme(ColorOptions color)
    {
        var index = (int)color;
        if (ColorThemeIndex.Value != index)
        {
            ColorThemeIndex.Value = index;
            return;
        }

        // A bindable given the value it has tells nobody, so this is not left to the write-through
        if (!Settings.Theme.UseSystemAccent)
        {
            return;
        }

        Settings.Theme.UseSystemAccent = false;
        _save.Soon();
    }

    private static int StartUpIndexFor(bool isFileHistoryEnabled) =>
        isFileHistoryEnabled ? (int)Settings.StartUp.Behavior : (int)StartUpBehavior.None;
}
