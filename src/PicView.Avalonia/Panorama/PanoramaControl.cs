using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using PicView.Core.DebugTools;
using PicView.Core.Panorama;

namespace PicView.Avalonia.Panorama;

/// <summary>
/// Shows a spherical panorama from the inside: drag to look around, wheel to change how wide the view is.
/// <para>
/// Each frame is drawn by <see cref="PanoramaRenderer"/> into a buffer that is then shown through a
/// <see cref="WriteableBitmap"/>, the same way motion photo frames are shown, so it works on every
/// display stack and takes part in the normal Avalonia compositor. While the view is being dragged it
/// is drawn at a lower resolution and replaced by a sharp one once the dragging stops.
/// </para>
/// </summary>
public sealed class PanoramaControl : Control
{
    /// <summary>How far the view turns per pixel dragged, as a fraction of the view's own width.</summary>
    private const double DragSensitivity = 1.0;

    /// <summary>The resolution the view is drawn at while it is being moved, as a fraction of the sharp one.</summary>
    private const double InteractiveQuality = 0.5;

    /// <summary>How long after the last movement the sharp frame is drawn.</summary>
    private static readonly TimeSpan SharpeningDelay = TimeSpan.FromMilliseconds(140);

    /// <summary>Degrees per second the view drifts at while roaming on its own.</summary>
    private const double AutoRotateSpeed = 4.5;

    /// <summary>How much of the turning speed is kept per frame after the pointer lets go.</summary>
    private const double InertiaDecay = 0.92;

    /// <summary>The turning speed below which the view stops coasting, in degrees per second.</summary>
    private const double InertiaStop = 6;

    private readonly DispatcherTimer _motionTimer;
    private readonly DispatcherTimer _sharpenTimer;

    private PanoramaImageSource? _source;
    private byte[]? _frame;
    private WriteableBitmap? _bitmap;

    /// <summary>The size of the control the bitmap was last drawn for, so a resize redraws it.</summary>
    private Size _framedBounds;

    private double _yaw;
    private double _pitch;
    private double _verticalFov = PanoramaGeometry.DefaultVerticalFov;
    private bool _fitFieldOfViewToAspect;

    private bool _isDragging;
    private Point _lastPointer;
    private double _yawVelocity;
    private double _pitchVelocity;

