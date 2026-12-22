using PicView.Core.DebugTools;
using PicView.Core.ImageTransformations;
using PicView.Core.Sizing;
using PicView.Core.ToolWindows;
using R3;

namespace PicView.Core.ViewModels;

/// <summary>
/// A tab's open crop. Its selection is held as a whole-pixel rectangle of the image as shown (turned and flipped by
/// the tab's Orientation), the one truth, and the values the crop surface draws are derived from it through the tab's
/// Fit Scale (ADR-0027, ADR-0028). A drag or a preset sets the selection, which follows the tab's Orientation.
/// </summary>
public class CropViewModel : IDisposable
{
    /// <summary>
    /// The aspect ratio presets the crop offers, in the order they are shown, for <see cref="ApplyAspectRatio"/>.
    /// </summary>
    public static readonly (uint Across, uint Down)[] AspectRatios =
    [
        (1, 1), (5, 4), (4, 5),
        (4, 3), (3, 2), (16, 9),
        (3, 4), (2, 3), (9, 16)
    ];

    private readonly TabZoom _zoom;
    private PixelArea? _presetBounds;
    private readonly uint _sourcePixelWidth;
    private readonly uint _sourcePixelHeight;
    private readonly Subject<Unit> _turned = new();
    private readonly IDisposable? _orientationSubscription;
    private readonly BindableReactiveProperty<double> _shownWidth = new();
    private readonly BindableReactiveProperty<double> _shownHeight = new();
    private readonly BindableReactiveProperty<int> _pixelX = new();
    private readonly BindableReactiveProperty<int> _pixelY = new();
    private readonly BindableReactiveProperty<uint> _pixelSelectionWidth = new();
    private readonly BindableReactiveProperty<uint> _pixelSelectionHeight = new();
    private readonly BindableReactiveProperty<double> _selectionX = new();
    private readonly BindableReactiveProperty<double> _selectionY = new();
    private readonly BindableReactiveProperty<double> _selectionWidth = new();
    private readonly BindableReactiveProperty<double> _selectionHeight = new();
    private readonly BindableReactiveProperty<int> _lockedPreset = new(-1);

    /// <param name="zoom">The tab's zoom, whose Fit Scale the crop area is drawn at.</param>
    /// <param name="imagePixelWidth">The width of the unturned source image, in pixels.</param>
    /// <param name="imagePixelHeight">The height of the unturned source image, in pixels.</param>
    /// <param name="orientation">The tab's Orientation to follow; without it the image is always shown upright.</param>
    public CropViewModel(TabZoom zoom, uint imagePixelWidth, uint imagePixelHeight,
        TabOrientation? orientation = null)
    {
        _zoom = zoom;
        _sourcePixelWidth = imagePixelWidth;
        _sourcePixelHeight = imagePixelHeight;
        Orientation = orientation?.Current.CurrentValue ?? Orientation.Upright;
        (ShownPixelWidth, ShownPixelHeight) = OrientedRect.ShownSize(Orientation, imagePixelWidth, imagePixelHeight);
        ResetSelection();
        _orientationSubscription = orientation?.Current.Subscribe(Follow,
            DebugHelper.LogError(nameof(CropViewModel), nameof(Follow)));
    }

    public ReactiveCommand CropImageCommand { get; } = new();

    public BindableReactiveProperty<ToolWindowState> State { get; } = new(ToolWindowState.Windowed);
    public BindableReactiveProperty<bool> CanDockLeft { get; } = new(true);
    public BindableReactiveProperty<bool> CanDockRight { get; } = new(true);

    /// <summary>
    /// Whether the crop tool was closed during this crop. It stays hidden until the crop ends or Show Crop Window is
    /// turned on again; the next crop shows it as the setting says.
    /// </summary>
    public BindableReactiveProperty<bool> WindowClosed { get; } = new(false);

    /// <summary>The Orientation the selection is currently shown under.</summary>
    public Orientation Orientation { get; private set; }

    /// <summary>The width of the image as shown, in pixels.</summary>
    public uint ShownPixelWidth { get; private set; }

    /// <summary>The height of the image as shown, in pixels.</summary>
    public uint ShownPixelHeight { get; private set; }

