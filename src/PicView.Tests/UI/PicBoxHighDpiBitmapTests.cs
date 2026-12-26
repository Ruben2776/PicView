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
/// A bitmap whose DPI is not 96, such as the SVG fallback, which is supersampled and carries a DPI that keeps its
/// <see cref="Bitmap.Size"/> the SVG's own size, is drawn whole. Drawing a bitmap reads the source rectangle in pixels,
/// not in the DIPs of its size, so a 192 DPI bitmap showed only its top-left quarter.
/// </summary>
[Collection("Sequential")]
public class PicBoxHighDpiBitmapTests
{
    private const int PixelSide = 20;
    private const uint Red = 0xFFFF0000;
    private const uint Blue = 0xFF0000FF;

    public PicBoxHighDpiBitmapTests()
    {
        SetDefaults();
    }

    [AvaloniaFact]
    public void Render_BitmapAboveNinetySixDpi_DrawsItsBottomHalf()
    {
        var pixels = Render(TopRedBottomBlue(new Vector(192, 192)));

        Assert.Contains(pixels, IsBlue);
        Assert.Contains(pixels, IsRed);
    }

    private static bool IsRed((byte R, byte G, byte B) pixel) => pixel is { R: > 200, G: < 50, B: < 50 };

    private static bool IsBlue((byte R, byte G, byte B) pixel) => pixel is { R: < 50, G: < 50, B: > 200 };

    private static List<(byte R, byte G, byte B)> Render(Bitmap bitmap)
    {
        var box = new PicBox { Source = bitmap, Stretch = Stretch.Uniform };
        var window = new Window { Width = 100, Height = 100, Content = box, Background = Brushes.Black };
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

    private static WriteableBitmap TopRedBottomBlue(Vector dpi)
    {
        var bitmap = new WriteableBitmap(new PixelSize(PixelSide, PixelSide), dpi, PixelFormat.Bgra8888,
            AlphaFormat.Premul);
        using var buffer = bitmap.Lock();
        for (var y = 0; y < PixelSide; y++)
        {
            var color = y < PixelSide / 2 ? Red : Blue;
            for (var x = 0; x < PixelSide; x++)
            {
                Marshal.WriteInt32(buffer.Address, y * buffer.RowBytes + x * 4, unchecked((int)color));
            }
        }

        return bitmap;
    }
}
