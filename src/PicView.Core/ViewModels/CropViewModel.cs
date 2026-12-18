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
    private readonly BindableReactiveProperty<int> _chosenPreset = new(-1);
    private readonly BindableReactiveProperty<bool> _isRatioLocked = new();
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
        Refit();
        _orientationSubscription = orientation?.Current.Subscribe(Follow);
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
    public PixelArea SourceSelection => OrientedRect.ToSource(CurrentArea(), Orientation, _sourcePixelWidth,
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

    /// <summary>The index in <see cref="AspectRatios"/> of the preset last chosen, or -1 before one is.</summary>
    public IReadOnlyBindableReactiveProperty<int> ChosenPreset => _chosenPreset;

    /// <summary>Whether resizing keeps the chosen preset's ratio.</summary>
    public IReadOnlyBindableReactiveProperty<bool> IsRatioLocked => _isRatioLocked;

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
        var bounds = _presetBounds ?? CurrentArea();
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
        _chosenPreset.Value = index;
        UpdateLock();
        ApplyAspectRatio(across, down);
    }

    /// <summary>
    /// The lock of the preset at <paramref name="index"/>: unlocks when that preset is the one locked, else chooses it,
    /// applies it and locks the ratio to it, which moves a lock held by another preset.
    /// </summary>
    public void ToggleRatioLock(int index)
    {
        if (_isRatioLocked.Value && _chosenPreset.Value == index)
        {
            _isRatioLocked.Value = false;
            UpdateLock();
            return;
        }

        _isRatioLocked.Value = true;
        ChoosePreset(index);
    }

    /// <summary>
    /// Moves the selection to a left and top edge in view units, rounded to whole image pixels and kept inside the
    /// image. Its size in pixels stays as it is, so a move never reshapes it.
    /// </summary>
    public void MoveSelection(double x, double y)
    {
        var scale = AspectRatio;
        if (scale <= 0 || double.IsNaN(scale) || double.IsNaN(x) || double.IsNaN(y))
        {
            return;
        }

        var width = _pixelSelectionWidth.Value;
        var height = _pixelSelectionHeight.Value;
        var pixelX = Math.Clamp(Math.Round(x / scale, MidpointRounding.AwayFromZero), 0,
            Math.Max(0, (double)ShownPixelWidth - width));
        var pixelY = Math.Clamp(Math.Round(y / scale, MidpointRounding.AwayFromZero), 0,
            Math.Max(0, (double)ShownPixelHeight - height));
        _presetBounds = null;
        SetPixels(new PixelArea((int)pixelX, (int)pixelY, width, height));
    }

    /// <summary>
    /// Resizes by a handle at the locked ratio, in exact pixels: see <see cref="CropRatioFit.Fit"/>. The rectangles
    /// are in view units: the selection as the resize began, the one the pointer asks for, and where it may lie.
    /// Nothing happens while not locked.
    /// </summary>
    public void ResizeLocked(CropHandle handle, (double X, double Y, double Width, double Height) original,
        (double X, double Y, double Width, double Height) wanted,
        (double X, double Y, double Width, double Height) bounds)
    {
        var preset = _lockedPreset.Value;
        var scale = AspectRatio;
        if (preset < 0 || scale <= 0 || double.IsNaN(scale) || double.IsNaN(wanted.Width) ||
            double.IsNaN(wanted.Height))
        {
            return;
        }

        var (across, down) = AspectRatios[preset];
        _presetBounds = null;
        SetPixels(CropRatioFit.Fit(ToPixelArea(original, scale), wanted.Width / scale, wanted.Height / scale,
            ToPixelArea(bounds, scale), across, down, handle));
    }

    /// <summary>
    /// While locked, fits the locked ratio inside the selection again when something else, as a zoom cutting it to
    /// the view, has changed its shape.
    /// </summary>
    public void KeepLockedRatio()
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

    private void UpdateLock()
    {
        _lockedPreset.Value = _isRatioLocked.Value ? _chosenPreset.Value : -1;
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

    private static PixelArea ToPixelArea((double X, double Y, double Width, double Height) area, double scale)
    {
        var x = Math.Round(area.X / scale, MidpointRounding.AwayFromZero);
        var y = Math.Round(area.Y / scale, MidpointRounding.AwayFromZero);
        var right = Math.Round((area.X + area.Width) / scale, MidpointRounding.AwayFromZero);
        var bottom = Math.Round((area.Y + area.Height) / scale, MidpointRounding.AwayFromZero);
        return new PixelArea((int)x, (int)y, (uint)Math.Max(0, right - x), (uint)Math.Max(0, bottom - y));
    }

    /// <summary>A pan or zoom can leave the previous preset bounds outside the visible area.</summary>
    public void ResetPresetBounds() => _presetBounds = null;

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

    private PixelArea CurrentArea() =>
        new(_pixelX.Value, _pixelY.Value, _pixelSelectionWidth.Value, _pixelSelectionHeight.Value);

    private void Follow(Orientation orientation)
    {
        if (orientation == Orientation)
        {
            return;
        }

        var source = OrientedRect.ToSource(CurrentArea(), Orientation, _sourcePixelWidth, _sourcePixelHeight);
        var shown = OrientedRect.FromSource(source, orientation, _sourcePixelWidth, _sourcePixelHeight);
        if (((orientation.QuarterTurns - Orientation.QuarterTurns) & 1) != 0 && _chosenPreset.Value >= 0)
        {
            // The selection turns with the image, so a locked 16:9 becomes 9:16
            _chosenPreset.Value = SwappedPreset(_chosenPreset.Value);
            UpdateLock();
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
        _chosenPreset.Dispose();
        _isRatioLocked.Dispose();
        _lockedPreset.Dispose();
        GC.SuppressFinalize(this);
    }
}
