using PicView.Core.Config;
using PicView.Core.DebugTools;
using PicView.Core.Gallery;
using PicView.Core.Localization;
using R3;

namespace PicView.Core.ViewModels;

/// <summary>
/// The five toggled settings and the Opening Mode publish their changes (ADR-0020): each is a bindable over its stored value, and the
/// write-through here is the one writer of that stored value, followed by one coalesced save. The constructor
/// subscribes nothing: the write-throughs start in two groups, <see cref="InitializeActionSettings"/> and
/// <see cref="InitializeExtraSettings"/>, so a change before them writes and saves nothing. It is made only through
/// <see cref="GlobalSettingsAccess.Activate"/>, after the first image has rendered (ADR-0057), never at App Start.
/// </summary>
public class GlobalSettingsViewModel
{
    private readonly Lock _initializeLock = new();
    private bool _isActionSettingsInitialized;
    private bool _isExtraSettingsInitialized;
    private readonly CoalescedSave _coalescedSave;

    public BindableReactiveProperty<bool> IsIncludingSubdirectories { get; }

    /// <summary>
    /// Whether a folder is listed in the order the platform's file manager shows it in (ADR-0050).
    /// </summary>
    public BindableReactiveProperty<bool> IsFollowingSystemSorting { get; }

    /// <summary>
    /// Whether the platform has a file manager PicView asks, as Windows and macOS do; the item is hidden where it
    /// has none. Set once, with the services every tab shares, before a window binds to it.
    /// </summary>
    public bool CanFollowSystemSorting { get; internal set; }

    public BindableReactiveProperty<bool> IsFileHistoryEnabled { get; }

    public BindableReactiveProperty<bool> IsShowingFullPathInTitleBar { get; }

    public BindableReactiveProperty<bool> IsShowingTaskbarProgress { get; }

    /// <summary>
    /// The index of the <see cref="OpeningMode"/> (new window, same window, new tab), in the order of the enum.
    /// </summary>
    public BindableReactiveProperty<int> OpeningModeIndex { get; }

    /// <summary>
    /// Whether the alt buttons and the hover bar fade in on hover; a hover bar that cannot fade in takes no clicks (ADR-0021).
    /// </summary>
    public BindableReactiveProperty<bool> ShowFadeButtons { get; }

    public BindableReactiveProperty<bool> ShowCropWindow =>
        field ??= new BindableReactiveProperty<bool>(Settings.UIProperties.ShowCropWindow);

    public BindableReactiveProperty<bool> ShowSizePreview =>
        field ??= new BindableReactiveProperty<bool>(Settings.UIProperties.ShowSizePreview);

    public BindableReactiveProperty<bool> HideSizePreviewWhenWindowIsOpen =>
        field ??= new BindableReactiveProperty<bool>(Settings.UIProperties.HideSizePreviewWhenWindowIsOpen);

    /// <summary>Whether the gallery opens, closes and changes mode at once, without its tween.</summary>
    public BindableReactiveProperty<bool> IsGalleryAnimationDisabled =>
        field ??= new BindableReactiveProperty<bool>(Settings.Animation!.DisableGalleryAnimation);

    /// <summary>Whether copying skips the dark flash over the image.</summary>
    public BindableReactiveProperty<bool> IsCopyAnimationDisabled =>
        field ??= new BindableReactiveProperty<bool>(Settings.Animation!.DisableCopyAnimation);

    /// <summary>Whether the hover bar, click arrows, gallery icon and alt buttons show and hide without fading.</summary>
    public BindableReactiveProperty<bool> IsFadeAnimationDisabled =>
        field ??= new BindableReactiveProperty<bool>(Settings.Animation!.DisableFadeAnimation);

    /// <summary>Whether pop-up dialogs, the drop-down menu and tooltips show and hide without animating.</summary>
    public BindableReactiveProperty<bool> IsMenuAnimationDisabled =>
        field ??= new BindableReactiveProperty<bool>(Settings.Animation!.DisableMenuAnimation);

    /// <summary>
    /// The Screen Margin: the total gap AutoFit keeps free around the window; every Fit reads it.
    /// </summary>
    public BindableReactiveProperty<double> WindowMargin { get; }

    /// <summary>
    /// Whether every viewer shows its Side-by-Side pair right to left: the first image on the right.
    /// </summary>
    public BindableReactiveProperty<bool> IsSideBySideRightToLeft { get; }

    /// <summary>
    /// How every main window's titlebar looks; each window swaps its titlebar when it changes.
    /// </summary>
    public BindableReactiveProperty<TitlebarStyle> TitlebarStyle { get; }

