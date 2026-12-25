using ObservableCollections;
using PicView.Core.DebugTools;
using PicView.Core.Gallery;
using PicView.Core.Navigation;
using R3;

namespace PicView.Core.ViewModels;

public class GalleryViewModel : IDisposable
{
    private DisposableBag _disposables;
    private readonly Subject<Unit> _sizesChanged = new();
    private readonly BindableReactiveProperty<GalleryAppearance> _appearance;

    /// <summary>
    /// The look of the window the gallery's tab is in: the record's until <see cref="FollowLook"/> brings the window's.
    /// </summary>
    private readonly ReactiveProperty<GalleryLook> _look;

    // The one follower of the window's look, set once by FollowLook
    private IDisposable? _lookFollower;

    // Whether Initialize ran, so a second call subscribes nothing twice
    private bool _isInitialized;

    /// <summary>
    /// Follows the shown mode and the look with the record's item spacing until <see cref="Initialize"/> brings the
    /// shared one.
    /// </summary>
    private IDisposable? _appearanceBeforeInitialize;

    public GalleryViewModel()
    {
        Switcher = new GalleryModeSwitcher();
        Mode = Switcher.Mode.ToReadOnlyBindableReactiveProperty();
        ShownMode = Switcher.ShownMode.ToReadOnlyBindableReactiveProperty();
        IsDocked = Switcher.IsDocked.ToReadOnlyBindableReactiveProperty();
        ThumbDockMode = Switcher.ThumbDockMode.ToReadOnlyBindableReactiveProperty();
        IsThumbDockModeAlwaysHidden = Switcher.ThumbDockMode
            .Select(static mode => mode is GalleryThumbDockMode.AlwaysHidden)
            .ToReadOnlyBindableReactiveProperty();
        IsThumbDockModeAlwaysVisible = Switcher.ThumbDockMode
            .Select(static mode => mode is GalleryThumbDockMode.AlwaysVisible)
            .ToReadOnlyBindableReactiveProperty();
        IsThumbDockModeAutoHide = Switcher.ThumbDockMode
            .Select(static mode => mode is GalleryThumbDockMode.AutoHide)
            .ToReadOnlyBindableReactiveProperty();
        // A gallery with no window, as a test makes, keeps this look
        _look = new ReactiveProperty<GalleryLook>(WindowGallerySettings.LookWithoutWindow(Settings?.Gallery));
        _appearance = new BindableReactiveProperty<GalleryAppearance>(ComputeAppearance(
            ShownMode.Value, ThumbDockMode.Value, _look.Value, Settings.Gallery.ItemSpacing));
        Appearance = _appearance;

        // Derived from the switcher before Initialize, so a tab started docked shows it from the start
        Switcher.ShownMode.Subscribe(OnShownModeChanged,
                DebugHelper.LogError(nameof(GalleryViewModel), nameof(OnShownModeChanged)))
            .AddTo(ref _disposables);

        // The dock flags follow the window's edge, as the appearance does
        _look.Subscribe(this, static (_, self) => self.UpdateDockFlags(),
            DebugHelper.LogError<GalleryViewModel>(nameof(GalleryViewModel), nameof(UpdateDockFlags)))
            .AddTo(ref _disposables);

        // A tab can start docked, and its view can load, before Initialize: the appearance follows the mode and the
        // window's look anyway
        _appearanceBeforeInitialize = Observable.CombineLatest(
                Switcher.ShownMode,
                Switcher.ThumbDockMode,
                _look,
                static (mode, thumbDockMode, look) =>
                    ComputeAppearance(mode, thumbDockMode, look, Settings.Gallery.ItemSpacing))
            .Subscribe(PublishAppearance, DebugHelper.LogError(nameof(GalleryViewModel), nameof(ShownMode)));
    }

    /// <summary>
    /// The look of the Main Window this gallery's tab is in, which its <see cref="Appearance"/> and the height of its
    /// thumbnails derive from.
    /// </summary>
    public ReadOnlyReactiveProperty<GalleryLook> Look => _look;

    /// <summary>
    /// Follows <paramref name="look"/>, the look of the window the tab is in, from now on. The tab calls it once, with
    /// a follower that switches when the tab enters another window; a second call does nothing.
    /// </summary>
    internal void FollowLook(Observable<GalleryLook> look)
    {
        if (_lookFollower is not null)
        {
            return;
        }

        _lookFollower = look.Subscribe(this, static (x, self) =>
        {
            try
            {
                self._look.Value = x;
            }
            catch (ObjectDisposedException)
            {
                // A window's change on another thread that arrived as the tab closed
            }
        }, DebugHelper.LogError<GalleryViewModel>(nameof(GalleryViewModel), nameof(FollowLook)));
    }

    /// <summary>
    /// Changes this tab's Gallery Mode; nothing else does (ADR-0011).
    /// </summary>
    public GalleryModeSwitcher Switcher { get; }

