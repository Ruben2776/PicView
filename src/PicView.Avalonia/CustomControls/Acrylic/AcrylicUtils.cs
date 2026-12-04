using System.Collections.Immutable;
using Avalonia;
using Avalonia.Skia;
using Avalonia.VisualTree;
using SkiaSharp;

namespace PicView.Avalonia.CustomControls.Acrylic;

public abstract class AcrylicUtils
{
    private const int FilterLen = 256;

    private static readonly ImmutableArray<byte> IndexTable =
    [
        .. Enumerable.Range(0, FilterLen)
            .Select(i => (byte)i)
    ];

    /// <summary>
    /// Creates a color filter that applies an alpha value to the colors of an image.
    /// </summary>
    /// <param name="opacity">The opacity to apply to the image.</param>
    /// <returns>The created color filter.</returns>
    public static SKColorFilter CreateAlphaColorFilter(double opacity)
    {
        opacity = Math.Clamp(opacity, 0, 1);

        var c = IndexTable.AsSpan();
        Span<byte> a = stackalloc byte[FilterLen];

        for (var i = 0; i < FilterLen; i++)
        {
            a[i] = (byte)(i * opacity);
        }

        return SKColorFilter.CreateTable(a, c, c, c);
    }

    /// <summary>
    /// Creates a rounded rectangle.
    /// </summary>
    /// <param name="rect">The rectangle to round.</param>
    /// <param name="cornerRadius">The radius of the corners.</param>
    /// <returns>The created rounded rectangle.</returns>
    public static SKRoundRect CreateRoundedRect(SKRect rect, CornerRadius cornerRadius)
    {
        var topLeft = (float)cornerRadius.TopLeft;
        var topRight = (float)cornerRadius.TopRight;
        var bottomRight = (float)cornerRadius.BottomRight;
        var bottomLeft = (float)cornerRadius.BottomLeft;

        Span<SKPoint> radii = stackalloc SKPoint[4];

        radii[0] = new(topLeft, topLeft);
        radii[1] = new(topRight, topRight);
        radii[2] = new(bottomRight, bottomRight);
        radii[3] = new(bottomLeft, bottomLeft);

        SKRoundRect roundRect = new();

        roundRect.SetRectRadii(rect, radii);

        return roundRect;
    }

    public static SKShader CreateAcrylicNoiseShader(double opacity)
    {
        const string resourceName = "Avalonia.Skia.Assets.NoiseAsset_256X256_PNG.png";
        using var stream = typeof(SkiaPlatform).Assembly
            .GetManifestResourceStream(resourceName);

        using var bitmap = SKBitmap.Decode(stream);
        return SKShader.CreateBitmap(bitmap,
                SKShaderTileMode.Repeat,
                SKShaderTileMode.Repeat)
            .WithColorFilter(CreateAlphaColorFilter(opacity));
    }

    public static void AttachListenerToParents(Visual child, EventHandler<AvaloniaPropertyChangedEventArgs> handler)
    {
        while (true)
        {
            var parent = child.GetVisualParent();
            if (parent is null)
            {
                return;
            }

            parent.PropertyChanged += handler;
            child = parent;
        }
    }

    public static void DetachListenerFromParents(Visual child, EventHandler<AvaloniaPropertyChangedEventArgs> handler)
    {
        while (true)
        {
            var parent = child.GetVisualParent();
            if (parent is not null)
            {
                parent.PropertyChanged -= handler;
                child = parent;
                continue;
            }

            break;
        }
    }

    public static void AttachListenerToChildren(Visual parent, EventHandler<AvaloniaPropertyChangedEventArgs> handler)
    {
        foreach (var child in parent.GetVisualChildren())
        {
            child.PropertyChanged += handler;
            AttachListenerToChildren(child, handler);
        }
    }

    public static void DetachListenerFromChildren(Visual parent, EventHandler<AvaloniaPropertyChangedEventArgs> handler)
    {
        foreach (var child in parent.GetVisualChildren())
        {
            child.PropertyChanged -= handler;
            DetachListenerFromChildren(child, handler);
        }
    }
}