    /// <summary>Whether <see cref="TitlebarStyle"/> is <see cref="Config.TitlebarStyle.Simple"/>.</summary>
    public IReadOnlyBindableReactiveProperty<bool> IsSimpleTitlebar { get; }

    /// <summary>
    /// The margin a negative stored Screen Margin is replaced with, as the first window does before it is sized.
    /// </summary>
    public const double NegativeMarginReplacement = 45;

    private readonly BindableReactiveProperty<string?> _fileHistoryText = new();

    public IReadOnlyBindableReactiveProperty<string?> FileHistoryText => _fileHistoryText;

    public BindableReactiveProperty<int> GalleryMouseWheelBehavior { get; } = new((int)Settings.Gallery.GalleryMouseWheelBehavior);

    /// <summary>
    /// Whether scrolling may change the image. Off, scrolling only zooms, so a touchpad does not change the image by
    /// accident, and sliders ignore it too. Stored the other way round, as whether a touchpad is in use, so existing
    /// settings files keep their meaning.
    /// </summary>
    public BindableReactiveProperty<bool> IsScrollChangingImages { get; } = new(!Settings.Zoom.IsUsingTouchPad);

    // Set by hand, not through a converter (macOS NativeMenu cannot bind a converted radio state)
    public BindableReactiveProperty<bool> IsConfigAuto { get; } = new(false);

    public BindableReactiveProperty<bool> IsConfigPortable { get; } = new(false);

    public BindableReactiveProperty<bool> IsConfigRoaming { get; } = new(false);

    /// <summary>macOS always uses the roaming folder, so the mode items are hidden there.</summary>
    public bool CanChooseConfigLocation { get; } = !OperatingSystem.IsMacOS();

    /// <summary>
    /// Checks exactly one of the three mode flags, and re-announces all three, so a radio the user clicked
    /// snaps back even when the stored mode did not change.
    /// </summary>
    public void SyncConfigLocation(ConfigLocation mode)
    {
        IsConfigAuto.Value = mode == ConfigLocation.Auto;
        IsConfigPortable.Value = mode == ConfigLocation.Portable;
        IsConfigRoaming.Value = mode == ConfigLocation.Roaming;
        IsConfigAuto.ForceNotify();
        IsConfigPortable.ForceNotify();
        IsConfigRoaming.ForceNotify();
    }

    /// <summary>The save loop in flight, completed when idle. For tests.</summary>
    internal Task Saving => _coalescedSave.Saving;

    /// <param name="save">Saves the settings; null means <see cref="SettingsManager.SaveSettingsAsync"/>.</param>
    public GlobalSettingsViewModel(Func<ValueTask<bool>>? save = null)
    {
        _coalescedSave = new CoalescedSave(save ?? SaveSettingsAsync, nameof(GlobalSettingsViewModel));

        IsIncludingSubdirectories = new BindableReactiveProperty<bool>(Settings.Sorting.IncludeSubDirectories);
        IsFollowingSystemSorting = new BindableReactiveProperty<bool>(Settings.Sorting.FollowSystemSorting);
        IsFileHistoryEnabled = new BindableReactiveProperty<bool>(Settings.Navigation.IsFileHistoryEnabled);
        IsShowingFullPathInTitleBar = new BindableReactiveProperty<bool>(Settings.UIProperties.ShowFullPathInTitleBar);
        IsShowingTaskbarProgress = new BindableReactiveProperty<bool>(Settings.UIProperties.IsTaskbarProgressEnabled);
        OpeningModeIndex = new BindableReactiveProperty<int>((int)Settings.UIProperties.OpeningMode);
        ShowFadeButtons = new BindableReactiveProperty<bool>(Settings.UIProperties.ShowAltInterfaceButtons);
        IsSideBySideRightToLeft = new BindableReactiveProperty<bool>(Settings.ImageScaling.IsSideBySideRightToLeft);
        TitlebarStyle = new BindableReactiveProperty<TitlebarStyle>(Settings.UIProperties.TitlebarStyle);
        IsSimpleTitlebar = TitlebarStyle.Select(static style => style == Config.TitlebarStyle.Simple)
            .ToReadOnlyBindableReactiveProperty();
        // Built before the first window rewrites a negative stored margin, so it gives the same margin that window does
        WindowMargin = new BindableReactiveProperty<double>(Settings.WindowProperties.Margin < 0 ? NegativeMarginReplacement : Settings.WindowProperties.Margin);

        SyncConfigLocation(Settings.StartUp.ConfigLocation);
    }