    public ReactiveCommand<Unit> ToggleExpandedCommand { get; } = new();
    public ReactiveCommand<Unit> ToggleDockedCommand { get; } = new();
    public ReactiveCommand<GalleryThumbDockMode> SetThumbDockModeCommand { get; } = new();
    public ReactiveCommand<Unit> ContractCommand { get; } = new();
    public ReactiveCommand<Unit> CloseCommand { get; } = new();
    public ReactiveCommand<GalleryDockPosition> DockAtCommand { get; } = new();
    public ReactiveCommand<NavigateTo> NavigateGalleryCommand { get; } = new();
    public ObservableList<GalleryItemViewModel> GalleryItems { get; } = [];

    /// <inheritdoc cref="GalleryModeSwitcher.Mode"/>
    public IReadOnlyBindableReactiveProperty<GalleryMode> Mode { get; }

    /// <inheritdoc cref="GalleryModeSwitcher.ShownMode"/>
    public IReadOnlyBindableReactiveProperty<GalleryMode> ShownMode { get; }

    /// <inheritdoc cref="GalleryModeSwitcher.IsDocked"/>
    public IReadOnlyBindableReactiveProperty<bool> IsDocked { get; }

    /// <inheritdoc cref="GalleryModeSwitcher.ThumbDockMode"/>
    public IReadOnlyBindableReactiveProperty<GalleryThumbDockMode> ThumbDockMode { get; }

    public IReadOnlyBindableReactiveProperty<bool> IsThumbDockModeAlwaysHidden { get; }
    public IReadOnlyBindableReactiveProperty<bool> IsThumbDockModeAlwaysVisible { get; }
    public IReadOnlyBindableReactiveProperty<bool> IsThumbDockModeAutoHide { get; }

    /// <summary>
    /// How this tab's gallery looks, derived from its shown mode, the dock position and the gallery settings.
    /// </summary>
    public IReadOnlyBindableReactiveProperty<GalleryAppearance> Appearance { get; }

    /// <summary>
    /// Whether the Expanded Gallery is shown. Only this view model writes it.
    /// </summary>
    public BindableReactiveProperty<bool> IsGalleryExpanded { get; } = new();

    /// <summary>
    /// Whether the Docked Gallery is shown. Only this view model writes it.
    /// </summary>
    public BindableReactiveProperty<bool> IsDockedGalleryVisible { get; } = new();

    public BindableReactiveProperty<double> LineSpacing { get; } = new(Settings.Gallery.LineSpacing);
    public BindableReactiveProperty<int> SelectedGalleryItemIndex { get; } = new(-1);

    // Whether the Docked Gallery is shown at that edge. Only this view model writes them.
    public BindableReactiveProperty<bool> IsTopDocked { get; } = new();
    public BindableReactiveProperty<bool> IsBottomDocked { get; } = new();
    public BindableReactiveProperty<bool> IsLeftDocked { get; } = new();
    public BindableReactiveProperty<bool> IsRightDocked { get; } = new();

    public GalleryLoadingState LoadingState { get; internal set; }

    /// <summary>
    /// Raised, on the coordinator's queue, once for each batch of items that got their sizes.
    /// </summary>
    public Observable<Unit> SizesChanged => _sizesChanged;

    internal void RaiseSizesChanged() => _sizesChanged.OnNext(Unit.Default);