    /// <summary>The image as shown, as the crop surface draws it: <see cref="ShownPixelWidth"/> times the Fit Scale.</summary>
    public IReadOnlyBindableReactiveProperty<double> ShownWidth => _shownWidth;

    public IReadOnlyBindableReactiveProperty<double> ShownHeight => _shownHeight;

    /// <summary>
    /// Raised after the selection has been remapped and refitted because the tab's Orientation changed.
    /// </summary>
    public Observable<Unit> Turned => _turned;

    /// <summary>The current selection in the unturned source image, which is what gets cropped.</summary>
    public PixelArea SourceSelection => OrientedRect.ToSource(ShownSelection, Orientation, _sourcePixelWidth,
        _sourcePixelHeight);
    public ReactiveCommand CopyCropImageCommand { get; } = new();
    public ReactiveCommand CloseCropCommand { get; } = new();

    /// <summary>The selection's left edge, in image pixels.</summary>
    public IReadOnlyBindableReactiveProperty<int> PixelX => _pixelX;

    /// <summary>The selection's top edge, in image pixels.</summary>
    public IReadOnlyBindableReactiveProperty<int> PixelY => _pixelY;

    public IReadOnlyBindableReactiveProperty<uint> PixelSelectionWidth => _pixelSelectionWidth;
    public IReadOnlyBindableReactiveProperty<uint> PixelSelectionHeight => _pixelSelectionHeight;

    /// <summary>The selection's left edge as the crop surface draws it: <see cref="PixelX"/> times the Fit Scale.</summary>
    public IReadOnlyBindableReactiveProperty<double> SelectionX => _selectionX;

    public IReadOnlyBindableReactiveProperty<double> SelectionY => _selectionY;
    public IReadOnlyBindableReactiveProperty<double> SelectionWidth => _selectionWidth;
    public IReadOnlyBindableReactiveProperty<double> SelectionHeight => _selectionHeight;

    /// <summary>The index in <see cref="AspectRatios"/> of the locked preset, or -1 while not locked.</summary>
    public IReadOnlyBindableReactiveProperty<int> LockedPreset => _lockedPreset;

    /// <summary>
    /// The tab's Fit Scale, which the crop area is drawn at, so a selection in view units divides by it to give pixels.
    /// </summary>
    public double AspectRatio => _zoom.FitScale;

    /// <summary>
    /// Sets the selection from a rectangle in view units: rounded to whole image pixels, kept inside the image and
    /// at least one pixel each way. The view values then follow the pixels, so the drawn rectangle sits on them.
    /// </summary>
    public void SetSelection(double x, double y, double width, double height)
    {
        var scale = AspectRatio;
        if (scale <= 0 || double.IsNaN(scale) || double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(width) ||
            double.IsNaN(height) || ShownPixelWidth == 0 || ShownPixelHeight == 0)
        {
            return;
        }

        var (pixelX, pixelWidth) = ToPixels(x, width, scale, ShownPixelWidth);
        var (pixelY, pixelHeight) = ToPixels(y, height, scale, ShownPixelHeight);
        _presetBounds = null;
        SetPixels(new PixelArea(pixelX, pixelY, pixelWidth, pixelHeight));
    }

    /// <summary>
    /// Centers a preset inside the last hand-drawn selection in shown pixels. Trying several presets in a row
    /// uses the same bounds so alternating a portrait and landscape preset does not shrink the crop each time.
    /// </summary>
    public void ApplyAspectRatio(uint across, uint down)
    {
        ArgumentOutOfRangeException.ThrowIfZero(across);
        ArgumentOutOfRangeException.ThrowIfZero(down);
        var bounds = _presetBounds ?? ShownSelection;
        if (bounds.Width == 0 || bounds.Height == 0)
        {
            return;
        }

        _presetBounds = bounds;
        var units = Math.Min(bounds.Width / across, bounds.Height / down);
        var width = units * across;
        var height = units * down;
        if (units == 0)
        {
            // Too few pixels for one exact multiple. Round each side to the nearest available pixel.
            var scale = Math.Min((double)bounds.Width / across, (double)bounds.Height / down);
            width = Math.Max(1u, (uint)Math.Round(scale * across));
            height = Math.Max(1u, (uint)Math.Round(scale * down));
        }

        SetPixels(new PixelArea(bounds.X + (int)((bounds.Width - width) / 2),
            bounds.Y + (int)((bounds.Height - height) / 2), width, height));
    }