    public PanoramaControl()
    {
        ClipToBounds = true;
        Focusable = true;

        _motionTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, OnMotionTick);
        _sharpenTimer = new DispatcherTimer(SharpeningDelay, DispatcherPriority.Background, OnSharpenTick);
    }

    /// <summary>Raised on the UI thread whenever the view turns, zooms or is replaced.</summary>
    public event EventHandler? ViewChanged;

    /// <summary>Whether the panorama is set and drawn.</summary>
    public bool HasSource => _source is not null;

    /// <summary>Whether the view drifts around on its own.</summary>
    public bool IsAutoRotating { get; private set; }

    /// <summary>The heading of the view in degrees, wrapped to <c>[0, 360)</c>.</summary>
    public double YawDegrees => PanoramaGeometry.WrapDegrees(_yaw);

    /// <summary>The elevation of the view in degrees.</summary>
    public double PitchDegrees => _pitch;

    /// <summary>How wide the view is vertically, in degrees.</summary>
    public double VerticalFovDegrees => _verticalFov;

    /// <summary>
    /// Shows <paramref name="source"/>, opened towards the direction the camera recorded, if it did.
    /// </summary>
    public void SetSource(PanoramaImageSource source)
    {
        _source = source;
        _yaw = source.Info.PoseHeading;
        _pitch = PanoramaGeometry.ClampPitch(source.Info.PosePitch);
        _fitFieldOfViewToAspect = true;
        StopMotion();

        RenderFrame(1.0);
    }

    /// <summary>Gives the sphere up, so its pixels can be collected.</summary>
    public void ClearSource()
    {
        StopMotion();
        _source = null;
        _frame = null;
        _bitmap?.Dispose();
        _bitmap = null;
        InvalidateVisual();
    }

    /// <summary>Looks straight ahead at the camera's recorded heading again.</summary>
    public void ResetView()
    {
        if (_source is null)
        {
            return;
        }

        _yaw = _source.Info.PoseHeading;
        _pitch = PanoramaGeometry.ClampPitch(_source.Info.PosePitch);
        _fitFieldOfViewToAspect = true;
        StopMotion();
        RenderFrame(0.5);
        ShowSharpFrame();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Turns the view by a step, as the arrow keys do.</summary>
    public void RotateStep(double yawDegrees, double pitchDegrees)
    {
        if (_source is null)
        {
            return;
        }

        _yaw += yawDegrees;
        _pitch = PanoramaGeometry.ClampPitch(_pitch + pitchDegrees);
        StopMotion();
        RenderFrame(InteractiveQuality);
        ShowSharpFrame();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Multiplies the vertical field of view by <paramref name="factor"/>: below one narrows the view (zooms in), above one widens it (zooms out).
    /// </summary>
    public void Zoom(double factor)
    {
        if (_source is null || factor <= 0)
        {
            return;
        }

        _verticalFov = PanoramaGeometry.ClampVerticalFov(_verticalFov * factor);
        RenderFrame(InteractiveQuality);
        ShowSharpFrame();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Widens or narrows the view to exactly <paramref name="degrees"/>.</summary>
    public void SetVerticalFieldOfView(double degrees)
    {
        if (_source is null)
        {
            return;
        }

        _verticalFov = PanoramaGeometry.ClampVerticalFov(degrees);
        RenderFrame(InteractiveQuality);
        ShowSharpFrame();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Starts or stops the slow drift around the sphere.</summary>
    public void ToggleAutoRotate()
    {
        IsAutoRotating = !IsAutoRotating;
        if (IsAutoRotating)
        {
            _motionTimer.Start();
        }
        else if (!_isDragging)
        {
            _motionTimer.Stop();
            ShowSharpFrame();
        }

        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Whether the view is drifting on its own.</summary>
    public void SetAutoRotate(bool value)
    {
        if (value != IsAutoRotating)
        {
            ToggleAutoRotate();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_source is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isDragging = true;
        _lastPointer = e.GetPosition(this);
        _yawVelocity = 0;
        _pitchVelocity = 0;
        _motionTimer.Stop();
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_isDragging || _source is null)
        {
            return;
        }

        var position = e.GetPosition(this);
        var deltaX = position.X - _lastPointer.X;
        var deltaY = position.Y - _lastPointer.Y;
        _lastPointer = position;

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
        _yawVelocity = yawDelta * 60;
        _pitchVelocity = pitchDelta * 60;

        RenderFrame(InteractiveQuality);
        // The sharp frame follows once the view stands still, even while the button is still down
        _sharpenTimer.Stop();
        _sharpenTimer.Start();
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

        if (Math.Abs(_yawVelocity) > InertiaStop || Math.Abs(_pitchVelocity) > InertiaStop)
        {
            _motionTimer.Start();
        }
        else
        {
            ShowSharpFrame();
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_isDragging)
        {
            _isDragging = false;
            ShowSharpFrame();
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_source is null)
        {
            return;
        }

        // Up on the wheel narrows the view, as it zooms in everywhere else
        Zoom(Math.Pow(0.85, e.Delta.Y));
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        if (Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        // The first frame waits for a size, which a panorama opened before layout does not have yet
        if (_source is not null && (_bitmap is null || FrameSizeMismatch()))
        {
            RenderFrame(1.0);
        }

        if (_bitmap is null)
        {
            context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
            return;
        }

        context.DrawImage(_bitmap, new Rect(_bitmap.Size), new Rect(Bounds.Size));
    }

    /// <summary>Whether the drawn frame is missing or was drawn for another size of the control.</summary>
    private bool FrameSizeMismatch() => _bitmap is null || Bounds.Size != _framedBounds;

    /// <summary>
    /// Draws the view now. <paramref name="quality"/> is the fraction of the control's own resolution it
    /// is drawn at: half while it moves, all of it once it stands still.
    /// </summary>
    private void RenderFrame(double quality)
    {
        if (_source is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        try
        {
            var aspect = Bounds.Width / Bounds.Height;
            if (_fitFieldOfViewToAspect && aspect > 0)
            {
                // Open at the field of view the panorama was shot (or stitched) with, whatever the window's shape
                var horizontal = _source.Info.Source is PanoramaSource.AspectRatio
                    ? 95
                    : _source.Info.InitialHorizontalFov;
                _verticalFov = PanoramaGeometry.ClampVerticalFov(
                    PanoramaGeometry.VerticalFovForHorizontal(horizontal, aspect));
                _fitFieldOfViewToAspect = false;
            }

            var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;
            var pixelWidth = Math.Max(2, (int)Math.Round(Bounds.Width * scaling * quality));
            var pixelHeight = Math.Max(2, (int)Math.Round(Bounds.Height * scaling * quality));
            EnsureFrameBuffers(pixelWidth, pixelHeight);

            var camera = PanoramaCamera.FromDegrees(_yaw, _pitch, _verticalFov);
            if (!PanoramaRenderer.Render(_source.Pixels, _source.Mapping, camera, _frame!, pixelWidth, pixelHeight))
            {
                return;
            }

            CopyFrameToBitmap(pixelWidth, pixelHeight);
            InvalidateVisual();
            ViewChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(PanoramaControl), nameof(RenderFrame), e);
        }
    }

    private void EnsureFrameBuffers(int pixelWidth, int pixelHeight)
    {
        _framedBounds = Bounds.Size;

        if (_bitmap is { } bitmap && bitmap.PixelSize.Width == pixelWidth && bitmap.PixelSize.Height == pixelHeight &&
            _frame is { Length: > 0 } frame && frame.Length == pixelWidth * pixelHeight * 4)
        {
            return;
        }

        _bitmap?.Dispose();
        _bitmap = new WriteableBitmap(new PixelSize(pixelWidth, pixelHeight), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Opaque);
        _frame = new byte[pixelWidth * pixelHeight * 4];
    }

    private unsafe void CopyFrameToBitmap(int pixelWidth, int pixelHeight)
    {
        if (_bitmap is null || _frame is null)
        {
            return;
        }

        using var framebuffer = _bitmap.Lock();
        var sourceRowBytes = pixelWidth * 4;
        fixed (byte* source = _frame)
        {
            var destination = (byte*)framebuffer.Address;
            if (framebuffer.RowBytes == sourceRowBytes)
            {
                Buffer.MemoryCopy(source, destination, (long)framebuffer.RowBytes * pixelHeight,
                    (long)sourceRowBytes * pixelHeight);
                return;
            }

            // The bitmap may pad its rows, so each one is copied on its own
            for (var y = 0; y < pixelHeight; y++)
            {
                Buffer.MemoryCopy(source + ((long)y * sourceRowBytes), destination + ((long)y * framebuffer.RowBytes),
                    framebuffer.RowBytes, sourceRowBytes);
            }
        }
    }

    /// <summary>Draws the sharp frame now and stops the timer that would have drawn it.</summary>
    private void ShowSharpFrame()
    {
        _sharpenTimer.Stop();
        RenderFrame(1.0);
    }

    private void OnSharpenTick(object? sender, EventArgs e)
    {
        _sharpenTimer.Stop();
        RenderFrame(1.0);
    }

    private void OnMotionTick(object? sender, EventArgs e)
    {
        if (_source is null)
        {
            _motionTimer.Stop();
            return;
        }

        var seconds = _motionTimer.Interval.TotalSeconds;

        if (_isDragging)
        {
            return;
        }

        if (IsAutoRotating)
        {
            _yaw += AutoRotateSpeed * seconds;
            RenderFrame(InteractiveQuality);
            return;
        }

        if (Math.Abs(_yawVelocity) <= InertiaStop && Math.Abs(_pitchVelocity) <= InertiaStop)
        {
            _motionTimer.Stop();
            ShowSharpFrame();
            return;
        }

        _yaw += _yawVelocity * seconds;
        _pitch = PanoramaGeometry.ClampPitch(_pitch + (_pitchVelocity * seconds));
        _yawVelocity *= InertiaDecay;
        _pitchVelocity *= InertiaDecay;

        if (_pitch is >= PanoramaGeometry.MaxPitchDegrees or <= -PanoramaGeometry.MaxPitchDegrees)
        {
            _pitchVelocity = 0;
        }

        RenderFrame(InteractiveQuality);
    }

    /// <summary>Stops the drift and the coasting, without drawing.</summary>
    private void StopMotion()
    {
        _yawVelocity = 0;
        _pitchVelocity = 0;
        _motionTimer.Stop();
        _sharpenTimer.Stop();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        StopMotion();
        IsAutoRotating = false;
        base.OnDetachedFromVisualTree(e);
    }
}



