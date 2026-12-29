using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.CustomControls.Zoom;
using PicView.Avalonia.ImageTransformations;
using PicView.Avalonia.Input;
using PicView.Avalonia.Panorama;
using PicView.Avalonia.UI;
using PicView.Core.Config;
using PicView.Core.DebugTools;
using PicView.Core.Extensions;
using PicView.Core.Models;
using PicView.Core.Panorama;
using PicView.Core.ViewModels;
using R3;
using VisualExtensions = Avalonia.VisualExtensions;

namespace PicView.Avalonia.Views.Components;

public partial class ImageViewer : UserControl, IDisposable, INavigableContent, IPanoramaHost
{
    private bool _isInitialized;
    private bool _isLoadedOnce;
    private DisposableBag _disposables;
    private ScaleTransform? _flipTransform;
    private bool _animatesNextFlip;
    private readonly TabViewModel _tab;

    /// <summary>Opens and closes the sphere so it follows what the tab shows.</summary>
    private readonly PanoramaSession _session;

    /// <param name="tab">The tab this viewer shows, which is not always the active one: a viewer is also created for a
    /// tab that opens in the background.</param>
    public ImageViewer(TabViewModel tab)
    {
        _tab = tab;
        DataContext = tab;
        InitializeComponent();
        // Only the main image's draw may publish the global settings at App Start, and only while its tab is the
        // active one of a visible window
        MainImage.IsViewerImage = true;
        ZoomPanControl.ScaleChanged += OnScaleChanged;
        Panorama.ExitRequested += OnPanoramaExitRequested;
        ImageControlHelper.TriggerScalingModeUpdate(MainImage, true);
        Loaded += OnLoaded;

        // A pair, a comparison, a crop and the start-up menu each hide the sphere, and the way back may open it again
        _session = new PanoramaSession(this);
        tab.IsShowingPair.Skip(1)
            .Subscribe(this, static (_, self) => self.UpdatePanorama(self._tab),
                DebugHelper.LogError<ImageViewer>(nameof(ImageViewer), nameof(UpdatePanorama)))
            .AddTo(ref _disposables);
        tab.IsComparing.AsObservable().Skip(1)
            .Subscribe(this, static (_, self) => self.UpdatePanorama(self._tab),
                DebugHelper.LogError<ImageViewer>(nameof(ImageViewer), nameof(UpdatePanorama)))
            .AddTo(ref _disposables);
        tab.ViewKind.AsObservable().Skip(1)
            .Subscribe(this, static (_, self) => self.UpdatePanorama(self._tab),
                DebugHelper.LogError<ImageViewer>(nameof(ImageViewer), nameof(UpdatePanorama)))
            .AddTo(ref _disposables);
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        // The viewer is kept and loaded again each time it is shown after a crop or the menu, and its subscriptions
        // last until it is disposed, so they are made on the first load only. The wheel, magnify and pinch are
        // routed by the NavigableView, which calls ZoomPointer and Magnify
        if (_isLoadedOnce)
        {
            return;
        }

        _isLoadedOnce = true;

        Dispatcher.UIThread.Post(InitializeImageTransformer, DispatcherPriority.Background);

        Dispatcher.UIThread.Post(InitializeMotionPhoto, DispatcherPriority.ApplicationIdle);
    }

