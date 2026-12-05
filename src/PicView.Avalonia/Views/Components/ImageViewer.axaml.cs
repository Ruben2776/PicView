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

public partial class ImageViewer : UserControl, IDisposable, INavigableContent
{
    private bool _isInitialized;
    private bool _isLoadedOnce;
    private DisposableBag _disposables;
    private ScaleTransform? _flipTransform;
    private bool _animatesNextFlip;
    private readonly TabViewModel _tab;

    /// <summary>The picture whose sphere the user closed, so it is not opened again by itself while it is shown.</summary>
    private string? _panoramaAutoOpenDeclined;

    /// <summary>Whether the sphere of the shown picture is being opened, to not ask for it twice while it loads.</summary>
    private bool _isOpeningPanorama;

    /// <summary>Cancels the copy of the shown picture into the sphere's texture while it runs.</summary>
    private CancellationTokenSource? _panoramaLoad;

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
            .Subscribe(_ => UpdateMotionPhotoBadgePositions(),
                DebugHelper.LogError(nameof(ImageViewer), nameof(OnLoaded)))
            .AddTo(ref _disposables);

        // The flip animates the RenderTransform of MainTransform without triggering layout
        Observable.EveryValueChanged<LayoutTransformControl, double>(MainTransform,
                transform => (transform.RenderTransform as ScaleTransform)?.ScaleX ?? 1d,
                mainWindow.FrameProvider)
            .Subscribe(_ => UpdateMotionPhotoBadgePositions(),
                DebugHelper.LogError(nameof(ImageViewer), nameof(OnLoaded)))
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
        ZoomPanControl.IsEnabled = false;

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

