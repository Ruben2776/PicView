using PicView.Core.Availability;
using PicView.Core.Config;
using PicView.Core.IPlatform;
using PicView.Core.Sizing;
using R3;

namespace PicView.Core.ViewModels;

public class MainWindowViewModel : IDisposable
{
    #region Properties
    public CoreViewModel Core { get; }
    public IActionRunner? ActionRunner { get; set; }
    public FileHistoryViewModel? FileHistory { get; set; }
    public FavoritesViewModel? Favorites { get; set; }
    public TranslationViewModel Translation { get;  } 
    public GallerySharedSettingsViewModel GallerySettings { get; }
    /// <summary>The one access to the settings every window shares; the first window reads its scalars.</summary>
    public GlobalSettingsAccess AppSettings { get; }

    /// <summary>
    /// The published settings, null until activated. For the Settings editors, Keybindings and Crop, which activate
    /// them before they are made; the first window binds to <see cref="AppSettings"/> instead.
    /// </summary>
    public GlobalSettingsViewModel? GlobalSettings => AppSettings.Current;
    public TopTitlebarViewModel TopTitlebarViewModel { get; }
    public TabOverviewViewModel WindowTabs { get; }
    public ToolTipViewModel? ToolTip { get; set; }
    public PrintPreviewViewModel? PrintPreview { get; set; }
    public ImageInfoWindowViewModel? InfoWindow { get; set; } 
    public ExifViewModel? Exif { get; set; }

    /// <summary>The Resize tool's, while that is open.</summary>
    public ResizeImageViewModel? ResizeImageViewModel { get; set; }

    private readonly ReactiveProperty<EffectsViewModel?> _effects = new();

    /// <summary>The Effects tool's, made when that first opens and kept from then on.</summary>
    public EffectsViewModel? Effects
    {
        get => _effects.Value;
        set => _effects.Value = value;
    }

    /// <summary>
    /// Emits each time the Effects Render a save would write changes, also once the Effects tool first opens. On any
    /// thread.
    /// </summary>
    public Observable<Unit> EffectsRenderChanged => _effects
        .Select(static effects => effects?.RenderChanged ?? Observable.Empty<Unit>())
        .Switch();

    #region Window state
    public ClickedButton ClickedButton { get; set; }

    public IReadOnlyBindableReactiveProperty<bool> IsBottomToolbarShown { get; }
    
    public BindableReactiveProperty<double> ScrollViewerWidth { get; } = new(double.NaN);
    
    public BindableReactiveProperty<double> ScrollViewerHeight { get; } = new(double.NaN);

    public static int WindowMinWidth => SizeDefaults.WindowMinSize;
    public static int WindowMinHeight => SizeDefaults.WindowMinSize;

    public BindableReactiveProperty<double> WindowMaxWidth { get; } = new(double.NaN);

    public BindableReactiveProperty<double> WindowMaxHeight { get; } = new(double.NaN);

    /// <summary>
    /// The width to scale the image to
    /// </summary>
    public BindableReactiveProperty<double> ImageWidth { get; } = new(double.NaN);

    /// <summary>
    /// The height to scale the image to
    /// </summary>
    public BindableReactiveProperty<double> ImageHeight { get; } = new(double.NaN);

    /// <summary>
    /// The width of the area the zoomed image is shown in while zoom resizes the window (ADR-0047), before the
    /// image's quarter turns, or NaN when the window does not follow the zoom. Written by the window's Fit.
    /// </summary>
    public BindableReactiveProperty<double> ViewportWidth { get; } = new(double.NaN);

    /// <inheritdoc cref="ViewportWidth"/>
    public BindableReactiveProperty<double> ViewportHeight { get; } = new(double.NaN);

    /// <summary>
    /// The Zoom Factor from which the window has stopped growing with the zoom, or 0 when the window does not follow
    /// the zoom. A zoom step below it resizes the window, so it is not animated. Written by the window's Fit.
    /// </summary>
    public BindableReactiveProperty<double> WindowGrowthLimit { get; } = new(0);

    public IReadOnlyBindableReactiveProperty<double> TitlebarHeight { get; }

    public IReadOnlyBindableReactiveProperty<double> BottombarHeight { get; }