    private void InitializeMotionPhoto()
    {
        // Float the badges above the transformed image container, so they stay upright
        // when the image is rotated, flipped or zoomed, then keep each badge anchored
        // to the on-screen top-right corner of its image
        MotionPhotoView.FloatBadge(MotionPhotoBadgeHost);
        SecondaryMotionPhotoView.FloatBadge(MotionPhotoBadgeHost);

        MainPanel.LayoutUpdated += OnMotionPhotoBadgeAnchorChanged;
        MotionPhotoView.LayoutUpdated += OnMotionPhotoBadgeAnchorChanged;
        SecondaryMotionPhotoView.LayoutUpdated += OnMotionPhotoBadgeAnchorChanged;
        ImageScrollViewer.ScrollChanged += OnMotionPhotoBadgeScrollChanged;
        UpdateMotionPhotoBadgePositions();

        if (TopLevel.GetTopLevel(this) is not MainWindow mainWindow)
        {
            return;
        }
        // Zooming and panning move the images through render transforms without
        // triggering layout, so observe the transform values while they change. The
        // child's render transform is read because animated zooms interpolate it
        // while the control's own properties already hold the target values.
        // The frame provider ticks with the render loop, so this only runs while
        // frames are actually being rendered (i.e. while something visually moves)
        Observable.EveryValueChanged<ZoomPanControl, (double X, double Y, double Z)>(ZoomPanControl, zoom =>
            {
                if (zoom.Child?.RenderTransform is TransformGroup group &&
                    group.Children.Count == 2 &&
                    group.Children[0] is ScaleTransform scale &&
                    group.Children[1] is TranslateTransform translate)
                {
                    return (X: scale.ScaleX, Y: translate.X, Z: translate.Y);
                }

                return (X: zoom.Scale, Y: zoom.TranslateX, Z: zoom.TranslateY);
            }, mainWindow.FrameProvider)
            .Subscribe(this, static (_, self) => self.UpdateMotionPhotoBadgePositions(),
                DebugHelper.LogError<ImageViewer>(nameof(ImageViewer), nameof(OnLoaded)))
            .AddTo(ref _disposables);

        // The flip animates the RenderTransform of MainTransform without triggering layout
        Observable.EveryValueChanged<LayoutTransformControl, double>(MainTransform,
                transform => (transform.RenderTransform as ScaleTransform)?.ScaleX ?? 1d,
                mainWindow.FrameProvider)
            .Subscribe(this, static (_, self) => self.UpdateMotionPhotoBadgePositions(),
                DebugHelper.LogError<ImageViewer>(nameof(ImageViewer), nameof(OnLoaded)))
            .AddTo(ref _disposables);

        // Zoom/pan is locked for the duration of motion photo playback
        MotionPhotoView.PlaybackStarted += OnMotionPhotoPlaybackStarted;
        MotionPhotoView.PlaybackStopped += OnMotionPhotoPlaybackStopped;
        MotionPhotoView.FirstFrameShown += OnMotionPhotoFirstFrameShown;
        SecondaryMotionPhotoView.PlaybackStarted += OnMotionPhotoPlaybackStarted;
        SecondaryMotionPhotoView.PlaybackStopped += OnMotionPhotoPlaybackStopped;
        SecondaryMotionPhotoView.FirstFrameShown += OnMotionPhotoFirstFrameShown;
    }

    private void OnMotionPhotoPlaybackStarted(object? sender, EventArgs e)
    {
        UpdateZoomPan();

        // Only one clip plays at a time
        if (ReferenceEquals(sender, MotionPhotoView))
        {
            SecondaryMotionPhotoView.Stop();
        }
        else
        {
            MotionPhotoView.Stop();
        }
    }

    private void OnMotionPhotoPlaybackStopped(object? sender, EventArgs e)
    {
        // Opacity instead of IsVisible: hiding the image would collapse the grid cell
        // that sizes the video overlay.
        if (ReferenceEquals(sender, MotionPhotoView))
        {
            MainImage.Opacity = 1;
        }
        else
        {
            SecondaryImage.Opacity = 1;
        }

        UpdateZoomPan();
    }

    /// <summary>
    /// Locks zooming and panning the picture while a motion photo plays, or the sphere covers it and would only fight
    /// it.
    /// </summary>
    private void UpdateZoomPan() =>
        ZoomPanControl.IsEnabled = !MotionPhotoView.IsPlaying && !SecondaryMotionPhotoView.IsPlaying &&
                                   _session.State is PanoramaState.Closed;

    private void OnMotionPhotoFirstFrameShown(object? sender, EventArgs e)
    {
        // Hide the still image while its video covers it, so the letterboxed video
        // never leaves strips of the still visible along its sides. Opacity is used
        // instead of IsVisible so the image keeps sizing the grid cell that hosts
        // the video overlay.
        if (ReferenceEquals(sender, MotionPhotoView))
        {
            MainImage.Opacity = 0;
        }
        else
        {
            SecondaryImage.Opacity = 0;
        }
    }