    /// <summary>
    /// Takes the shared item and line spacing and subscribes the gallery's commands, once: a tab that changes window
    /// keeps them, as the look follows the window through <see cref="FollowLook"/>.
    /// </summary>
    public void Initialize(GallerySharedSettingsViewModel shared)
    {
        if (_isInitialized || Settings.Gallery is null)
        {
            return;
        }

        _isInitialized = true;

        // The combine below takes over, with the shared spacing
        _appearanceBeforeInitialize?.Dispose();
        _appearanceBeforeInitialize = null;

        // The look carries the window's dock edge, so one change of the window, or a move to another, is one input.
        // The item and line spacing go through Select(Accepted...Spacing) below: a refused spacing is set back from
        // inside the write-through, so a follower subscribed after the settings start is notified of the refused
        // value last, and the accepted value is what it must keep
        Observable.CombineLatest(
                Switcher.ShownMode,
                Switcher.ThumbDockMode,
                _look,
                shared.GalleryItemSpacing.Select(GalleryDefaults.AcceptedItemSpacing),
                static (mode, thumbDockMode, look, spacing) =>
                    ComputeAppearance(mode, thumbDockMode, look, spacing))
            .Subscribe(PublishAppearance, DebugHelper.LogError(nameof(GalleryViewModel), nameof(Initialize)))
            .AddTo(ref _disposables);

        // Accepted line spacing, for the reason given at the item spacing above
        shared.GalleryLineSpacing
            .Select(GalleryDefaults.AcceptedLineSpacing)
            .Subscribe(this, static (x, self) => self.LineSpacing.Value = x,
                DebugHelper.LogError<GalleryViewModel>(nameof(GalleryViewModel), nameof(Initialize)))
            .AddTo(ref _disposables);

        ToggleExpandedCommand.Subscribe(this, static (_, self) => self.Switcher.ToggleExpanded(),
                DebugHelper.LogError<GalleryViewModel>(nameof(GalleryViewModel), nameof(ToggleExpandedCommand)))
            .AddTo(ref _disposables);

        ToggleDockedCommand.SubscribeAwait(this,
                static async (_, self, _) => await self.Switcher.ToggleDocked().ConfigureAwait(false),
                DebugHelper.LogError<GalleryViewModel>(nameof(GalleryViewModel), nameof(ToggleDockedCommand)))
            .AddTo(ref _disposables);

        SetThumbDockModeCommand.SubscribeAwait(this,
                static async (mode, self, _) => await self.Switcher.SetThumbDockMode(mode).ConfigureAwait(false),
                DebugHelper.LogError<GalleryViewModel>(nameof(GalleryViewModel), nameof(SetThumbDockModeCommand)))
            .AddTo(ref _disposables);

        ContractCommand.SubscribeAwait(this,
                static async (_, self, _) => await self.Switcher.Contract().ConfigureAwait(false),
                DebugHelper.LogError<GalleryViewModel>(nameof(GalleryViewModel), nameof(ContractCommand)))
            .AddTo(ref _disposables);

        CloseCommand.SubscribeAwait(this,
                static async (_, self, _) => await self.Switcher.Close().ConfigureAwait(false),
                DebugHelper.LogError<GalleryViewModel>(nameof(GalleryViewModel), nameof(CloseCommand)))
            .AddTo(ref _disposables);

        DockAtCommand.SubscribeAwait(this,
                static async (position, self, _) => await self.Switcher.DockAt(position).ConfigureAwait(false),
                DebugHelper.LogError<GalleryViewModel>(nameof(GalleryViewModel), nameof(DockAtCommand)))
            .AddTo(ref _disposables);
    }

    private static GalleryAppearance ComputeAppearance(GalleryMode mode, GalleryThumbDockMode thumbDockMode,
        GalleryLook look, double spacing)
    {
        return GalleryAppearance.For(mode, look.Dock, new GalleryAppearanceInputs(
            look.DockedItemSize, look.ExpandedItemSize, look.DockedStretch, look.ExpandedStretch, spacing,
            look.ExpandedDisplayMode, thumbDockMode is GalleryThumbDockMode.AutoHide));
    }

    // While the switcher moves the edge for the Closed gallery it docks, the edge alone is not published: the dock
    // that follows publishes the one appearance, with the edge already taken (Review Focus 5)
    private void PublishAppearance(GalleryAppearance appearance)
    {
        if (Switcher.IsMovingTheEdgeToDock)
        {
            return;
        }

        _appearance.Value = appearance;
    }

    public void Navigate(NavigateTo direction)
    {
        NavigateGalleryCommand.Execute(direction);
    }

    private void OnShownModeChanged(GalleryMode mode)
    {
        IsGalleryExpanded.Value = mode == GalleryMode.Expanded;
        IsDockedGalleryVisible.Value = mode == GalleryMode.Docked;
        if (mode != GalleryMode.Expanded)
        {
            SelectedGalleryItemIndex.Value = -1;
        }

        UpdateDockFlags();
    }

    private void UpdateDockFlags()
    {
        var shown = IsDockedGalleryVisible.Value;
        var position = _look.Value.Dock;
        IsTopDocked.Value = shown && position == GalleryDockPosition.Top;
        IsBottomDocked.Value = shown && position == GalleryDockPosition.Bottom;
        IsLeftDocked.Value = shown && position == GalleryDockPosition.Left;
        IsRightDocked.Value = shown && position == GalleryDockPosition.Right;
    }

    public void Dispose()
    {
        _lookFollower?.Dispose();
        _disposables.Dispose();
        _appearanceBeforeInitialize?.Dispose();
        _look.Dispose();
        Disposable.Dispose(
            ToggleExpandedCommand,
            ToggleDockedCommand,
            SetThumbDockModeCommand,
            ContractCommand,
            CloseCommand,
            DockAtCommand,
            NavigateGalleryCommand,
            Mode,
            ShownMode,
            IsDocked,
            ThumbDockMode,
            IsThumbDockModeAlwaysHidden,
            IsThumbDockModeAlwaysVisible,
            IsThumbDockModeAutoHide,
            Appearance,
            IsGalleryExpanded,
            IsDockedGalleryVisible,
            LineSpacing,
            SelectedGalleryItemIndex,
            IsTopDocked,
            IsBottomDocked,
            IsLeftDocked,
            IsRightDocked,
            _sizesChanged,
            Switcher
        );
        GC.SuppressFinalize(this);
    }
}