        ZoomPanControl.IsEnabled = !MotionPhotoView.IsPlaying && !SecondaryMotionPhotoView.IsPlaying;
    }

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

    public void TriggerScalingModeUpdate(bool invalidate) =>
        ImageControlHelper.TriggerScalingModeUpdate(MainImage, invalidate);

    #region Panorama

    /// <summary>Whether the shown image is open as a sphere, which turns the window's input into panorama input.</summary>
    public bool IsPanoramaActive => _panoramaLoad is not null || Panorama.IsVisible;

    /// <summary>Whether the shown image can be opened as a sphere.</summary>
    public bool CanShowPanorama => _tab.Model?.Panorama is not null;

    /// <summary>
    /// Opens the shown image as a sphere the view is turned inside of. Returns false, leaving the flat image
    /// in place, when the image is not a panorama or its pixels cannot be read.
    /// </summary>
    public async Task<bool> ShowPanoramaAsync()
    {
        if (Panorama.IsVisible)
        {
            return true;
        }

        _panoramaLoad?.Cancel();
        var cancellation = new CancellationTokenSource();
        _panoramaLoad = cancellation;
        _tab.SetPanoramaOpen(true);
        var opened = false;
        var model = _tab.Model;
        try
        {
            if (PanoramaShader.Effect is null)
            {
                return false;
            }

            // The sphere covers the whole area, so zooming and panning the picture underneath would only fight it
            ZoomPanControl.IsEnabled = false;
            PanoramaTexture? texture = null;
            try
            {
                texture = await PanoramaTextureLoader.LoadAsync(_tab, model, cancellation.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                // Closed, or the tab moved on, before the copy started
            }

            if (cancellation.IsCancellationRequested || !ReferenceEquals(_tab.Model, model) || texture is null)
            {
                texture?.Release();
                // A newer load disabled the picture's zooming for itself, and keeps it disabled
                if (ReferenceEquals(_panoramaLoad, cancellation))
                {
                    ZoomPanControl.IsEnabled = true;
                }

                return false;
            }

            Panorama.Show(texture);
            texture.Release();
            opened = true;
            return true;
        }
        finally
        {
            if (ReferenceEquals(_panoramaLoad, cancellation))
            {
                // Every way out that did not open the sphere, a throw included. A newer load keeps the flag on
                if (!opened)
                {
                    _tab.SetPanoramaOpen(false);
                }

                _panoramaLoad = null;
            }

            cancellation.Dispose();
        }
    }

    /// <summary>Closes the sphere, or stops it from opening, and gives the input back to the image.</summary>
    public void HidePanorama()
    {
        _panoramaLoad?.Cancel();
        _tab.SetPanoramaOpen(false);
        if (!IsPanoramaActive)
        {
            return;
        }

        Panorama.Hide();
        ZoomPanControl.IsEnabled = true;
    }

    /// <summary>Turns the view a step, as the arrow keys do.</summary>
    public void RotatePanorama(double yawDegrees, double pitchDegrees) =>
        Panorama.RotateStep(yawDegrees, pitchDegrees);

    /// <summary>Widens or narrows the view, as the wheel does.</summary>
    public void ZoomPanoramaBy(double wheelDelta) => Panorama.ZoomBy(wheelDelta);

    /// <summary>Looks straight ahead again.</summary>
    public void ResetPanoramaView() => Panorama.ResetView();

    /// <summary>Starts or stops the slow drift around the sphere.</summary>
    public void TogglePanoramaAutoRotate() => Panorama.ToggleAutoRotate();

    /// <summary>
    /// Closes the sphere when the tab shows another image, which is rarely a panorama too.
    /// May be called from any thread; UI work is marshalled to the UI thread.
    /// </summary>
    public void UpdatePanorama(TabViewModel tabViewModel)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            UpdatePanoramaOverlay(tabViewModel);
        }
        else
        {
            Dispatcher.UIThread.Post(() => UpdatePanoramaOverlay(tabViewModel));
        }
    }

    private void UpdatePanoramaOverlay(TabViewModel tabViewModel)
    {
        // Comparing blends a pair into one picture, which is not the sphere of either of them
        if (IsPanoramaActive && (tabViewModel.IsComparing.Value || tabViewModel.Model?.Panorama is null))
        {
            HidePanorama();
        }

        TryOpeningPanoramaByItself(tabViewModel);
    }

    /// <summary>
    /// Opens the shown picture as a sphere without being asked, when the setting that does that is on and the
    /// picture has the 2:1 shape of a panorama. Asked once per picture, so closing the sphere keeps it closed.
    /// </summary>
    private void TryOpeningPanoramaByItself(TabViewModel tabViewModel)
    {
        if (IsPanoramaActive || _isOpeningPanorama || tabViewModel.IsComparing.Value)
        {
            return;
        }

        var model = tabViewModel.Model;
        if (model?.Panorama is null ||
            !PanoramaAutoOpen.ShouldOpen(model.Panorama, Settings.UIProperties.AutoRecognizePanorama))
        {
            return;
        }

        var path = model.FileInfo?.FullName;
        if (path is not null && string.Equals(path, _panoramaAutoOpenDeclined, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // Not awaited: the caller is the tab that just showed the picture, which must not wait for the pixels to load
        _ = OpenPanoramaByItselfAsync();
    }

    private async Task OpenPanoramaByItselfAsync()
    {
        _isOpeningPanorama = true;
        try
        {
            await ShowPanoramaAsync().ConfigureAwait(true);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(ImageViewer), nameof(OpenPanoramaByItselfAsync), e);
        }
        finally
        {
            _isOpeningPanorama = false;
        }
    }

    private void OnPanoramaExitRequested(object? sender, EventArgs e)
    {
        ZoomPanControl.IsEnabled = true;
        _tab.SetPanoramaOpen(false);

        // Closing the sphere is a choice about this picture, which reopening it by itself would undo
        _panoramaAutoOpenDeclined = _tab.Model?.FileInfo?.FullName;
    }

    #endregion

    void INavigableContent.Magnify(PointerDeltaEventArgs e) =>
        ZoomPanControl.ZoomWithPointerWheelCore(e.Delta.Y > 0, e.GetPosition(this));

    Point INavigableContent.ZoomPointer(PointerEventArgs e) => e.GetPosition(ZoomPanControl);

    ZoomPreviewer? INavigableContent.ZoomPreview => ZoomPreview;

    Control? INavigableContent.DockedBar => null;

    bool INavigableContent.TakesPress(PointerPressedEventArgs e) => false;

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

    void IZoomScrollTarget.ZoomAt(bool zoomIn, Point pointer) =>
        ZoomPanControl.ZoomWithPointerWheelCore(zoomIn, pointer);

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
            vm.WindowSettings.IsScrollingEnabled.Subscribe(isScrolling =>
            {
                ImageScrollViewer.VerticalScrollBarVisibility = isScrolling ?
                    ScrollBarVisibility.Visible : ScrollBarVisibility.Disabled;
            }, DebugHelper.LogError(nameof(ImageViewer), nameof(InitializeImageTransformer))).AddTo(ref _disposables);
        }
        
        tab.Orientation.Current
            .Select(static orientation => orientation.IsFlipped)
            .DistinctUntilChanged()
            .Subscribe(_ => ShowFlip(),
            DebugHelper.LogError(nameof(ImageViewer), nameof(ShowFlip)))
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

    /// <inheritdoc cref="CustomControls.Zoom.ZoomPanControl.ZoomIn"/>
    public void ZoomIn() =>
        ZoomPanControl.ZoomIn();

    /// <inheritdoc cref="ZoomPanControl.ZoomOut"/>
    public void ZoomOut() =>
        ZoomPanControl.ZoomOut();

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
        _panoramaLoad?.Cancel();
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
