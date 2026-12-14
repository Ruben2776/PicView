using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// A row of dots that stands in for the docked gallery in a <see cref="GalleryDockPreview"/>. It fills its length end
/// to end: as many dots as fit at least <see cref="MinGap"/> apart, <see cref="Inset"/> in from each end, with the
/// leftover length shared out between them. They run along <see cref="Orientation"/>, centred across it.
/// </summary>
public sealed class GalleryDockDots : Control
{
    internal const double DotSize = 5;
    internal const double MinGap = 4;
    internal const double Inset = 12;

    public static readonly StyledProperty<Orientation> OrientationProperty =
        AvaloniaProperty.Register<GalleryDockDots, Orientation>(nameof(Orientation));

    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<GalleryDockDots, IBrush?>(nameof(Fill));

    static GalleryDockDots()
    {
        AffectsRender<GalleryDockDots>(OrientationProperty, FillProperty);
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

    /// <summary>
    /// How many dots fit along <paramref name="length"/>, and the gap between them that makes the row end at the
    /// inset; the gap is <see cref="MinGap"/> when fewer than two fit.
    /// </summary>
    internal static (int Count, double Gap) Fit(double length)
    {
        var available = length - 2 * Inset;
        if (available < DotSize)
        {
            return (0, MinGap);
        }

        var count = (int)Math.Floor((available + MinGap) / (DotSize + MinGap));
        return count < 2 ? (count, MinGap) : (count, (available - count * DotSize) / (count - 1));
    }

    public override void Render(DrawingContext context)
    {
        if (Fill is not { } fill)
        {
            return;
        }

        var horizontal = Orientation == Orientation.Horizontal;
        var size = Bounds.Size;
        var (count, gap) = Fit(horizontal ? size.Width : size.Height);
        var across = (horizontal ? size.Height : size.Width) / 2;
        const double radius = DotSize / 2;
        for (var i = 0; i < count; i++)
        {
            var along = Inset + radius + i * (DotSize + gap);
            context.DrawEllipse(fill, null, horizontal ? new Point(along, across) : new Point(across, along), radius,
                radius);
        }
    }
}
