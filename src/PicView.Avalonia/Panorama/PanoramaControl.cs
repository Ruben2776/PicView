using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using PicView.Core.Panorama;

namespace PicView.Avalonia.Panorama;

/// <summary>
/// Shows a spherical panorama from the inside: drag to look around.
/// <para>
/// Each frame is drawn on the render thread by a <see cref="PanoramaDrawOperation"/>, whose shader reads the
/// <see cref="PanoramaTexture"/> the control was given, so turning the view only redraws it. While the view drifts or
/// coasts, one animation frame at a time is requested from the top level.
/// </para>
/// </summary>
public sealed class PanoramaControl : Control
{
    /// <summary>How far the view turns per pixel dragged, as a fraction of the view's own width.</summary>
    private const double DragSensitivity = 1.0;

    /// <summary>Degrees per second the view drifts at while roaming on its own.</summary>
    private const double AutoRotateSpeed = 4.5;

    /// <summary>How much of the turning speed is kept per 1/60 s after the pointer lets go.</summary>
    private const double InertiaDecay = 0.92;

    /// <summary>The turning speed below which the view stops coasting, in degrees per second.</summary>
    private const double InertiaStop = 6;

    /// <summary>The longest time one animation frame moves the view for, so a stalled frame does not make it jump.</summary>
    private const double MaxFrameSeconds = 0.1;

    private readonly Action<TimeSpan> _onAnimationFrame;

    private PanoramaTexture? _texture;

    private double _yaw;
    private double _pitch;
    private double _verticalFov = PanoramaGeometry.DefaultVerticalFov;
    private bool _fitFieldOfViewToAspect;

    private bool _isDragging;
    private Point _lastPointer;
    private ulong _lastPointerTimestamp;
    private double _yawVelocity;
    private double _pitchVelocity;

    private bool _frameRequested;
    private TimeSpan? _lastFrameTime;
    private bool _isAttached;

    public PanoramaControl()
    {
        ClipToBounds = true;
        Focusable = true;
        _onAnimationFrame = OnAnimationFrame;
    }

    /// <summary>Raised on the UI thread whenever the view turns, zooms or is replaced.</summary>
    public event EventHandler? ViewChanged;

    /// <summary>Whether the view drifts around on its own.</summary>
    public bool IsAutoRotating { get; private set; }

    /// <summary>The heading of the view in degrees, wrapped to <c>[0, 360)</c>.</summary>
    public double YawDegrees => PanoramaGeometry.WrapDegrees(_yaw);

    /// <summary>How wide the view is vertically, in degrees.</summary>
    public double VerticalFovDegrees => _verticalFov;

    /// <summary>A test hook: the animation frames requested from the top level that have not been called back yet.</summary>
    internal int PendingFrameRequests { get; private set; }

    private PanoramaCamera Camera => PanoramaCamera.FromDegrees(_yaw, _pitch, _verticalFov);

    /// <summary>Whether the view still turns on its own after the pointer let go of it.</summary>
    private bool IsCoasting =>
        !_isDragging && (Math.Abs(_yawVelocity) > InertiaStop || Math.Abs(_pitchVelocity) > InertiaStop);

    /// <summary>
    /// Shows <paramref name="texture"/>, opened towards the direction the camera recorded, if it did. The control takes
    /// its own reference to it.
    /// </summary>
    internal void SetTexture(PanoramaTexture texture)
    {
        var old = _texture;
        _texture = texture.Acquire();
        old?.Release();

        _yaw = texture.Info.PoseHeading;
        _pitch = PanoramaGeometry.ClampPitch(texture.Info.PosePitch);
        _yawVelocity = 0;
        _pitchVelocity = 0;
        // The field of view is fitted to the control's shape once it has one, in ArrangeOverride
        _fitFieldOfViewToAspect = true;

        InvalidateArrange();
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
        if (IsAutoRotating)
        {
            EnsureAnimating();
        }
    }

