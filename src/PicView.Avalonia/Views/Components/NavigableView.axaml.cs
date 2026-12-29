using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Input;
using PicView.Avalonia.UI;
using PicView.Core.Comparison;
using PicView.Core.DebugTools;
using PicView.Core.Gallery;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Views.Components;

/// <summary>
/// What a tab shows while it navigates its images: the gallery, the click arrows, the hover bar and the gallery
/// shortcut around a slot that holds the viewer (ADR-0022). The tab keeps one, made once, and shows it again after a
/// crop or the menu, so the gallery is never rebuilt.
/// </summary>
public partial class NavigableView : UserControl, IZoomScrollTarget, IDisposable
{
    private readonly TabViewModel _tab;
    private bool _isLoadedOnce;
    private IDisposable? _barPosition;
    private HoverFadeButtonHandler? _galleryFade;
    private DisposableBag _disposables;

    /// <param name="tab">The tab this view shows, which is not always the active one: a view is also created for a
    /// tab that opens in the background.</param>
    public NavigableView(TabViewModel tab)
    {
        _tab = tab;
        DataContext = tab;
        InitializeComponent();
        GalleryView.Initialize(tab);
        GalleryView.AppearanceApplied += ApplyGalleryPlacement;
        // A gallery view made without the app's view model has no items control
        if (GalleryView.GalleryItemsControl is { } items)
        {
            // A drag easily leaves the strip, which must not fade away under the hand
            items.DragScrollHoldingChanged += isHolding => _galleryFade?.KeepShown(isHolding);
        }
        Loaded += OnLoaded;
    }

    /// <summary>
    /// The viewer in the slot, or nothing before one is shown.
    /// </summary>
    public INavigableContent? Viewer { get; private set; }

    /// <summary>
    /// Puts <paramref name="viewer"/> in the slot, in place of the one there.
    /// </summary>
    public void Show(INavigableContent viewer)
    {
        if (ReferenceEquals(Viewer, viewer))
        {
            return;
        }

        if (Viewer?.ZoomPreview is { } previous)
        {
            OverlayHost.Children.Remove(previous);
        }

        if (Viewer?.DockedBar is { } previousBar)
        {
            BarHost.Children.Remove(previousBar);
        }

        _barPosition?.Dispose();
        _barPosition = null;

        Viewer = viewer;
        Slot.Content = viewer;

        // Moved, not copied: the chrome sits above the whole slot, so the preview is lifted above it
        if (viewer.ZoomPreview is { } preview)
        {
            (preview.Parent as Panel)?.Children.Remove(preview);
            OverlayHost.Children.Add(preview);
        }

        // Moved too: docked beside the content panel, the bar takes its own space instead of covering the image
        if (viewer.DockedBar is { } bar)
        {
            (bar.Parent as Panel)?.Children.Remove(bar);
            BarHost.Children.Add(bar);

            // Follows the comparison the bar belongs to, which changes on the thread that shows the tab's next pair
            if (viewer is ComparisonViewer { Comparison: var comparison })
            {
                _barPosition = comparison.BarPosition.SubscribeOnUIThread((Self: this, Comparison: comparison),
                    static state => DockPanel.SetDock(state.Self.BarHost, DockFor(state.Comparison.BarPosition.Value)),
                    DebugHelper.LogError<(NavigableView Self, ComparisonViewModel Comparison)>(
                        nameof(NavigableView), nameof(Show)));
            }
        }
    }

    /// <summary>
    /// The edge of the view the docked bar takes at <paramref name="position"/>.
    /// </summary>
    internal static Dock DockFor(ComparisonBarPosition position) => position switch
    {
        ComparisonBarPosition.Top => Dock.Top,
        ComparisonBarPosition.Left => Dock.Left,
        ComparisonBarPosition.Right => Dock.Right,
        _ => Dock.Bottom
    };

    private void ApplyGalleryPlacement(GalleryAppearance appearance)
    {
        // Keep the controls at their usual positions beside the strip, even as it fades under the pointer.
        ContentPanel.OverlayInset = GalleryDockPanel.OverlayInset(appearance);
        GalleryLayout.OverlaysViewer = appearance.IsOverlay;

        if (appearance.IsOverlay)
        {
            _galleryFade ??= new HoverFadeButtonHandler(GalleryView, GalleryLayout, IsNearGallery);
        }
        else
        {
            _galleryFade?.Dispose();
            _galleryFade = null;
        }
    }