    /// <summary>
    /// This window's Window Mode, which only its <see cref="WindowModeSwitcher"/> changes.
    /// </summary>
    public ReactiveProperty<WindowModeState> WindowModeState { get; }

    /// <summary>
    /// The settings this window owns, seeded when it opened.
    /// </summary>
    public WindowSettings WindowSettings { get; }

    public IWindowModeSwitcher? WindowModeSwitcher { get; set; }

    public IReadOnlyBindableReactiveProperty<bool> IsAutoFit { get; }

    public IReadOnlyBindableReactiveProperty<bool> IsFullscreen { get; }

    public IReadOnlyBindableReactiveProperty<bool> IsMaximized { get; }

    public IReadOnlyBindableReactiveProperty<bool> ShouldRestoreBeShown { get; }

    public IReadOnlyBindableReactiveProperty<bool> ShouldMaximizeBeShown { get; }

    /// <summary>
    /// The text of the menu item that docks or closes the active tab's Docked Gallery.
    /// </summary>
    public IReadOnlyBindableReactiveProperty<string?> DockedGalleryToggleHeader { get; }

    /// <summary>
    /// Whether this window shows its loading indicator: while its active tab is Busy, or while the tab says Loading or
    /// Downloading and the titlebar is hidden, since the titlebar already says Loading (ADR-0025). Derived; nothing
    /// sets it.
    /// </summary>
    public IReadOnlyBindableReactiveProperty<bool> IsLoadingIndicatorShown { get; }

    public IReadOnlyBindableReactiveProperty<bool> IsUIShown { get; }

    /// <summary>
    /// <see cref="IsUIShown"/> under the name its bindings use.
    /// </summary>
    public IReadOnlyBindableReactiveProperty<bool> IsTopToolbarShown => IsUIShown;

    /// <summary>
    /// Which bars this window shows, their heights and whether the hover bar may show, derived from its own three
    /// interface settings and its Window Mode (ADR-0021).
    /// </summary>
    public IReadOnlyBindableReactiveProperty<InterfaceVisibility> Interface { get; }

    public IReadOnlyBindableReactiveProperty<bool> IsHoverBarShown { get; }

    public BindableReactiveProperty<bool> IsEditableTitlebarOpen { get; } = new(false);

    /// <summary>
    /// Whether each Action can run for this window's active tab, derived once per rule (ADR-0054).
    /// </summary>
    public ActionAvailability Availability { get; }

    #endregion
    
    #endregion

    #region Commands

    /// <summary>
    /// Runs the Action its parameter names, one of <see cref="Keybindings.Actions"/>.
    /// </summary>
    public ReactiveCommand<string> RunActionCommand { get; }
    private async ValueTask RunAction(string action, CancellationToken cancellationToken) { if (ActionRunner is null) return; await ActionRunner.Run(action).ConfigureAwait(false); }

    #endregion