    /// <summary>
    /// Notifies the motion photo overlays that a new image is displayed,
    /// stopping any running playback and preparing the badge when applicable.
    /// May be called from any thread; UI work is marshalled to the UI thread.
    /// </summary>
    public void UpdateMotionPhoto(TabViewModel tabViewModel)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            UpdateMotionPhotoOverlays(tabViewModel);
        }
        else
        {
            Dispatcher.UIThread.Post(() => UpdateMotionPhotoOverlays(tabViewModel));
        }
    }

    private void UpdateMotionPhotoOverlays(TabViewModel tabViewModel)
    {
        // No SingleImageType check is needed: single (non-file) images such as clipboard or
        // base64 images never go through file-based detection, so their MotionPhoto metadata
        // is always null and the overlays hide themselves. Images downloaded from a URL live
        // in a real temp file and intentionally behave like any local file.
        // While comparing, no motion photo plays: a clip would cover the blended pair
        var comparing = tabViewModel.IsComparing.Value;
        MotionPhotoView.OnImageChanged(comparing ? null : tabViewModel.Model);
        SecondaryMotionPhotoView.OnImageChanged(comparing ? null : tabViewModel.SecondaryModel);
        UpdateMotionPhotoBadgePositions();
    }

    private void OnMotionPhotoBadgeAnchorChanged(object? sender, EventArgs e) =>
        UpdateMotionPhotoBadgePositions();

    private void OnMotionPhotoBadgeScrollChanged(object? sender, ScrollChangedEventArgs e) =>
        UpdateMotionPhotoBadgePositions();

    /// <summary>
    /// Anchors each floating motion photo badge to the on-screen top-right corner
    /// of its image.
    /// </summary>
    private void UpdateMotionPhotoBadgePositions()
    {
        var hostSize = MotionPhotoBadgeHost.Bounds.Size;
        MotionPhotoView.UpdateBadgePosition(GetVisualTopRightCorner(MotionPhotoView), hostSize);
        SecondaryMotionPhotoView.UpdateBadgePosition(GetVisualTopRightCorner(SecondaryMotionPhotoView), hostSize);
    }

    /// <summary>
    /// Maps the corners of the source into MainPanel coordinates and returns its
    /// on-screen top-right corner. Rotations are multiples of 90° and flipping keeps
    /// the rectangle axis-aligned, so that is simply (max X, min Y). Returns null
    /// when the source cannot currently be mapped.
    /// </summary>
    private Point? GetVisualTopRightCorner(Control source)
    {
        if (!source.IsVisible || source.Bounds is not { Width: > 0, Height: > 0 })
        {
            return null;
        }

        var bounds = source.Bounds;
        if (source.TranslatePoint(bounds.TopLeft, MainPanel) is not { } topLeft ||
            source.TranslatePoint(bounds.TopRight, MainPanel) is not { } topRight ||
            source.TranslatePoint(bounds.BottomLeft, MainPanel) is not { } bottomLeft ||
            source.TranslatePoint(bounds.BottomRight, MainPanel) is not { } bottomRight)
        {
            return null;
        }

        var x = Math.Max(Math.Max(topLeft.X, topRight.X), Math.Max(bottomLeft.X, bottomRight.X));
        var y = Math.Min(Math.Min(topLeft.Y, topRight.Y), Math.Min(bottomLeft.Y, bottomRight.Y));
        return new Point(x, y);
    }

    /// <summary>Whether the current image is a playable motion photo.</summary>
    public bool IsMotionPhotoActive => MotionPhotoView.IsMotionPhotoActive || SecondaryMotionPhotoView.IsMotionPhotoActive;

    /// <summary>Stops motion photo playback. Returns true when playback was active.</summary>
    public bool StopMotionPhotoIfPlaying() => MotionPhotoView.StopIfPlaying() | SecondaryMotionPhotoView.StopIfPlaying();

    /// <summary>Starts, pauses or resumes motion photo playback.</summary>
    public void ToggleMotionPhotoPlayPause()
    {
        if (MotionPhotoView.IsPlaying || !SecondaryMotionPhotoView.IsMotionPhotoActive)
        {
            MotionPhotoView.TogglePlayPause();
        }
        else
        {
            SecondaryMotionPhotoView.TogglePlayPause();
        }
    }

    public void TriggerScalingModeUpdate(bool invalidate)
    {
        ImageControlHelper.TriggerScalingModeUpdate(MainImage, invalidate);
        ImageControlHelper.TriggerScalingModeUpdate(SecondaryImage, invalidate);
    }

    #region Panorama

    /// <summary>
    /// Whether the sphere is opening or open, which puts the window in the Panorama Input Mode. While it is opening
    /// that mode claims only Escape, as <see cref="IsPanoramaShown"/> tells.
    /// </summary>
    public bool IsPanoramaActive => _session.State is not PanoramaState.Closed;

    /// <summary>
    /// Whether the sphere is up, rather than loading over the flat image, so it takes the arrows, Space and presses.
    /// </summary>
    public bool IsPanoramaShown => _session.State is PanoramaState.Open;

    /// <summary>A test seam: when set, the sphere's texture is loaded by it instead of from the shown bitmap.</summary>
    internal Func<ImageModel, CancellationToken, Task<PanoramaTexture?>>? LoadOverride { get; set; }

    /// <summary>
    /// Opens the shown image as a sphere the view is turned inside of, or closes it, as the user's choice, when it is
    /// opening or open.
    /// </summary>
    public Task TogglePanoramaAsync() => _session.ToggleAsync(ContextOf(_tab));

    /// <summary>
    /// Closes the sphere, or stops it from opening, as Escape, the Panorama Action or the Exit button do: the image's
    /// sphere does not open by itself again while it is shown.
    /// </summary>
    public void ClosePanoramaByUser() => _session.CloseByUser();

    /// <summary>Closes the sphere, or stops it from opening, without refusing it, as leaving the tab does.</summary>
    public void ClosePanorama() => _session.Close();

    /// <summary>Turns the view a step, as the arrow keys do.</summary>
    public void RotatePanorama(double yawDegrees, double pitchDegrees) =>
        Panorama.RotateStep(yawDegrees, pitchDegrees);

    /// <summary>Starts or stops the slow drift around the sphere.</summary>
    public void TogglePanoramaAutoRotate() => Panorama.ToggleAutoRotate();

    /// <summary>
    /// Looks straight ahead again, with the field of view fitted anew to the viewer's current shape, as the reset
    /// Actions do.
    /// </summary>
    public void ResetSphereView() => Panorama.Viewport.ResetView();

    /// <summary>
    /// How much one zoom step multiplies the sphere's field of view by when zooming in; zooming out divides by it.
    /// </summary>
    private const double SphereZoomStep = 0.85;

    private static double SphereZoomFactor(bool zoomIn) => zoomIn ? SphereZoomStep : 1 / SphereZoomStep;

    /// <summary>
    /// Zooms the sphere by <paramref name="steps"/> zoom steps, as the wheel does: a mouse notch is one step, and a
    /// precision touchpad or a high-resolution wheel sends a fraction of one at a time. Positive zooms in.
    /// </summary>
    internal void ZoomSphereBy(double steps) => Panorama.Viewport.Zoom(Math.Pow(SphereZoomStep, steps));

    /// <summary>
    /// Follows what <paramref name="tabViewModel"/> shows now: closes a sphere that belongs to another image or may no
    /// longer be shown, and opens a GPano panorama by itself.
    /// May be called from any thread; UI work is marshalled to the UI thread.
    /// </summary>
    public void UpdatePanorama(TabViewModel tabViewModel)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            FollowShown(tabViewModel);
        }
        else
        {
            Dispatcher.UIThread.Post(() => FollowShown(tabViewModel));
        }
    }

    // Not awaited: the caller is the tab that just showed the picture, which must not wait for the pixels to load. The
    // session catches what the open throws
    private void FollowShown(TabViewModel tabViewModel) => _ = _session.ShownAsync(ContextOf(tabViewModel));

    private static PanoramaContext ContextOf(TabViewModel tab) =>
        new(tab.Model, CanShow(tab, tab.Model), Settings.UIProperties.AutoRecognizePanorama);

    // A pair blends two pictures into one, which is not the sphere of either of them, and a background tab shows nothing
    private static bool CanShow(TabViewModel tab, ImageModel model) =>
        ReferenceEquals(tab.Model, model) &&
        ReferenceEquals(tab.ParentWindowContext?.WindowTabs.ActiveTab.CurrentValue, tab) &&
        tab.ViewKind.Value is TabViewKind.ImageViewer &&
        !tab.IsShowingPair.CurrentValue &&
        !tab.IsComparing.Value;

    Task<PanoramaTexture?> IPanoramaHost.LoadAsync(ImageModel model, CancellationToken token)
    {
        if (LoadOverride is { } load)
        {
            return load(model, token);
        }

        return PanoramaShader.Effect is null
            ? Task.FromResult<PanoramaTexture?>(null)
            : PanoramaTextureLoader.LoadAsync(_tab, model, token);
    }

    bool IPanoramaHost.CanShow(ImageModel model) => CanShow(_tab, model);

    void IPanoramaHost.Show(PanoramaTexture texture)
    {
        Dispatcher.UIThread.VerifyAccess();
        Panorama.Show(texture);
    }

    void IPanoramaHost.Hide()
    {
        Dispatcher.UIThread.VerifyAccess();
        Panorama.Hide();
    }

    void IPanoramaHost.StateChanged(PanoramaState state)
    {
        Dispatcher.UIThread.VerifyAccess();
        _tab.SetPanoramaOpen(state is not PanoramaState.Closed);
        UpdateZoomPan();
    }

    private void OnPanoramaExitRequested(object? sender, EventArgs e) => ClosePanoramaByUser();

    #endregion

    void INavigableContent.Magnify(PointerDeltaEventArgs e)
    {
        // ZoomPanControl ignores IsEnabled, so otherwise the hidden flat image would zoom
        if (_tab.IsPanoramaOpen.Value)
        {
            // A magnify carries how far the fingers spread apart since the last one, as a fraction: positive spreads.
            // The view narrows by as much, so the sphere follows the fingers
            var magnification = 1 + e.Delta.Y;
            if (magnification > 0)
            {
                Panorama.Viewport.Zoom(1 / magnification);
            }

            return;
        }

        ZoomPanControl.ZoomWithPointerWheelCore(e.Delta.Y > 0, e.GetPosition(this));
    }

    Point INavigableContent.ZoomPointer(PointerEventArgs e) => e.GetPosition(ZoomPanControl);

    bool INavigableContent.PanWithWheel(double deltaX) => ZoomPanControl.PanWithWheel(deltaX);

    ZoomPreviewer? INavigableContent.ZoomPreview => ZoomPreview;

    Control? INavigableContent.DockedBar => null;

    // The sphere is dragged to look around, so a press on it neither navigates nor double-clicks. While it loads, the
    // press lands on the flat image, which works as usual
    bool INavigableContent.TakesPress(PointerPressedEventArgs e) => IsPanoramaShown;

    /// <inheritdoc/>
    public void ShowFactor(double factor)
    {
        // Already there: setting the scale again would re-centre a panned view
        if (ZoomPanControl.Scale.Equals(factor))
        {
            return;
        }

        ZoomPanControl.SetScaleImmediate(factor);
    }

    /// <summary>
    /// Whether the shown image is taller than the scroll viewer, so there is something to scroll.
    /// </summary>
    public bool IsImageTallerThanViewer => ImageScrollViewer.Extent.Height > ImageScrollViewer.Viewport.Height;

    bool IZoomScrollTarget.CanScrollVertically =>
        ImageScrollViewer.VerticalScrollBarVisibility is ScrollBarVisibility.Visible or ScrollBarVisibility.Auto;

    void IZoomScrollTarget.ScrollLine(bool down)
    {
        if (down)
        {
            ImageScrollViewer.LineDown();
        }
        else
        {
            ImageScrollViewer.LineUp();
        }
    }

    void IZoomScrollTarget.ScrollToHome() => ImageScrollViewer.ScrollToHome();

    void IZoomScrollTarget.ScrollToEnd() => ImageScrollViewer.ScrollToEnd();

    void IZoomScrollTarget.ZoomAt(bool zoomIn, Point pointer)
    {
        // The sphere zooms about its center, so the pointer does not matter there
        if (_tab.IsPanoramaOpen.Value)
        {
            Panorama.Viewport.Zoom(SphereZoomFactor(zoomIn));
            return;
        }

        ZoomPanControl.ZoomWithPointerWheelCore(zoomIn, pointer);
    }

    private void InitializeImageTransformer()
    {
        if (_isInitialized)
        {
            return;
        }

        _isInitialized = true;
        ZoomPanControl.Initialize(ZoomPreview);
        
        if (DataContext is not TabViewModel tab)
        {
            return;
        }

        if (TopLevel.GetTopLevel(this) is MainWindow { ViewModel: { } vm })
        {
            // Its window's scrolling: a tab moved to another window gets viewers made there
            vm.WindowSettings.IsScrollingEnabled.Subscribe(this, static (isScrolling, self) =>
            {
                self.ImageScrollViewer.VerticalScrollBarVisibility = isScrolling ?
                    ScrollBarVisibility.Visible : ScrollBarVisibility.Disabled;
            }, DebugHelper.LogError<ImageViewer>(nameof(ImageViewer), nameof(InitializeImageTransformer)))
            .AddTo(ref _disposables);
        }
        
        tab.Orientation.Current
            .Select(static orientation => orientation.IsFlipped)
            .DistinctUntilChanged()
            .Subscribe(this, static (_, self) => self.ShowFlip(),
            DebugHelper.LogError<ImageViewer>(nameof(ImageViewer), nameof(ShowFlip)))
            .AddTo(ref _disposables);
    }

    #region Zoom

    /// <summary>
    /// Reports the control's scale to the tab as the Zoom Factor (ADR-0016), shows the zoom percentage popup when that
    /// setting asks, and keeps the zoom preview above the hover bar.
    /// </summary>
    private void OnScaleChanged(double scale)
    {
        _tab.Zoom.SetFactor(scale);
        if (Settings.Zoom.IsShowingZoomPercentagePopup)
        {
            var message = StringExtensions.CombineWithPercentage(_tab.Zoom.Level.CurrentValue);
            _ = TooltipHelper.ShowTooltipMessageAsync(message, true,
                TopLevel.GetTopLevel(this) as MainWindow, TimeSpan.FromSeconds(1));
        }

        if (this.FindAncestorOfType<NavigableView>()?.HoverBar is not { } hoverBar)
        {
            return;
        }

        ZoomPreview.Margin = hoverBar.Opacity > 0
            ? new Thickness(0, 0, 25, hoverBar.Bounds.Height / 2 + 25)
            : new Thickness(0, 0, 25, 25);
    }

    /// <summary>
    /// How far this viewer is zoomed and where it looks, to hand to the tab's crop (ADR-0027).
    /// </summary>
    public ZoomView GetZoomView() =>
        ZoomView.From(ZoomPanControl.Scale, ZoomPanControl.ViewCenter, ImageRect());

    // Where the fitted image lies in the zoom control's child, or nothing before the first layout
    private Rect ImageRect() =>
        ZoomPanControl.Child is { } child && VisualExtensions.TranslatePoint((Visual)MainBorder, (Point)default, (Visual)child) is { } origin
            ? new Rect(origin, MainBorder.Bounds.Size)
            : default;

    /// <summary>
    /// Zooms in a step: narrows the sphere's view while it is open, else zooms the flat image as
    /// <see cref="CustomControls.Zoom.ZoomPanControl.ZoomIn"/> does.
    /// </summary>
    public void ZoomIn()
    {
        if (_tab.IsPanoramaOpen.Value)
        {
            Panorama.Viewport.Zoom(SphereZoomFactor(zoomIn: true));
            return;
        }

        ZoomPanControl.ZoomIn();
    }

    /// <summary>
    /// Zooms out a step: widens the sphere's view while it is open, else zooms the flat image as
    /// <see cref="ZoomPanControl.ZoomOut"/> does.
    /// </summary>
    public void ZoomOut()
    {
        if (_tab.IsPanoramaOpen.Value)
        {
            Panorama.Viewport.Zoom(SphereZoomFactor(zoomIn: false));
            return;
        }

        ZoomPanControl.ZoomOut();
    }

    /// <inheritdoc cref="ZoomPanControl.ZoomToFactor"/>
    public void ZoomToFactor(double factor, bool showsPreview = true) =>
        ZoomPanControl.ZoomToFactor(factor, showsPreview);

    /// <inheritdoc cref="ZoomPanControl.ResetZoom(bool)"/>
    public void ResetZoom(bool enableAnimations = true) =>
        ZoomPanControl.ResetZoom(enableAnimations);
    
    /// <inheritdoc cref="ZoomPanControl.ResetZoomSlim"/>
    public void ResetZoomSlim() =>
        ZoomPanControl.ResetZoomSlim();
    
    #endregion

    #region Image Transformation

    /// <summary>
    /// Whether an image is shown, so that turning or flipping it means something.
    /// </summary>
    public bool HasImage => MainImage.Source is not null;

    /// <inheritdoc/>
    public bool IsZoomed => ZoomPanControl.Scale is not 1.0;

    /// <summary>
    /// Animates the next change of the tab's flip, as the Flip Action does; resetting it on a new image does not.
    /// </summary>
    public void AnimateNextFlip() => _animatesNextFlip = true;

    /// <summary>
    /// Mirrors the image as its tab's Orientation asks. The rotation is bound in the view instead.
    /// </summary>
    private void ShowFlip()
    {
        // Posted, never invoked: a tab resets its Orientation on the thread that shows its next image, and only the
        // picture waits for this, not that thread
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(ShowFlip, DispatcherPriority.Send);
            return;
        }

        // Read when it runs, not when it was posted: a flip on the UI thread and a reset on the loading thread may
        // land in either order, and the one written last is the one to show
        var scaleX = _tab.Orientation.Current.CurrentValue.IsFlipped ? -1d : 1d;

        if (_flipTransform is null)
        {
            if (scaleX is 1)
            {
                return;
            }

            _flipTransform = new ScaleTransform();
            MainTransform.RenderTransform = _flipTransform;
        }

        _flipTransform.Transitions = _animatesNextFlip
            ? [new DoubleTransition { Property = ScaleTransform.ScaleXProperty, Duration = TimeSpan.FromSeconds(.2) }]
            : null;
        _animatesNextFlip = false;
        _flipTransform.ScaleX = scaleX;
    }
        
    #endregion

    public void Dispose()
    {
        ZoomPanControl.ScaleChanged -= OnScaleChanged;
        Panorama.ExitRequested -= OnPanoramaExitRequested;
        // Before the view is disposed, so an open sphere is hidden and the tab learns it is closed
        _session.Dispose();
        Panorama.Dispose();
        MainPanel.LayoutUpdated -= OnMotionPhotoBadgeAnchorChanged;
        MotionPhotoView.LayoutUpdated -= OnMotionPhotoBadgeAnchorChanged;
        SecondaryMotionPhotoView.LayoutUpdated -= OnMotionPhotoBadgeAnchorChanged;
        ImageScrollViewer.ScrollChanged -= OnMotionPhotoBadgeScrollChanged;
        MotionPhotoView.PlaybackStarted -= OnMotionPhotoPlaybackStarted;
        MotionPhotoView.PlaybackStopped -= OnMotionPhotoPlaybackStopped;
        MotionPhotoView.FirstFrameShown -= OnMotionPhotoFirstFrameShown;
        MotionPhotoView.Dispose();
        SecondaryMotionPhotoView.PlaybackStarted -= OnMotionPhotoPlaybackStarted;
        SecondaryMotionPhotoView.PlaybackStopped -= OnMotionPhotoPlaybackStopped;
        SecondaryMotionPhotoView.FirstFrameShown -= OnMotionPhotoFirstFrameShown;
        SecondaryMotionPhotoView.Dispose();
        _disposables.Dispose();
        
        GC.SuppressFinalize(this);
    }
}