    /// <summary>Chooses the preset at <paramref name="index"/> in <see cref="AspectRatios"/> and applies it.</summary>
    public void ChoosePreset(int index)
    {
        var (across, down) = AspectRatios[index];
        _lockedPreset.Value = index;
        ApplyAspectRatio(across, down);
    }

    /// <summary>Allow free resizing without changing the current selection.</summary>
    public void ChooseFreeform() => _lockedPreset.Value = -1;

    /// <summary>Select the entire oriented image and allow free resizing.</summary>
    public void ResetSelection()
    {
        ChooseFreeform();
        _presetBounds = null;
        SetPixels(new PixelArea(0, 0, ShownPixelWidth, ShownPixelHeight));
    }

    /// <summary>
    /// Moves (no handle) or resizes from the shown pixels at pointer press. The pointer travels in view units
    /// on the crop surface. Each move uses the total distance since the press so rounding never accumulates.
    /// </summary>
    public void DragSelection(PixelArea origin, CropHandle handle, double dx, double dy,
        (double X, double Y, double Width, double Height) visible, bool shift = false)
    {
        var scale = AspectRatio;
        if (!double.IsFinite(dx) || !double.IsFinite(dy) || origin.Width == 0 || origin.Height == 0 ||
            origin.X < 0 || origin.Y < 0 || origin.X + origin.Width > ShownPixelWidth ||
            origin.Y + origin.Height > ShownPixelHeight || VisiblePixels(visible) is not { } bounds)
        {
            return;
        }

        _presetBounds = null;
        if (handle == CropHandle.None)
        {
            SetPixels(CropSelection.Move(origin, dx / scale, dy / scale, bounds, ShownPixelWidth, ShownPixelHeight));
            return;
        }

        var preset = _lockedPreset.Value;
        SetPixels(CropSelection.Resize(origin, handle, dx / scale, dy / scale, bounds,
            preset >= 0 ? AspectRatios[preset] : null, shift));
    }

    /// <summary>
    /// After zooming or panning, bring the selection into view. Returns whether the selection changed,
    /// so the view can just reposition the handles if the same pixels are still selected.
    /// </summary>
    public bool KeepSelectionInView((double X, double Y, double Width, double Height) visible)
    {
        _presetBounds = null;
        if (VisiblePixels(visible) is not { } bounds)
        {
            return false;
        }

        var selection = ShownSelection;
        var fitted = CropSelection.IntoView(selection, bounds);
        if (fitted == selection)
        {
            return false;
        }

        SetPixels(fitted);
        KeepLockedRatio();
        return true;
    }

    private void KeepLockedRatio()
    {
        var preset = _lockedPreset.Value;
        if (preset < 0)
        {
            return;
        }

        var (across, down) = AspectRatios[preset];
        if ((ulong)_pixelSelectionWidth.Value * down != (ulong)_pixelSelectionHeight.Value * across)
        {
            // Fitted inside the selection as it is now, not inside bounds a preset remembered from before
            _presetBounds = null;
            ApplyAspectRatio(across, down);
        }
    }

    // The preset with the sides swapped, which a quarter turn makes of it; every preset's swap is in the list
    private static int SwappedPreset(int index)
    {
        var (across, down) = AspectRatios[index];
        for (var i = 0; i < AspectRatios.Length; i++)
        {
            if (AspectRatios[i].Across == down && AspectRatios[i].Down == across)
            {
                return i;
            }
        }

        return index;
    }

    private PixelArea? VisiblePixels((double X, double Y, double Width, double Height) area)
    {
        var scale = AspectRatio;
        if (scale <= 0 || !double.IsFinite(scale) || ShownPixelWidth == 0 || ShownPixelHeight == 0 ||
            area.Width <= 0 || area.Height <= 0 || !double.IsFinite(area.X + area.Width) ||
            !double.IsFinite(area.Y + area.Height))
        {
            return null;
        }

        var (x, width) = VisibleSpan(area.X, area.Width, scale, ShownPixelWidth);
        var (y, height) = VisibleSpan(area.Y, area.Height, scale, ShownPixelHeight);
        return new PixelArea(x, y, width, height);
    }