    /// <param name="firstTab">A tab moved out of another Main Window, for a window that opens with it.</param>
    /// <param name="windowSettings">The Window Settings the window starts with; the record's when none is given.</param>
    public MainWindowViewModel(CoreViewModel core, TranslationViewModel translations, GlobalSettingsAccess globalSettings, GallerySharedSettingsViewModel gallerySettings, TabViewModel? firstTab = null, WindowSettings? windowSettings = null)
    {
        WindowSettings = windowSettings ?? WindowSettings.FromRecord(Settings, translations);
        WindowModeState = new(Sizing.WindowModeState.Opening(WindowSettings.StartingMode.AutoFit));
        Core = core;
        Translation = translations;
        AppSettings = globalSettings;
        TopTitlebarViewModel = new(globalSettings);
        GallerySettings = gallerySettings;
        WindowTabs = new TabOverviewViewModel(this, firstTab);

        // Window Mode
        IsAutoFit = WindowModeState.Select(static state => state.AutoFit).ToReadOnlyBindableReactiveProperty();
        var mode = WindowModeState.Select(static state => state.Mode);
        IsFullscreen = mode.Select(static m => m is WindowMode.Fullscreen).ToReadOnlyBindableReactiveProperty();
        IsMaximized = mode.Select(static m => m is WindowMode.Maximized).ToReadOnlyBindableReactiveProperty();
        ShouldRestoreBeShown = mode.Select(static m => m is WindowMode.Fullscreen or WindowMode.Maximized)
            .ToReadOnlyBindableReactiveProperty();
        ShouldMaximizeBeShown = mode.Select(static m => m is not WindowMode.Maximized)
            .ToReadOnlyBindableReactiveProperty();

        // Interface Visibility: from this window's own three interface settings and its Window Mode (ADR-0021)
        Interface = Observable.CombineLatest(WindowSettings.ShowInterface, WindowSettings.ShowBottomBar,
                WindowSettings.ShowHoverBar, WindowModeState,
                static (showInterface, showBottomBar, showHoverBar, state) =>
                    InterfaceVisibility.For(showInterface, showBottomBar, showHoverBar, state.Shown))
            .ToReadOnlyBindableReactiveProperty();
        IsHoverBarShown = Interface.AsObservable().Select(static v => v.ShowsHoverBar).ToReadOnlyBindableReactiveProperty();
        IsUIShown = Interface.AsObservable().Select(static v => v.IsInterfaceShown).ToReadOnlyBindableReactiveProperty();
        IsLoadingIndicatorShown = WindowTabs.ActiveTab
            .Select(static tab => tab.IsBusy.AsObservable()
                .CombineLatest(tab.Titles.SaysLoading, static (busy, loading) => (busy, loading)))
            .Switch()
            .CombineLatest(IsTopToolbarShown.AsObservable(),
                static (tab, titlebarShown) => tab.busy || (tab.loading && !titlebarShown))
            .DistinctUntilChanged()
            .ToReadOnlyBindableReactiveProperty();
        IsBottomToolbarShown = Interface.AsObservable().Select(static v => v.IsBottomBarShown).ToReadOnlyBindableReactiveProperty();
        TitlebarHeight = Interface.AsObservable().Select(static v => v.TitlebarHeight).ToReadOnlyBindableReactiveProperty();
        BottombarHeight = Interface.AsObservable().Select(static v => v.BottombarHeight).ToReadOnlyBindableReactiveProperty();

        // Each tab has its own gallery mode, and every window shares one TranslationViewModel, so the text is per window
        var isDocked = WindowTabs.ActiveTab.Select(static tab => tab.Gallery.Switcher.IsDocked.AsObservable()).Switch();
        DockedGalleryToggleHeader = (translations is null
                ? isDocked.Select(static string? (_) => null)
                : isDocked.CombineLatest(translations.HideDockedGallery, translations.ShowDockedGallery,
                    static (docked, hide, show) => docked ? hide : show))
            .ToReadOnlyBindableReactiveProperty(StringComparer.Ordinal);

        RunActionCommand = new ReactiveCommand<string>(RunAction);

        // Last, as it follows the tabs and settings made above
        Availability = new ActionAvailability(this);
    }

    /// <summary>
    /// Writes this window's Window Settings, its remembered Window Mode included, into the record.
    /// </summary>
    public void StoreWindowSettings(AppSettings record) =>
        WindowSettings.Store(record, WindowModeState.CurrentValue.Remembered);

    public void Dispose()
    {
        // Null unless the tool is open
        ResizeImageViewModel?.Dispose();
        Effects?.Dispose();
        _effects.Dispose();
        Availability.Dispose();
        Disposable.Dispose(
            ScrollViewerWidth,
            ScrollViewerHeight,
            WindowMaxWidth,
            WindowMaxHeight,
            ImageWidth,
            ImageHeight,
            ViewportWidth,
            ViewportHeight,
            WindowGrowthLimit,
            TitlebarHeight,
            BottombarHeight,
            WindowModeState,
            IsFullscreen,
            IsMaximized,
            ShouldRestoreBeShown,
            ShouldMaximizeBeShown,
            DockedGalleryToggleHeader,
            IsLoadingIndicatorShown,
            IsUIShown,
            IsEditableTitlebarOpen,
            RunActionCommand,
            IsBottomToolbarShown,
            IsAutoFit,
            IsFullscreen,
            Interface,
            IsHoverBarShown,
            TopTitlebarViewModel.DropDownMenu
        );
        GC.SuppressFinalize(this);
    }
}
