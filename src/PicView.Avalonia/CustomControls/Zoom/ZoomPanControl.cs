using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using PicView.Avalonia.Input;
using PicView.Avalonia.UI;
using ZoomPreviewer = PicView.Avalonia.Views.Components.ZoomPreviewer;

namespace PicView.Avalonia.CustomControls.Zoom;

public class ZoomPanControl : Decorator
{
    #region Properties and Fields

    // Styled Properties
    public static readonly StyledProperty<double> DeadzoneToleranceProperty =
        AvaloniaProperty.Register<ZoomPanControl, double>(nameof(DeadzoneTolerance), 0.05);

    /// <summary>
    /// The tolerance range around 1.0 where zoom will snap to reset (1.0).
    /// For example, 0.05 means zoom values between 0.95 and 1.05 will snap to 1.0.
    /// </summary>
    public double DeadzoneTolerance
    {
        get => GetValue(DeadzoneToleranceProperty);
        set => SetValue(DeadzoneToleranceProperty, Math.Max(0, value));
    }

    public static readonly StyledProperty<ZoomPanHost> HostProperty =
        AvaloniaProperty.Register<ZoomPanControl, ZoomPanHost>(nameof(Host));

    /// <summary>
    /// The view this control zooms, which decides when a press pans (ADR-0027). Set before the control is attached.
    /// </summary>
    public ZoomPanHost Host
    {
        get => GetValue(HostProperty);
        set => SetValue(HostProperty, value);
    }

    public static readonly StyledProperty<double> WindowGrowthLimitProperty =
        AvaloniaProperty.Register<ZoomPanControl, double>(nameof(WindowGrowthLimit));

    /// <summary>
    /// The scale from which the window has stopped growing with the zoom, or 0 when the window does not follow the
    /// zoom (ADR-0047). A zoom step below it resizes the window, so it is applied at once, never animated.
    /// </summary>
    public double WindowGrowthLimit
    {
        get => GetValue(WindowGrowthLimitProperty);
        set => SetValue(WindowGrowthLimitProperty, value);
    }

    // Whether the Fit gave this control a size of its own, as it does while zoom resizes the window: then the child
    // keeps the size it asks for, at the control's origin, and the control's size is the area the zoom shows it in
    private bool HasViewportSize => !double.IsNaN(Width) && !double.IsNaN(Height);

    // Whether the last arrange was at a size the Fit gave. Read and written on the UI thread
    private bool _wasArrangedAtViewportSize;

    /// <summary>
    /// Whether the window follows the zoom and has not stopped growing, so the control shows the whole child however
    /// far it is zoomed (ADR-0047). The zoom previewer has nothing to show then.
    /// </summary>
    public bool ShowsWholeChildByWindowSize => WindowGrowthLimit > 0 && Scale <= WindowGrowthLimit;

    /// <summary>
    /// Whether Space, the crop's pan key, is down. Only the <see cref="ZoomPanHost.Crop"/> host follows it.
    /// </summary>
    public bool IsSpaceHeld { get; private set; }

    /// <summary>
    /// Whether alignment points are being picked, so a press is a point instead of a pan. Only the
    /// <see cref="ZoomPanHost.Comparison"/> host reads it.
    /// </summary>
    public bool IsAligning { get; set; }

    /// <summary>Raised when <see cref="IsSpaceHeld"/> changed, with the new value.</summary>
    public event Action<bool>? SpaceHeldChanged;

    // Transform Properties

    public double Scale { get; private set; } = 1.0;

    /// <summary>
    /// Raised after <see cref="Scale"/> changed, with the new scale, on the thread that changed it; the viewer
    /// reports it to its tab as the Zoom Factor (ADR-0016).
    /// </summary>
    public event Action<double>? ScaleChanged;

    /// <summary>
    /// Raised after the scale or the translation was applied to the child, so after a zoom and after each step of
    /// a pan. The crop keeps its selection in the part of the image the view then shows (ADR-0027).
    /// </summary>
    public event Action? ViewChanged;

    public double TranslateX { get; private set; }

    public double TranslateY { get; private set; }