    /// <summary>
    /// Starts the write-throughs of the five settings the Actions toggle and of the Opening Mode. Idempotent and safe from any thread;
    /// a concurrent caller returns only after the subscriptions exist.
    /// </summary>
    public void InitializeActionSettings()
    {
        lock (_initializeLock)
        {
            if (_isActionSettingsInitialized)
            {
                return;
            }

            Follow(IsIncludingSubdirectories, value => Settings.Sorting.IncludeSubDirectories = value);
            Follow(IsFollowingSystemSorting, value => Settings.Sorting.FollowSystemSorting = value);
            Follow(IsFileHistoryEnabled, value => Settings.Navigation.IsFileHistoryEnabled = value, rephrases: true);
            Follow(IsShowingFullPathInTitleBar, value => Settings.UIProperties.ShowFullPathInTitleBar = value);
            Follow(IsShowingTaskbarProgress, value => Settings.UIProperties.IsTaskbarProgressEnabled = value);
            Follow(OpeningModeIndex, value =>
            {
                if (Enum.IsDefined((OpeningMode)value))
                {
                    Settings.UIProperties.OpeningMode = (OpeningMode)value;
                }
            });
            _isActionSettingsInitialized = true;
        }
    }

    /// <summary>
    /// Rewrites the File History menu text whenever the language changes.
    /// </summary>
    public void FollowLanguage(Observable<Unit> languageChanged)
    {
        languageChanged.Subscribe(this, static (_, self) => self.Rephrase(),
            DebugHelper.LogError<GlobalSettingsViewModel>(nameof(GlobalSettingsViewModel), nameof(FollowLanguage)));
    }

    /// <summary>
    /// Writes the File History menu text from the current language and the setting it follows.
    /// </summary>
    public void Rephrase()
    {
        var t = TranslationManager.Translation;
        _fileHistoryText.Value = IsFileHistoryEnabled.Value ? t.FileHistoryEnabled : t.FileHistoryDisabled;
    }

    /// <summary>
    /// Starts the write-throughs used by Settings, Keybindings, Crop and Animations. Idempotent and
    /// safe from any thread; a concurrent caller returns only after the subscriptions exist.
    /// </summary>
    public void InitializeExtraSettings()
    {
        lock (_initializeLock)
        {
            if (_isExtraSettingsInitialized)
            {
                return;
            }

            Follow(ShowFadeButtons, value => Settings.UIProperties.ShowAltInterfaceButtons = value);
            Follow(ShowCropWindow, value => Settings.UIProperties.ShowCropWindow = value);
            Follow(ShowSizePreview, value => Settings.UIProperties.ShowSizePreview = value);
            Follow(HideSizePreviewWhenWindowIsOpen, value => Settings.UIProperties.HideSizePreviewWhenWindowIsOpen = value);
            Follow(IsGalleryAnimationDisabled, value => Settings.Animation!.DisableGalleryAnimation = value);
            Follow(IsCopyAnimationDisabled, value => Settings.Animation!.DisableCopyAnimation = value);
            Follow(IsFadeAnimationDisabled, value => Settings.Animation!.DisableFadeAnimation = value);
            Follow(IsMenuAnimationDisabled, value => Settings.Animation!.DisableMenuAnimation = value);
            Follow(WindowMargin, value => Settings.WindowProperties.Margin = value);
            Follow(IsSideBySideRightToLeft, value => Settings.ImageScaling.IsSideBySideRightToLeft = value);
            // Through Follow like the others, so a change is saved; an index outside the enum falls back to Scroll
            Follow(GalleryMouseWheelBehavior, value => Settings.Gallery.GalleryMouseWheelBehavior =
                Enum.IsDefined((GalleryMouseWheel)value) ? (GalleryMouseWheel)value : GalleryMouseWheel.Scroll);
            Follow(IsScrollChangingImages, value => Settings.Zoom.IsUsingTouchPad = !value);
            Follow(TitlebarStyle, value => Settings.UIProperties.TitlebarStyle = value);
            _isExtraSettingsInitialized = true;
        }
    }

    private void Follow<T>(BindableReactiveProperty<T> setting, Action<T> write, bool rephrases = false)
    {
        setting.Skip(1).Subscribe((Self: this, Write: write, Rephrases: rephrases), static (value, state) =>
        {
            state.Write(value);
            if (state.Rephrases)
            {
                state.Self.Rephrase();
            }
            state.Self.SaveSoon();
        }, DebugHelper.LogError<(GlobalSettingsViewModel Self, Action<T> Write, bool Rephrases)>(
            nameof(GlobalSettingsViewModel), nameof(Follow)));
    }

    internal void SaveSoon() => _coalescedSave.Soon();
}