    private bool IsNearGallery(PointerEventArgs e)
    {
        var point = e.GetPosition(ContentPanel);
        var bounds = new Rect(ContentPanel.Bounds.Size);
        if (!bounds.Contains(point))
        {
            return false;
        }

        // A large thumbnail can make the strip deeper than the hover area. Keep the whole strip reachable.
        var dock = DockPanel.GetDock(GalleryView);
        var strip = GalleryView.Bounds;
        var nearEdge = dock switch
        {
            Dock.Left => point.X <= Math.Max(HoverBar.DetectionDepth, strip.Width),
            Dock.Right => bounds.Right - point.X <= Math.Max(HoverBar.DetectionDepth, strip.Width),
            Dock.Top => point.Y <= Math.Max(HoverBar.DetectionDepth, strip.Height),
            _ => bounds.Bottom - point.Y <= Math.Max(HoverBar.DetectionDepth, strip.Height)
        };

        return nearEdge ||
               (dock is Dock.Bottom && HoverBar.IsVisible && HoverBar.IsHitTestVisible && HoverBar.Bounds.Contains(point)) ||
               (dock is Dock.Bottom or Dock.Right && GalleryShortcut.IsVisible &&
                _tab.ParentWindowContext.AppSettings.ShowFadeButtons && GalleryShortcut.Bounds.Contains(point));
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        // The view is kept and loaded again each time it is shown after a crop or the menu, and its subscriptions
        // last until it is disposed, so they are made on the first load only
        if (_isLoadedOnce)
        {
            return;
        }

        _isLoadedOnce = true;

        // Routed here, not in the viewer, so the wheel, a touchpad magnify and a pinch over the arrows, the hover bar
        // and the gallery shortcut reach the viewer too. The gallery is outside the content panel and keeps its wheel
        ContentPanel.AddHandler(PointerWheelChangedEvent, OnContentWheelChanged, RoutingStrategies.Tunnel);
        ContentPanel.AddHandler(PointerTouchPadGestureMagnifyEvent, OnContentMagnify, RoutingStrategies.Bubble);
        ContentPanel.AddHandler(PinchEvent, OnContentMagnify, RoutingStrategies.Bubble);

        // Correspond to change when index clicked on track
        Observable.FromEvent<EventHandler<int>, int>(
                handler => (_, index) => handler(index),
                handler => HoverBar.ProgressBar.ClickedOnTrack += handler,
                handler => HoverBar.ProgressBar.ClickedOnTrack -= handler)
            .SubscribeAwait(this, static async (x, self, _) =>
            {
                await self._tab.ImageIterator.SkipToIndexAsync(x, self._tab.GetTabCancellation()).ConfigureAwait(false);
            }, DebugHelper.LogError<NavigableView>(nameof(NavigableView), nameof(OnLoaded)), AwaitOperation.Drop)
            .AddTo(ref _disposables);
        // Correspond to change when index dragged on track
        // wait for a 25ms pause in changes (debounce), and then emit the last value.
        Observable.FromEvent<EventHandler<int>, int>(
                handler => (_, index) => handler(index),
                handler => HoverBar.ProgressBar.DraggedOnTrack += handler,
                handler => HoverBar.ProgressBar.DraggedOnTrack -= handler)
            .Debounce(TimeSpan.FromMilliseconds(25)) // Debounce handles rapid events during drag
            .SubscribeAwait(this, static async (x, self, _) =>
            {
                await self._tab.ImageIterator.SkipToIndexAsync(x, self._tab.GetTabCancellation()).ConfigureAwait(false);
            }, DebugHelper.LogError<NavigableView>(nameof(NavigableView), nameof(OnLoaded)), AwaitOperation.Drop)
            .AddTo(ref _disposables);

        _disposables.Add(new HoverFadeButtonHandler(GalleryShortcut, GalleryShortcut.InnerButton));

        // Both sit at the bottom of the content panel, so the hover bar keeps just above the shortcut while it shows
        GalleryShortcut.GetObservable(IsVisibleProperty).ToObservable()
            .Subscribe(this,
                static (isVisible, self) => self.HoverBar.SetShortcutBelow(
                    isVisible ? self.GalleryShortcut.InnerButton.Height : 0),
                DebugHelper.LogError<NavigableView>(nameof(NavigableView), nameof(OnLoaded)))
            .AddTo(ref _disposables);
    }