    // Transform Objects (persistent for animations)
    private ScaleTransform? _scaleTransform;
    private TranslateTransform? _translateTransform;
    private TransformGroup? _transformGroup;

    public static readonly TimeSpan ZoomAnimationDuration = TimeSpan.FromSeconds(0.25);

    // Panning State
    private bool _isPanning;

    // The crop's pan key, fixed for now
    private const Key PanKey = Key.Space;
    private static readonly Cursor PanCursor = new(StandardCursorType.SizeAll);
    private bool _isInitialized;
    private bool _hasInputHandlers;
    private TopLevel? _keyTopLevel;
    private Point _panStartPointer;
    private Point _panStartTranslate;

    // UI Components
    public ZoomPreviewer? ZoomPreviewer;

    // Set by a zoom that asked for no preview, such as the double-click to 100%, until the next zoom or reset
    private bool _hidesPreview;

    #endregion

    #region Initialization and Lifecycle

    /// <summary>
    /// Starts the pointer handling for panning, and wires <paramref name="zoomPreviewer"/> when the host has one.
    /// </summary>
    public void Initialize(ZoomPreviewer? zoomPreviewer = null)
    {
        _isInitialized = true;
        if (TopLevel.GetTopLevel(this) is not null)
        {
            AddInputHandlers();
        }

        if (zoomPreviewer is null)
        {
            return;
        }

        zoomPreviewer.SetZoomPanControl(this);
        ZoomPreviewer = zoomPreviewer;
    }