    /// <summary>Gives the sphere up, releasing the control's reference to its texture, and stops the view moving.</summary>
    internal void ClearTexture()
    {
        var old = _texture;
        _texture = null;
        old?.Release();

        IsAutoRotating = false;
        _isDragging = false;
        _yawVelocity = 0;
        _pitchVelocity = 0;
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Looks straight ahead at the camera's recorded heading again.</summary>
    public void ResetView()
    {
        if (_texture is null)
        {
            return;
        }

        _yaw = _texture.Info.PoseHeading;
        _pitch = PanoramaGeometry.ClampPitch(_texture.Info.PosePitch);
        _yawVelocity = 0;
        _pitchVelocity = 0;
        _fitFieldOfViewToAspect = true;
        InvalidateArrange();
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Turns the view by a step, as the arrow keys do.</summary>
    public void RotateStep(double yawDegrees, double pitchDegrees)
    {
        if (_texture is null)
        {
            return;
        }

        _yaw += yawDegrees;
        _pitch = PanoramaGeometry.ClampPitch(_pitch + pitchDegrees);
        _yawVelocity = 0;
        _pitchVelocity = 0;
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
        if (IsAutoRotating)
        {
            EnsureAnimating();
        }
    }

    /// <summary>
    /// Multiplies the vertical field of view by <paramref name="factor"/>: below one narrows the view (zooms in), above one widens it (zooms out).
    /// </summary>
    public void Zoom(double factor)
    {
        if (_texture is null || factor <= 0)
        {
            return;
        }

        _verticalFov = PanoramaGeometry.ClampVerticalFov(_verticalFov * factor);
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Widens or narrows the view to exactly <paramref name="degrees"/>.</summary>
    public void SetVerticalFieldOfView(double degrees)
    {
        if (_texture is null)
        {
            return;
        }

        _verticalFov = PanoramaGeometry.ClampVerticalFov(degrees);
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Starts or stops the slow drift around the sphere.</summary>
    public void ToggleAutoRotate()
    {
        IsAutoRotating = !IsAutoRotating;
        if (IsAutoRotating)
        {
            EnsureAnimating();
        }

        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_texture is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isDragging = true;
        _lastPointer = e.GetPosition(this);
        _lastPointerTimestamp = e.Timestamp;
        _yawVelocity = 0;
        _pitchVelocity = 0;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_isDragging || _texture is null)
        {
            return;
        }

        var position = e.GetPosition(this);
        var deltaX = position.X - _lastPointer.X;
        var deltaY = position.Y - _lastPointer.Y;
        _lastPointer = position;
        var milliseconds = e.Timestamp > _lastPointerTimestamp ? e.Timestamp - _lastPointerTimestamp : 0;
        _lastPointerTimestamp = e.Timestamp;

        if (Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        // Dragging the picture with the pointer: to the right shows what lies to the left, and down shows the sky
        var degreesPerPixel = _verticalFov / Bounds.Height * DragSensitivity;
        var yawDelta = -deltaX * degreesPerPixel;
        var pitchDelta = deltaY * degreesPerPixel;

        _yaw += yawDelta;
        _pitch = PanoramaGeometry.ClampPitch(_pitch + pitchDelta);

        // Remember the speed of the last movement so the view can coast when the pointer lets go
        var seconds = Math.Max(milliseconds, 1) / 1000.0;
        _yawVelocity = yawDelta / seconds;
        _pitchVelocity = pitchDelta / seconds;

        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_isDragging)
        {
            return;
        }

        _isDragging = false;
        e.Pointer.Capture(null);
        e.Handled = true;

        if (IsCoasting)
        {
            EnsureAnimating();
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (!_isDragging)
        {
            return;
        }

        // Taken away rather than let go of, so the view stops where it is
        _isDragging = false;
        _yawVelocity = 0;
        _pitchVelocity = 0;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_fitFieldOfViewToAspect && _texture is { } texture && finalSize is { Width: > 0, Height: > 0 })
        {
            // Open at the field of view the panorama was shot (or stitched) with, whatever the window's shape
            var horizontal = texture.Info.Source is PanoramaSource.AspectRatio
                ? 95
                : texture.Info.InitialHorizontalFov;
            _verticalFov = PanoramaGeometry.ClampVerticalFov(
                PanoramaGeometry.VerticalFovForHorizontal(horizontal, finalSize.Width / finalSize.Height));
            _fitFieldOfViewToAspect = false;
            ViewChanged?.Invoke(this, EventArgs.Empty);
        }

        return base.ArrangeOverride(finalSize);
    }

    public override void Render(DrawingContext context)
    {
        if (_texture is { } texture)
        {
            context.Custom(new PanoramaDrawOperation(new Rect(Bounds.Size), texture, Camera));
        }
    }

    /// <summary>Asks the top level for the next animation frame, unless one is already asked for.</summary>
    private void EnsureAnimating()
    {
        if (_frameRequested || TopLevel.GetTopLevel(this) is not { } topLevel)
        {
            return;
        }

        _frameRequested = true;
        _lastFrameTime = null;
        PendingFrameRequests++;
        topLevel.RequestAnimationFrame(_onAnimationFrame);
    }

    /// <summary>Moves the view by the time since the last frame, and asks for another while it still moves.</summary>
    private void OnAnimationFrame(TimeSpan time)
    {
        PendingFrameRequests--;
        _frameRequested = false;
        if (!_isAttached || _texture is null || (!IsAutoRotating && !IsCoasting))
        {
            return;
        }

        var seconds = _lastFrameTime is { } last ? Math.Clamp((time - last).TotalSeconds, 0, MaxFrameSeconds) : 0;

        // The pointer moves the view while it holds it, so neither the drift nor the coasting does
        if (!_isDragging && IsAutoRotating)
        {
            _yaw += AutoRotateSpeed * seconds;
        }

        if (IsCoasting)
        {
            _yaw += _yawVelocity * seconds;
            _pitch = PanoramaGeometry.ClampPitch(_pitch + _pitchVelocity * seconds);
            var decay = Math.Pow(InertiaDecay, seconds * 60);
            _yawVelocity *= decay;
            _pitchVelocity *= decay;
            if (_pitch is >= PanoramaGeometry.MaxPitchDegrees or <= -PanoramaGeometry.MaxPitchDegrees)
            {
                _pitchVelocity = 0;
            }
        }

        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
        if (IsAutoRotating || IsCoasting)
        {
            EnsureAnimating();
        }

        // After EnsureAnimating, which forgets the clock for a loop that starts anew, as this one does not
        _lastFrameTime = time;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        if (IsAutoRotating && _texture is not null)
        {
            EnsureAnimating();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _isAttached = false;
        _isDragging = false;
        _yawVelocity = 0;
        _pitchVelocity = 0;
        base.OnDetachedFromVisualTree(e);
    }
}
