using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using PicView.Avalonia.Views.UC.Previews;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// A row of dots that stands in for the docked gallery in a <see cref="GalleryDockPreview"/>. It fills its length end
/// to end: as many dots of <see cref="DotSize"/> as fit at least <see cref="MinGap"/> apart, <see cref="Inset"/> in
/// from each end, with the leftover length shared out between them. They run along <see cref="Orientation"/>, centred
/// across it. The preview's styles set the look, apart for the sides and for the top and bottom.
/// </summary>
public sealed class GalleryDockDots : Control
{
    public static readonly StyledProperty<Orientation> OrientationProperty =
        AvaloniaProperty.Register<GalleryDockDots, Orientation>(nameof(Orientation));

    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<GalleryDockDots, IBrush?>(nameof(Fill));

    /// <summary>The width and height of each dot.</summary>
    public static readonly StyledProperty<double> DotSizeProperty =
        AvaloniaProperty.Register<GalleryDockDots, double>(nameof(DotSize), 5);

    /// <summary>The smallest space between two dots; the leftover length widens it.</summary>
    public static readonly StyledProperty<double> MinGapProperty =
        AvaloniaProperty.Register<GalleryDockDots, double>(nameof(MinGap), 4);

    /// <summary>The space before the first dot and after the last.</summary>
    public static readonly StyledProperty<double> InsetProperty =
        AvaloniaProperty.Register<GalleryDockDots, double>(nameof(Inset), 12);

    static GalleryDockDots()
    {
        AffectsRender<GalleryDockDots>(OrientationProperty, FillProperty, DotSizeProperty, MinGapProperty,
            InsetProperty);
    }

    public Orientation Orientation
    {
        get => GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public double DotSize
    {
        get => GetValue(DotSizeProperty);
        set => SetValue(DotSizeProperty, value);
    }

    public double MinGap
    {
        get => GetValue(MinGapProperty);
        set => SetValue(MinGapProperty, value);
    }

    public double Inset
    {
        get => GetValue(InsetProperty);
        set => SetValue(InsetProperty, value);
    }

    /// <summary>
    /// How many dots of <paramref name="dotSize"/> fit along <paramref name="length"/>, <paramref name="inset"/> in
    /// from each end and at least <paramref name="minGap"/> apart, and the gap between them that makes the row end at
    /// the inset; the gap is <paramref name="minGap"/> when fewer than two fit.
    /// </summary>
    internal static (int Count, double Gap) Fit(double length, double dotSize, double minGap, double inset)
    {
        var available = length - 2 * inset;
        if (dotSize <= 0 || available < dotSize)
        {
            return (0, minGap);
        }

        var count = (int)Math.Floor((available + minGap) / (dotSize + minGap));
        return count < 2 ? (count, minGap) : (count, (available - count * dotSize) / (count - 1));
    }

    public override void Render(DrawingContext context)
    {
        if (Fill is not { } fill)
        {
            return;
        }

        var horizontal = Orientation == Orientation.Horizontal;
        var size = Bounds.Size;
        var (dotSize, inset) = (DotSize, Inset);
        var (count, gap) = Fit(horizontal ? size.Width : size.Height, dotSize, MinGap, inset);
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        // Each dot starts on a whole device pixel, so its edges are as sharp as the next one's; the shared-out gap then
        // differs by at most a pixel between dots
        var across = Snap(((horizontal ? size.Height : size.Width) - dotSize) / 2, scale);
        for (var i = 0; i < count; i++)
        {
            var along = Snap(inset + i * (dotSize + gap), scale);
            context.DrawEllipse(fill, null,
                horizontal ? new Rect(along, across, dotSize, dotSize) : new Rect(across, along, dotSize, dotSize));
        }
    }

    private static double Snap(double value, double scale) => Math.Round(value * scale) / scale;
}