    // Added on every attach and removed on every detach, so a view that is shown again still pans
    private void AddInputHandlers()
    {
        if (_hasInputHandlers)
        {
            return;
        }

        _hasInputHandlers = true;
        AddHandler(PointerPressedEvent, HandleResetZoomOrStartPanning, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, HandlePanning, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, StopPanning, RoutingStrategies.Tunnel);

        if (Host is not ZoomPanHost.Crop || TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }

        // The window has the keyboard, not this control; handled keys count too, since Space is only watched here
        _keyTopLevel = topLevel;
        topLevel.AddHandler(KeyDownEvent, OnTopLevelKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
        topLevel.AddHandler(KeyUpEvent, OnTopLevelKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);
        if (topLevel is Window window)
        {
            window.Deactivated += OnWindowDeactivated;
        }
    }

    private void RemoveInputHandlers()
    {
        if (!_hasInputHandlers)
        {
            return;
        }

        _hasInputHandlers = false;
        RemoveHandler(PointerPressedEvent, HandleResetZoomOrStartPanning);
        RemoveHandler(PointerMovedEvent, HandlePanning);
        RemoveHandler(PointerReleasedEvent, StopPanning);

        if (_keyTopLevel is { } topLevel)
        {
            topLevel.RemoveHandler(KeyDownEvent, OnTopLevelKeyDown);
            topLevel.RemoveHandler(KeyUpEvent, OnTopLevelKeyUp);
            if (topLevel is Window window)
            {
                window.Deactivated -= OnWindowDeactivated;
            }

            _keyTopLevel = null;
        }

        OnWindowDeactivated();
    }

    private void OnTopLevelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is PanKey)
        {
            SetSpaceHeld(true);
        }
    }

    private void OnTopLevelKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key is PanKey)
        {
            SetSpaceHeld(false);
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e) => OnWindowDeactivated();

    /// <summary>
    /// Forgets Space and ends a pan, since a window that lost the keyboard will not see the key released.
    /// </summary>
    internal void OnWindowDeactivated()
    {
        _isPanning = false;
        SetSpaceHeld(false);
    }

    private void SetSpaceHeld(bool held)
    {
        if (IsSpaceHeld == held)
        {
            return;
        }

        IsSpaceHeld = held;
        Cursor = held ? PanCursor : null;
        SpaceHeldChanged?.Invoke(held);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        if (_isInitialized)
        {
            AddInputHandlers();
        }

        // Show preview window when attached, which is for a zoomed view only: a view shown again unzoomed, as
        // after a crop, has nothing to preview
        if (ZoomPreviewer is not { IsVisible: false } || Scale <= 1 || _hidesPreview)
        {
            return;
        }

        ZoomPreviewer.SetVisible();
        UpdatePreviewWindow();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!HasViewportSize || Child is null)
        {
            return base.MeasureOverride(availableSize);
        }

        // The child is the image at its fitted size, larger than the control while zoomed out
        Child.Measure(Size.Infinity);
        return availableSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (HasViewportSize && Child is not null)
        {
            _wasArrangedAtViewportSize = true;
            Child.Arrange(new Rect(Child.DesiredSize));

            // The control took a new size for the zoom, so the image is placed in it again: centered while it fits
            // (Bounds is the old size until this returns). At once, also after an animated step inside a window
            // that had stopped growing, whose transitions are still set
            SetTransitions(false);
            PlaceAfterResize(finalSize);
            UpdateChildTransform();
            return finalSize;
        }

        if (_wasArrangedAtViewportSize)
        {
            // The Fit took its size back, as when the setting or AutoFit turns off while zoomed: the child fills
            // the control again, and the image is placed in the size the control has now
            _wasArrangedAtViewportSize = false;
            var arranged = base.ArrangeOverride(finalSize);
            SetTransitions(false);
            PlaceAfterResize(finalSize);
            UpdateChildTransform();
            return arranged;
        }

        if (!_isPanning)
        {
            return base.ArrangeOverride(finalSize);
        }

        // After layout, ensure transforms are constrained
        ConstrainTranslationToBounds();
        UpdateChildTransform();

        return base.ArrangeOverride(finalSize);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // Arranged again when the Fit takes its size back, since the child then fills the control as before
        if (change.Property == WidthProperty || change.Property == HeightProperty)
        {
            InvalidateMeasure();
            InvalidateArrange();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        RemoveInputHandlers();

        base.OnDetachedFromVisualTree(e);
    }

    #endregion

    #region Public Zoom API

    /// <summary>
    /// Handles zooming functionality using the mouse pointer wheel. Zooms in or out based on the scroll direction.
    /// </summary>
    /// <param name="e">The event arguments containing details about the pointer wheel input.</param>
    public void ZoomWithPointerWheel(PointerWheelEventArgs e) =>
        ZoomWithPointerWheelCore(e.Delta.Y > 0, e.GetPosition(this));

    /// <inheritdoc cref="ZoomWithPointerWheel(PointerWheelEventArgs)"/>
    public void ZoomWithPointerWheel(PointerDeltaEventArgs e) =>
        ZoomWithPointerWheelCore(e.Delta.Y > 0, e.GetPosition(this));

    /// <summary>
    /// Zooms in the content by increasing the scale based on the specified multiplier.
    /// Updates the zoom level and optionally animates the zoom effect while focusing on a specific point.
    /// </summary>
    /// <param name="multiplier">The factor by which the scale is increased. Defaults to 1.2.</param>
    /// <param name="zoomAtCursorPoint">The point to zoom around. Defaults to the center if null.</param>
    public void ZoomIn(double multiplier = 1.2, Point? zoomAtCursorPoint = null)
    {
        var center = zoomAtCursorPoint ?? CenterPoint();
        var targetScale = Scale * multiplier;

        ZoomBy(targetScale, Settings.Zoom.IsZoomAnimated, center);
    }

    /// <summary>
    /// Zooms out the view by a specified multiplier, applying deadzone logic
    /// and animation if enabled.
    /// </summary>
    /// <param name="multiplier">The factor by which to decrease the zoom level. For example, a multiplier of 1/1.2 reduces the scale.</param>
    public void ZoomOut(double multiplier = 1.0 / 1.2)
    {
        var center = CenterPoint();
        var targetScale = Scale * multiplier;

        ZoomBy(targetScale, Settings.Zoom.IsZoomAnimated, center);
    }

    /// <summary>
    /// Zooms around the center to exactly <paramref name="factor"/>, as a zoom preset does: past the deadzone that
    /// snaps a nearby scale back to 1, but never below 1 while zooming out is avoided.
    /// </summary>
    public void ZoomToFactor(double factor, bool showsPreview = true)
    {
        if (Child == null || double.IsNaN(factor) || double.IsInfinity(factor) || factor <= 0)
        {
            return;
        }

        _hidesPreview = !showsPreview;
        if (_hidesPreview)
        {
            ZoomPreviewer?.SetInvisible();
        }

        if (Settings.Zoom.AvoidZoomingOut && factor < 1)
        {
            factor = 1.0;
        }

        if (factor is 1.0)
        {
            ZoomPreviewer?.IsVisible = false;
        }

        SetTransitionsAndScale(factor, CenterPoint(), Settings.Zoom.IsZoomAnimated);
    }

    /// <summary>
    /// Resets the zoom level to its default state. Optionally allows enabling animations during the reset process.
    /// </summary>
    /// <param name="animated">Determines whether the reset should be animated.</param>
    public void ResetZoom(bool animated)
    {
        if (Child == null)
        {
            return;
        }

        // A reset hides the preview, and the next zoom shows it as usual
        _hidesPreview = false;
        ZoomPreviewer?.IsVisible = false;
        SetTransitionsAndScale(1.0, CenterPoint(), animated);
        if (IsUnrestricted)
        {
            // Nothing keeps a dragged image in place, so the scale alone would not bring it back to the center
            CenterChild();
            UpdateChildTransform();
        }

        if (TopLevel.GetTopLevel(this) is MainWindow mainWindow)
        {
            TooltipHelper.HideTooltipMessage(mainWindow);
        }
    }

    /// <summary>
    /// Used to quickly reset the zoom, I.E, when changing picture.
    /// </summary>
    public void ResetZoomSlim()
    {
        // A reset hides the preview, and the next zoom shows it as usual
        _hidesPreview = false;
        ZoomPreviewer?.SetInvisible();
        // A dragged image is placed again even at 1, as when unrestricted panning was turned off after the drag
        if (Scale is 1.0 && !IsUnrestricted && !IsOutsideBounds())
        {
            return;
        }
        SetTransitions(false);
        SetScale(1.0);
        TranslateX = 0;
        TranslateY = 0;
        SetScaleImmediate(1.0, CenterPoint());
        if (IsUnrestricted)
        {
            CenterChild();
            UpdateChildTransform();
        }
    }

    /// <summary>
    /// Sets the scale of the control immediately, optionally focusing the scaling around a specific point.
    /// Updates the internal zoom level and applies the necessary transformations to the child element.
    /// </summary>
    /// <param name="newScale">The new scale value to apply.</param>
    /// <param name="around">The point around which the scaling should occur. If null, the scaling is applied around the center of the control.</param>
    public void SetScaleImmediate(double newScale, Point? around = null)
    {
        if (double.IsNaN(newScale) || double.IsInfinity(newScale))
        {
            return;
        }

        var center = around ?? CenterPoint();
        ApplyScaleAroundPoint(newScale, center);
        ConstrainTranslationToBounds();
        UpdateChildTransform();
    }

    internal bool PanWithWheel(double deltaX)
    {
        if (IsAligning || (Math.Abs(Scale) <= 1.0001 && !IsUnrestricted))
        {
            return false;
        }

        // As in the compare bar, a notch scrolls 50 logical pixels. The image moves opposite the scroll offset.
        const double wheelStep = 50;
        SetConstrainedTranslation(TranslateX + deltaX * wheelStep, TranslateY);
        return true;
    }

    /// <summary>
    /// Sets translation values and ensures they are constrained to bounds.
    /// This method should be used by external controls (like <see cref="Views.Components.ZoomPreviewer"/>) to ensure consistent behavior.
    /// </summary>
    public void SetConstrainedTranslation(double translateX, double translateY)
    {
        TranslateX = translateX;
        TranslateY = translateY;
        ConstrainTranslationToBounds();
        UpdateChildTransform();
    }

    /// <summary>The child-space point shown at the centre of the control.</summary>
    public Point ViewCenter =>
        new((Bounds.Width / 2.0 - TranslateX) / Scale, (Bounds.Height / 2.0 - TranslateY) / Scale);

    /// <summary>The child-space rectangle the control shows.</summary>
    public Rect VisibleChildRect =>
        new(-TranslateX / Scale, -TranslateY / Scale, Bounds.Width / Scale, Bounds.Height / Scale);

    /// <summary>
    /// Shows the child at <paramref name="scale"/> with <paramref name="center"/>, a child-space point, at the
    /// center of the control as far as the bounds allow, without animation. Takes a view from another control.
    /// </summary>
    public void ShowChildAt(double scale, Point center)
    {
        if (Child is null || double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0)
        {
            return;
        }

        SetTransitions(false);
        SetScale(scale);
        var middle = CenterPoint();
        TranslateX = middle.X - scale * center.X;
        TranslateY = middle.Y - scale * center.Y;
        ConstrainTranslationToBounds();
        UpdateChildTransform();
    }

    #endregion

    #region Panning Event Handlers

    private void HandleResetZoomOrStartPanning(object? sender, PointerPressedEventArgs e)
    {
        if (Child == null)
        {
            return;
        }

        // Interactive children (e.g. the motion photo play badge) handle their own clicks;
        // starting a pan here would capture the pointer and swallow their click.
        if (e.Source is Button)
        {
            return;
        }

        var isCrop = Host is ZoomPanHost.Crop;
        if (!isCrop)
        {
            // Panning shouldn't happen when moving the window by holding shift
            if (e.KeyModifiers == KeyModifiers.Shift)
            {
                return;
            }

            // While aligning, a quick second point is not a double-click that resets the zoom
            if (ImageViewerClickBehavior.IsDoubleClick(e.ClickCount) && Settings.UIProperties.DoubleClickBehavior is 1 &&
                !(Host is ZoomPanHost.Comparison && IsAligning))
            {
                ResetZoom(Settings.Zoom.IsZoomAnimated);
                return;
            }
        }

        var p = e.GetPosition(this);
        if (!StartsPan(Host, e.GetCurrentPoint(this).Properties.IsLeftButtonPressed, Scale, e.KeyModifiers,
                IsSpaceHeld, IsAligning, IsUnrestricted))
        {
            return;
        }

        // In the crop the same press would otherwise move or resize the selection
        e.Handled = isCrop;

        // Animated panning feels off, should disable it
        SetTransitions(false);

        _isPanning = true;
        _panStartPointer = p;
        _panStartTranslate = new Point(TranslateX, TranslateY);
        e.Pointer.Capture(this);
    }

    private void HandlePanning(object? sender, PointerEventArgs e)
    {
        if (!_isPanning || Child == null)
        {
            return;
        }

        // Panning shouldn't happen when moving the window by holding shift
        if (e.KeyModifiers is KeyModifiers.Shift)
        {
            return;
        }

        var p = e.GetPosition(this);
        var delta = p - _panStartPointer;

        // delta is in control coordinates; we need to convert that into translate change respecting rotation/scale
        // Given we compose transforms as: Result = Translate + Rotate( Scale * childPoint )
        // The translate we manipulate is in control coordinates directly, so we can add the delta to it,
        // but rotation means dragging direction should rotate together (so we rotate delta by -Rotation to convert?)
        // Simpler and correct: update TranslateX/Y by delta (works because translate is last transform).
        var newTx = _panStartTranslate.X + delta.X;
        var newTy = _panStartTranslate.Y + delta.Y;

        TranslateX = newTx;
        TranslateY = newTy;

        ConstrainTranslationToBounds();
        UpdateChildTransform();
    }

    /// <summary>
    /// Whether a press starts a pan: a left press on an image zoomed in, which in the viewer is not a press with
    /// Shift alone, in the crop needs Space held, and in the comparison is not made while aligning. With
    /// <paramref name="isUnrestricted"/>, outside the crop, the image need not be zoomed in.
    /// </summary>
    internal static bool StartsPan(ZoomPanHost host, bool isLeftPressed, double scale, KeyModifiers modifiers,
        bool isSpaceHeld, bool isAligning = false, bool isUnrestricted = false)
    {
        if (!isLeftPressed)
        {
            return false;
        }

        var isZoomedIn = Math.Abs(scale) > 1.0001;
        if (!isZoomedIn && (!isUnrestricted || host is ZoomPanHost.Crop))
        {
            return false;
        }

        if (host is ZoomPanHost.Crop)
        {
            return isSpaceHeld;
        }

        if (host is ZoomPanHost.Comparison && isAligning)
        {
            return false;
        }

        return modifiers != KeyModifiers.Shift;
    }

    private void StopPanning(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isPanning)
        {
            return;
        }

        _isPanning = false;
        e.Pointer.Capture(null);
    }

    #endregion

    #region Internal Zoom Logic

    public void ZoomWithPointerWheelCore(bool isZoomIn, Point pos)
    {
        var step = isZoomIn ? Settings.Zoom.ZoomSpeed : -Math.Abs(Settings.Zoom.ZoomSpeed);
        ZoomBy(Math.Max(0.09, Scale + step), Settings.Zoom.IsZoomAnimated, pos);
    }

    /// <summary>
    /// Adjusts the zoom level to the specified target scale. Optionally, applies animation and centers the zoom at the provided point.
    /// </summary>
    /// <param name="targetScale">The desired target scale for zooming.</param>
    /// <param name="animated">Indicates whether the zoom transition should be animated.</param>
    /// <param name="zoomAtPoint">The point at which the zoom should be centered (optional).</param>
    private void ZoomBy(double targetScale, bool animated = true, Point? zoomAtPoint = null)
    {
        _hidesPreview = false;
        var center = zoomAtPoint ?? CenterPoint();

        if (Settings.Zoom.AvoidZoomingOut && targetScale < 1)
        {
            targetScale = 1.0;
        }

        // Apply deadzone logic
        const double resetZoom = 1.0;
        var lowerBound = resetZoom - DeadzoneTolerance;
        var upperBound = resetZoom + DeadzoneTolerance;

        // Check if target scale is within deadzone
        if (targetScale >= lowerBound && targetScale <= upperBound)
        {
            targetScale = resetZoom;

            ZoomPreviewer?.IsVisible = false;
        }

        SetTransitionsAndScale(targetScale, center, animated);
    }

    private void SetTransitionsAndScale(double targetScale, Point center, bool animated)
    {
        // The crop's overlay follows the reported scale, which is the target at once, so its zoom is never animated
        SetTransitions(animated && Host is not ZoomPanHost.Crop &&
                       !ResizesWindow(Scale, targetScale, WindowGrowthLimit));
        SetScaleImmediate(targetScale, center);
    }

    /// <summary>
    /// Whether a zoom from <paramref name="fromScale"/> to <paramref name="toScale"/> resizes the window: it does
    /// while the window follows the zoom and either scale is below <paramref name="growthLimit"/>, the scale from
    /// which the window has stopped growing; 0 when it does not follow the zoom.
    /// </summary>
    internal static bool ResizesWindow(double fromScale, double toScale, double growthLimit) =>
        growthLimit > 0 && Math.Min(fromScale, toScale) < growthLimit;

    /// <summary>
    /// Applies the scale change so that the child point under `controlPoint` remains fixed in control coordinates.
    /// Transform order used: Result = Translate + Scale * childPoint.
    /// </summary>
    private void ApplyScaleAroundPoint(double newScale, Point controlPoint)
    {
        if (Child == null)
        {
            return;
        }

        var s = Scale;
        if (Math.Abs(s - newScale) < 1e-9)
        {
            return;
        }

        var px = (controlPoint.X - TranslateX) / s;
        var py = (controlPoint.Y - TranslateY) / s;

        var newTx = controlPoint.X - newScale * px;
        var newTy = controlPoint.Y - newScale * py;

        SetScale(newScale);
        TranslateX = newTx;
        TranslateY = newTy;
    }

    /// <summary>
    /// The one place that sets <see cref="Scale"/>, so every change raises <see cref="ScaleChanged"/> once.
    /// </summary>
    private void SetScale(double scale)
    {
        if (scale == Scale)
        {
            return;
        }

        Scale = scale;
        ScaleChanged?.Invoke(scale);
    }

    /// <summary>
    /// Applies the RenderTransform on the child according to current properties.
    /// Transform order: Scale (including flipping) -> Rotate -> Translate.
    /// </summary>
    private void UpdateChildTransform()
    {
        if (Child == null)
        {
            return;
        }

        // Initialize transforms only once
        if (_transformGroup == null)
        {
            _scaleTransform = new ScaleTransform();
            _translateTransform = new TranslateTransform();

            _transformGroup = new TransformGroup();
            _transformGroup.Children.Add(_scaleTransform);
            _transformGroup.Children.Add(_translateTransform);

            Child.RenderTransform = _transformGroup;
            Child.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute);
        }

        // Update the properties of the existing transform objects
        // This is what makes animations work!
        _scaleTransform.ScaleX = Scale;
        _scaleTransform.ScaleY = Scale;
        _translateTransform.X = TranslateX;
        _translateTransform.Y = TranslateY;

        // Update preview window after transform change
        UpdatePreviewWindow();

        ViewChanged?.Invoke();
    }

    /// <summary>
    /// Mirrors the scale and translation from <paramref name="source"/> without raising <see cref="ViewChanged"/>.
    /// </summary>
    public void SyncTransformFrom(ZoomPanControl source)
    {
        if (Child == null)
        {
            return;
        }

        SetTransitions(false);
        SetScale(source.Scale);
        TranslateX = source.TranslateX;
        TranslateY = source.TranslateY;

        if (_transformGroup == null)
        {
            _scaleTransform = new ScaleTransform();
            _translateTransform = new TranslateTransform();
            _transformGroup = new TransformGroup();
            _transformGroup.Children.Add(_scaleTransform);
            _transformGroup.Children.Add(_translateTransform);
            Child.RenderTransform = _transformGroup;
            Child.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute);
        }

        if (_scaleTransform is not null && _translateTransform is not null)
        {
            _scaleTransform.ScaleX = Scale;
            _scaleTransform.ScaleY = Scale;
            _translateTransform.X = TranslateX;
            _translateTransform.Y = TranslateY;
        }
    }

    private void SetTransitions(bool isAnimated)
    {
        if (_scaleTransform == null || _translateTransform == null)
        {
            // Transforms not yet initialized
            return;
        }

        if (!isAnimated)
        {
            _scaleTransform.Transitions = null;
            _translateTransform.Transitions = null;
        }
        else
        {
            // Apply transitions to the persistent transform objects
            _scaleTransform.Transitions ??=
            [
                new DoubleTransition
                {
                    Property = ScaleTransform.ScaleXProperty,
                    Duration = ZoomAnimationDuration
                },

                new DoubleTransition
                {
                    Property = ScaleTransform.ScaleYProperty,
                    Duration = ZoomAnimationDuration
                }
            ];

            _translateTransform.Transitions ??=
            [
                new DoubleTransition
                {
                    Property = TranslateTransform.XProperty,
                    Duration = ZoomAnimationDuration
                },

                new DoubleTransition
                {
                    Property = TranslateTransform.YProperty,
                    Duration = ZoomAnimationDuration
                }
            ];
        }
    }

    /// <summary>
    /// Ensures the transformed child covers the control area (i.e. prevents panning away until whitespace appears).
    /// </summary>
    private void ConstrainTranslationToBounds() => ConstrainTranslationToBounds(Bounds.Size);

    private void ConstrainTranslationToBounds(Size controlSize)
    {
        if (!IsUnrestricted)
        {
            ClampTranslation(controlSize);
        }
    }

    private void ClampTranslation(Size controlSize)
    {
        if (TryGetClampedTranslation(controlSize, out var clamped))
        {
            TranslateX = clamped.X;
            TranslateY = clamped.Y;
        }
    }

    /// <summary>
    /// Whether the image sits where the bounds would not keep it.
    /// </summary>
    private bool IsOutsideBounds() =>
        TryGetClampedTranslation(Bounds.Size, out var clamped) &&
        (!clamped.X.Equals(TranslateX) || !clamped.Y.Equals(TranslateY));

    /// <summary>
    /// Places the image again after the control changed size for the zoom. While the window shows all of the image,
    /// it is the image's frame, so each axis is centered while it fits and kept inside it otherwise, as when
    /// restricted. Past that, an unrestricted image keeps the point shown at the center of the control.
    /// </summary>
    private void PlaceAfterResize(Size finalSize)
    {
        if (!IsUnrestricted || ShowsWholeChildByWindowSize)
        {
            ClampTranslation(finalSize);
            return;
        }

        // Bounds is the old size until the arrange returns
        TranslateX += (finalSize.Width - Bounds.Width) / 2.0;
        TranslateY += (finalSize.Height - Bounds.Height) / 2.0;
    }

    /// <summary>
    /// The translation that keeps the scaled child covering the control: centered on an axis where it fits, and with
    /// no gap at either edge where it is larger.
    /// </summary>
    private bool TryGetClampedTranslation(Size controlSize, out Point clamped)
    {
        clamped = default;
        if (!TryGetChildSize(out var childSize))
        {
            return false;
        }

        // Without rotation, the scaled content bounds are straightforward
        var scaledWidth = childSize.Width * Scale;
        var scaledHeight = childSize.Height * Scale;

        var controlWidth = controlSize.Width;
        var controlHeight = controlSize.Height;

        var desiredTx = TranslateX;
        var desiredTy = TranslateY;

        // Horizontal
        if (scaledWidth <= controlWidth)
        {
            // Center horizontally if content is smaller than control
            desiredTx = (controlWidth - scaledWidth) / 2.0;
        }
        else
        {
            // Constrain to prevent showing whitespace
            // Left edge: TranslateX should be <= 0
            if (desiredTx > 0)
            {
                desiredTx = 0;
            }

            // Right edge: TranslateX + scaledWidth should be >= controlWidth
            if (desiredTx + scaledWidth < controlWidth)
            {
                desiredTx = controlWidth - scaledWidth;
            }
        }

        // Vertical
        if (scaledHeight <= controlHeight)
        {
            // Center vertically if content is smaller than control
            desiredTy = (controlHeight - scaledHeight) / 2.0;
        }
        else
        {
            // Constrain to prevent showing whitespace
            // Top edge: TranslateY should be <= 0
            if (desiredTy > 0)
            {
                desiredTy = 0;
            }

            // Bottom edge: TranslateY + scaledHeight should be >= controlHeight
            if (desiredTy + scaledHeight < controlHeight)
            {
                desiredTy = controlHeight - scaledHeight;
            }
        }

        clamped = new Point(desiredTx, desiredTy);
        return true;
    }

    /// <summary>
    /// Whether panning leaves the image where it is dragged, at any scale, as the setting asks; the crop always keeps
    /// the image inside its bounds.
    /// </summary>
    private bool IsUnrestricted => Settings.Zoom.IsPanningUnrestricted && Host is not ZoomPanHost.Crop;

    /// <summary>
    /// Centers the scaled child in the control, as the bounds do while panning is restricted.
    /// </summary>
    private void CenterChild()
    {
        if (!TryGetChildSize(out var childSize))
        {
            return;
        }

        TranslateX = (Bounds.Width - childSize.Width * Scale) / 2.0;
        TranslateY = (Bounds.Height - childSize.Height * Scale) / 2.0;
    }

    /// <summary>
    /// The child's size in local coordinates, falling back to its desired size before it is arranged.
    /// </summary>
    private bool TryGetChildSize(out Size childSize)
    {
        childSize = default;
        if (Child == null)
        {
            return false;
        }

        childSize = Child.Bounds.Size;
        if (childSize.Width <= 0 || childSize.Height <= 0 || double.IsNaN(childSize.Width) ||
            double.IsNaN(childSize.Height))
        {
            childSize = Child.DesiredSize;
        }

        return childSize.Width > 0 && childSize.Height > 0;
    }

    #endregion

    #region Utility Methods

    private void UpdatePreviewWindow()
    {
        // Hidden for the zoom that asked for no preview, panning included, until the next zoom that shows it
        if (ZoomPreviewer is null || _hidesPreview)
        {
            return;
        }

        // Update visibility based on zoom state
        ZoomPreviewer.UpdateVisibility();

        // Update viewport rectangle
        ZoomPreviewer.UpdateViewportRect();
    }

    private Point CenterPoint() => new(Bounds.Width / 2.0, Bounds.Height / 2.0);

    #endregion
}