    // Only whole pixels may be selected inside the view. If zoom leaves less than a pixel, keep one.
    private static (int Start, uint Length) VisibleSpan(double start, double length, double scale, uint imageLength)
    {
        const double epsilon = 1e-6;
        var first = Math.Max(0, Math.Ceiling(start / scale - epsilon));
        var end = Math.Min(imageLength, Math.Floor((start + length) / scale + epsilon));
        return end > first ? ((int)first, (uint)(end - first)) : ToPixels(start, length, scale, imageLength);
    }

    private void SetPixels(PixelArea area)
    {
        _pixelX.Value = area.X;
        _pixelY.Value = area.Y;
        _pixelSelectionWidth.Value = area.Width;
        _pixelSelectionHeight.Value = area.Height;
        Refit();
    }

    /// <summary>
    /// Derives the view values again from the pixels, as when the Fit Scale changed under an open crop.
    /// </summary>
    public void Refit()
    {
        var scale = AspectRatio;
        _selectionX.Value = _pixelX.Value * scale;
        _selectionY.Value = _pixelY.Value * scale;
        _selectionWidth.Value = _pixelSelectionWidth.Value * scale;
        _selectionHeight.Value = _pixelSelectionHeight.Value * scale;
        _shownWidth.Value = ShownPixelWidth * scale;
        _shownHeight.Value = ShownPixelHeight * scale;
    }

    /// <summary>The selection in whole pixels under the tab's current Orientation.</summary>
    public PixelArea ShownSelection =>
        new(_pixelX.Value, _pixelY.Value, _pixelSelectionWidth.Value, _pixelSelectionHeight.Value);

    private void Follow(Orientation orientation)
    {
        if (orientation == Orientation)
        {
            return;
        }

        var source = OrientedRect.ToSource(ShownSelection, Orientation, _sourcePixelWidth, _sourcePixelHeight);
        var shown = OrientedRect.FromSource(source, orientation, _sourcePixelWidth, _sourcePixelHeight);
        if (((orientation.QuarterTurns - Orientation.QuarterTurns) & 1) != 0 && _lockedPreset.Value >= 0)
        {
            // The selection turns with the image, so a locked 16:9 becomes 9:16
            _lockedPreset.Value = SwappedPreset(_lockedPreset.Value);
        }

        Orientation = orientation;
        (ShownPixelWidth, ShownPixelHeight) = OrientedRect.ShownSize(orientation, _sourcePixelWidth,
            _sourcePixelHeight);
        _presetBounds = null;
        SetPixels(shown);
        _turned.OnNext(Unit.Default);
    }

    private static (int Start, uint Length) ToPixels(double start, double length, double scale, uint imageLength)
    {
        // Each edge is rounded on its own, so resizing by one edge never moves the opposite one
        var first = Math.Clamp(Math.Round(start / scale, MidpointRounding.AwayFromZero), 0, imageLength - 1);
        var end = Math.Clamp(Math.Round((start + length) / scale, MidpointRounding.AwayFromZero), first + 1,
            imageLength);
        return ((int)first, (uint)(end - first));
    }

    public void Dispose()
    {
        _orientationSubscription?.Dispose();
        _turned.Dispose();
        _shownWidth.Dispose();
        _shownHeight.Dispose();
        CropImageCommand.Dispose();
        State.Dispose();
        CanDockLeft.Dispose();
        CanDockRight.Dispose();
        WindowClosed.Dispose();
        CopyCropImageCommand.Dispose();
        CloseCropCommand.Dispose();
        _pixelX.Dispose();
        _pixelY.Dispose();
        _pixelSelectionWidth.Dispose();
        _pixelSelectionHeight.Dispose();
        _selectionX.Dispose();
        _selectionY.Dispose();
        _selectionWidth.Dispose();
        _selectionHeight.Dispose();
        _lockedPreset.Dispose();
        GC.SuppressFinalize(this);
    }
}
