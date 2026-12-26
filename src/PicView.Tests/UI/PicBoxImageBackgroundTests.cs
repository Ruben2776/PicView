using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using PicView.Avalonia.CustomControls;

namespace PicView.Tests.UI;

/// <summary>
/// The constrained background is painted by the PicBox under its image. Painted by the image's container, it showed as
/// a strip past the image's bottom or right edge: layout rounds the container to whole pixels, while the image keeps
/// its aspect ratio and so falls short of it by a fraction of a pixel, which zooming in magnifies.
/// </summary>
[Collection("Sequential")]
public class PicBoxImageBackgroundTests
{
    private const int ImageWidth = 10;
    private const int ImageHeight = 13;
    private const double Magnification = 20.2;
    private const uint Blue = 0xFF0000FF;
    private const uint Transparent = 0x00000000;

    public PicBoxImageBackgroundTests()
    {
        SetDefaults();
    }

    [AvaloniaFact]
    public void ImageBackground_OpaqueImageInARoundedContainer_ShowsNoBackgroundPastTheImage()
    {
        var pixels = Render(Blue);

        Assert.DoesNotContain(pixels, IsRed);
    }

    [AvaloniaFact]
    public void ImageBackground_TransparentImage_ShowsTheBackgroundUnderTheImage()
    {
        var pixels = Render(Transparent);

        Assert.Contains(pixels, IsRed);
    }

    [AvaloniaFact]
    public void ImageBackground_OpaqueImageWithEdgesBetweenPixels_BleedsNoBackgroundIntoTheEdge()
    {
        // The image's right edge falls 0.3 into a pixel. Anti-aliased, the background under it would cover that pixel
        // as much as the image does, and blend into it as a faint line of background along the edge
        var pixels = Render(Blue);

        Assert.DoesNotContain(pixels, pixel => pixel.R > pixel.G + 8);
    }

    [AvaloniaFact]
    public void DrawingImage_ZoomInAndOut_AntialiasesTheDiagonalOverTheBackground()
    {
        var zoom = new ScaleTransform();
        var box = new PicBox
        {
            Width = 32,
            Height = 32,
            ImageBackground = Brushes.Black,
            Source = new DrawingImage
            {
                Viewbox = new Rect(0, 0, 32, 32),
                Drawing = new GeometryDrawing
                {
                    Brush = Brushes.White,
                    Geometry = Geometry.Parse("M0,0 L32,0 L0,32 Z")
                }
            },
            RenderTransform = zoom
        };
        var window = new Window { Width = 128, Height = 128, Content = box, Background = Brushes.Black };
        window.Show();
        try
        {
            foreach (var scale in new[] { 1d, 4d, 0.5d, 1d })
            {
                zoom.ScaleX = zoom.ScaleY = scale;
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                using var buffer = frame.Lock();
                // A crisp diagonal has one partially covered pixel per row at every scale.
                var center = buffer.Size.Width / 2;
                var radius = (int)(16 * scale);
                var partial = 0;
                for (var x = center - radius; x < center + radius; x++)
                {
                    var value = Marshal.ReadByte(buffer.Address, buffer.Size.Height / 2 * buffer.RowBytes + x * 4);
                    if (value is > 0 and < 255)
                    {
                        partial++;
                    }
                }

                Assert.Equal(1, partial);
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static bool IsRed((byte R, byte G, byte B) pixel) => pixel is { R: > 200, G: < 50, B: < 50 };

    // The image in a container sized as the viewer's Fit sizes its border: 7.7 by 10.01, which layout rounds to 8 by 10,
    // so the image, fitted to keep its aspect ratio, is about 0.3 pixels narrower than the container
    private static List<(byte R, byte G, byte B)> Render(uint imageColor)
    {
        var box = new PicBox { Source = Solid(imageColor), ImageBackground = Brushes.Red };
        var border = new Border
        {
            Width = 7.7,
            Height = 10.01,
            HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Top,
            Child = box
        };
        var magnified = new LayoutTransformControl
        {
            LayoutTransform = new ScaleTransform(Magnification, Magnification),
            HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Top,
            Child = border
        };
        var window = new Window { Width = 200, Height = 240, Content = magnified, Background = Brushes.Black };
        window.Show();

        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        using var buffer = frame.Lock();
        var isRgba = buffer.Format == PixelFormat.Rgba8888;
        var pixels = new List<(byte R, byte G, byte B)>();
        for (var y = 0; y < buffer.Size.Height; y++)
        {
            for (var x = 0; x < buffer.Size.Width; x++)
            {
                var pixel = (uint)Marshal.ReadInt32(buffer.Address, y * buffer.RowBytes + x * 4);
                // The low byte is red in Rgba8888 and blue in Bgra8888
                pixels.Add(isRgba
                    ? ((byte)pixel, (byte)(pixel >> 8), (byte)(pixel >> 16))
                    : ((byte)(pixel >> 16), (byte)(pixel >> 8), (byte)pixel));
            }
        }

        window.Close();
        return pixels;
    }

    private static WriteableBitmap Solid(uint argb)
    {
        var bitmap = new WriteableBitmap(new PixelSize(ImageWidth, ImageHeight), new Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var buffer = bitmap.Lock();
        for (var y = 0; y < ImageHeight; y++)
        {
            for (var x = 0; x < ImageWidth; x++)
            {
                Marshal.WriteInt32(buffer.Address, y * buffer.RowBytes + x * 4, unchecked((int)argb));
            }
        }

        return bitmap;
    }
}