    private async ValueTask OnContentWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        // The wheel only works on the view the active tab shows
        if (Viewer is not { } viewer ||
            TopLevel.GetTopLevel(this) is not MainWindow
            {
                DataContext: MainWindowViewModel { WindowTabs.ActiveTab.CurrentValue.CurrentView.Value: var view }
            } mainWindow ||
            !ReferenceEquals(view, this))
        {
            return;
        }

        // The sphere turns the wheel into the width of its view, whatever the Keybinds and the window's scrolling say,
        // unless the expanded gallery or a dialog over it takes the wheel. The mode is the one the Keybinds go by
        var mode = InputModes.StateOf(mainWindow).Resolve();
        if (mode is InputMode.Panorama)
        {
            // By the wheel's delta, not a step per event: a precision touchpad or a high-resolution wheel sends a
            // fraction of a notch at a time. A sideways swipe has no vertical delta, and is no zoom either way
            if (e.Delta.Y is not 0 && viewer is ImageViewer imageViewer)
            {
                imageViewer.ZoomSphereBy(e.Delta.Y);
            }

            e.Handled = true;
            return;
        }

        // A wheel tilt has no vertical delta, so it must not run the Wheel Down action.
        if (e.Delta.Y is 0)
        {
            e.Handled = e.Delta.X is not 0 && mode is (InputMode.Normal or InputMode.AnimatedImage or InputMode.MotionPhoto) &&
                        viewer.PanWithWheel(e.Delta.X);
            return;
        }

        e.Handled = await mainWindow.KeybindRouter.WheelAsync(Keybind.FromWheel(e.Delta.Y, e.KeyModifiers),
            e.Pointer.Type is PointerType.Touch, viewer.ZoomPointer(e), viewer).ConfigureAwait(true);
    }

    private void OnContentMagnify(object? sender, PointerDeltaEventArgs e) => Viewer?.Magnify(e);

    #region IZoomScrollTarget

    bool IZoomScrollTarget.CanScrollVertically => Viewer?.CanScrollVertically ?? false;

    bool IZoomScrollTarget.IsImageTallerThanViewer => Viewer?.IsImageTallerThanViewer ?? false;

    void IZoomScrollTarget.ScrollLine(bool down) => Viewer?.ScrollLine(down);

    void IZoomScrollTarget.ScrollToHome() => Viewer?.ScrollToHome();

    void IZoomScrollTarget.ScrollToEnd() => Viewer?.ScrollToEnd();

    void IZoomScrollTarget.ZoomIn() => Viewer?.ZoomIn();

    void IZoomScrollTarget.ZoomOut() => Viewer?.ZoomOut();

    void IZoomScrollTarget.ZoomToFactor(double factor, bool showsPreview) =>
        Viewer?.ZoomToFactor(factor, showsPreview);

    void IZoomScrollTarget.ZoomAt(bool zoomIn, Point pointer) => Viewer?.ZoomAt(zoomIn, pointer);

    #endregion

    /// <summary>
    /// Stops following the tab's gallery and hover bar. The viewer in the slot is its owner's to dispose.
    /// </summary>
    public void Dispose()
    {
        ContentPanel.RemoveHandler(PointerWheelChangedEvent, OnContentWheelChanged);
        ContentPanel.RemoveHandler(PointerTouchPadGestureMagnifyEvent, OnContentMagnify);
        ContentPanel.RemoveHandler(PinchEvent, OnContentMagnify);
        GalleryView.AppearanceApplied -= ApplyGalleryPlacement;
        _galleryFade?.Dispose();
        // A drag of the strip can outlast the view, and still tells when it is let go
        _galleryFade = null;
        GalleryView.Dispose();
        _disposables.Dispose();
        _barPosition?.Dispose();
        _barPosition = null;
        HoverBar.Dispose();
        GC.SuppressFinalize(this);
    }
}
