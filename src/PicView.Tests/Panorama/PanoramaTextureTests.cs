using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using PicView.Avalonia.Panorama;
using PicView.Core.Models;
using PicView.Core.Panorama;
using PicView.Tests.UI;
using SkiaSharp;

namespace PicView.Tests.Panorama;

/// <summary>
/// The sphere's texture is a copy of the shown model's bitmap, scaled down to at most
/// <see cref="PanoramaTexture.MaximumWidth"/> and shared by reference count.
/// </summary>
[Collection("Sequential")]
public class PanoramaTextureTests
{
    private static readonly (byte R, byte G, byte B) Red = (255, 0, 0);
    private static readonly (byte R, byte G, byte B) Blue = (0, 0, 255);

    public PanoramaTextureTests()
    {
        SetDefaults();
    }

    #region FromBitmap

    [AvaloniaFact]
    public void FromBitmap_WiderThanMaximum_ScalesToMaximum()
    {
        using var bitmap = Filled(1024, 512, PixelFormat.Bgra8888, AlphaFormat.Premul, static (_, _) => Red);

        var texture = PanoramaTexture.FromBitmap(bitmap, Info(1024, 512, 1024, 512), CancellationToken.None,
            maximumWidth: 512);

        Assert.NotNull(texture);
        Assert.Equal(512, texture.Image.Width);
        Assert.Equal(256, texture.Image.Height);
        Assert.Equal(512u, texture.Info.Width);
        Assert.Equal(512u, texture.Info.FullWidth);
        texture.Release();
    }

    [AvaloniaFact]
    public void FromBitmap_CroppedInfo_RescalesCrop()
    {
        using var bitmap = Filled(1024, 256, PixelFormat.Bgra8888, AlphaFormat.Premul, static (_, _) => Red);
        var info = Info(1024, 256, 2048, 1024) with { CropLeft = 512, CropTop = 384 };

        var texture = PanoramaTexture.FromBitmap(bitmap, info, CancellationToken.None, maximumWidth: 512);

        Assert.NotNull(texture);
        Assert.Equal(256u, texture.Info.CropLeft);
        Assert.Equal(192u, texture.Info.CropTop);
        Assert.Equal(1024u, texture.Info.FullWidth);
        Assert.Equal(512u, texture.Info.FullHeight);
        texture.Release();
    }

    [AvaloniaFact]
    public void FromBitmap_SmallBitmap_KeepsSize()
    {
        using var bitmap = Filled(400, 200, PixelFormat.Bgra8888, AlphaFormat.Premul, static (_, _) => Red);

        var texture = PanoramaTexture.FromBitmap(bitmap, Info(400, 200, 400, 200), CancellationToken.None);

        Assert.NotNull(texture);
        Assert.Equal(400, texture.Image.Width);
        Assert.Equal(200, texture.Image.Height);
        // The image shares the pixels of the copy, which must outlive the copy's own bitmap
        using var pixels = ReadPixels(texture.Image);
        AssertColor(Red, pixels.GetPixel(200, 100));
        texture.Release();
    }

    [AvaloniaFact]
    public void FromBitmap_KeepsPixels()
    {
        using var bitmap = Filled(1024, 512, PixelFormat.Bgra8888, AlphaFormat.Premul, LeftRedRightBlue(1024));

        var texture = PanoramaTexture.FromBitmap(bitmap, Info(1024, 512, 1024, 512), CancellationToken.None,
            maximumWidth: 512);

        Assert.NotNull(texture);
        using var pixels = ReadPixels(texture.Image);
        AssertColor(Red, pixels.GetPixel(10, 128));
        AssertColor(Blue, pixels.GetPixel(500, 128));
        texture.Release();
    }

    [AvaloniaTheory]
    [InlineData(1024, 512, 512)]
    [InlineData(400, 200, PanoramaTexture.MaximumWidth)]
    public void FromBitmap_Rgba8888Unpremul_KeepsChannelOrder(int width, int height, int maximumWidth)
    {
        using var bitmap = Filled(width, height, PixelFormat.Rgba8888, AlphaFormat.Unpremul, LeftRedRightBlue(width));

        var texture = PanoramaTexture.FromBitmap(bitmap, Info(width, height, width, height), CancellationToken.None,
            maximumWidth);

        Assert.NotNull(texture);
        using var pixels = ReadPixels(texture.Image);
        var middle = pixels.Height / 2;
        AssertColor(Red, pixels.GetPixel(10, middle));
        AssertColor(Blue, pixels.GetPixel(pixels.Width - 10, middle));
        texture.Release();
    }

    [AvaloniaFact]
    public void FromBitmap_UnsupportedFormat_ReturnsNull()
    {
        using var bitmap = new WriteableBitmap(new PixelSize(64, 32), new Vector(96, 96), PixelFormat.Rgb565,
            AlphaFormat.Opaque);

        var texture = PanoramaTexture.FromBitmap(bitmap, Info(64, 32, 64, 32), CancellationToken.None);

        Assert.Null(texture);
    }

    [AvaloniaFact]
    public void FromBitmap_BandBoundaries_NoSeam()
    {
        const int width = 1000;
        const int height = 700;
        const int maximumWidth = 384;
        using var bitmap = Filled(width, height, PixelFormat.Bgra8888, AlphaFormat.Premul, static (_, y) =>
        {
            var grey = (byte)(y * 255 / (height - 1));
            return (grey, grey, grey);
        });

        var texture = PanoramaTexture.FromBitmap(bitmap, Info(width, height, width, height), CancellationToken.None,
            maximumWidth);

        Assert.NotNull(texture);
        using var pixels = ReadPixels(texture.Image);
        for (var y = 0; y < pixels.Height; y++)
        {
            for (var x = 0; x < pixels.Width; x++)
            {
                Assert.Equal(255, pixels.GetPixel(x, y).Alpha);
            }
        }

        // The texture copies 256 source rows a band, so two bands meet at each multiple of 256 scaled down
        const double scale = (double)maximumWidth / width;
        for (var k = 1; k * 256 < height; k++)
        {
            var row = (int)Math.Round(k * 256 * scale);
            for (var x = 0; x < pixels.Width; x++)
            {
                var mean = (pixels.GetPixel(x, row - 1).Red + pixels.GetPixel(x, row + 1).Red) / 2.0;
                var grey = pixels.GetPixel(x, row).Red;
                Assert.True(Math.Abs(grey - mean) <= 2,
                    $"Row {row}, column {x}: grey {grey} against {mean} on either side");
            }
        }
        texture.Release();
    }

    [AvaloniaFact]
    public void FromBitmap_SteepGradientAcrossBands_MatchesOneDraw()
    {
        // The gradient above changes too slowly for a filter clamped at a band's edge to show. This one climbs 4 grey
        // levels a source row through each band boundary, at 256 and 512
        const int width = 1000;
        const int height = 700;
        const int maximumWidth = 384;
        using var bitmap = Filled(width, height, PixelFormat.Bgra8888, AlphaFormat.Premul, static (_, y) =>
        {
            var grey = (byte)Math.Min(255, 4 * Math.Abs((y + 32) % 128 - 64));
            return (grey, grey, grey);
        });

        var texture = PanoramaTexture.FromBitmap(bitmap, Info(width, height, width, height), CancellationToken.None,
            maximumWidth);

        Assert.NotNull(texture);
        using var whole = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        bitmap.CopyPixels(new PixelRect(0, 0, width, height), whole.GetPixels(), whole.ByteCount, whole.RowBytes);
        using var wholeImage = SKImage.FromBitmap(whole);
        using var surface = SKSurface.Create(new SKImageInfo(texture.Image.Width, texture.Image.Height,
            SKColorType.Bgra8888, SKAlphaType.Premul));
        surface.Canvas.DrawImage(wholeImage, SKRect.Create(texture.Image.Width, texture.Image.Height),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var oneDraw = surface.Snapshot();

        using var expected = ReadPixels(oneDraw);
        using var actual = ReadPixels(texture.Image);
        for (var y = 0; y < actual.Height; y++)
        {
            for (var x = 0; x < actual.Width; x++)
            {
                var difference = Math.Abs(expected.GetPixel(x, y).Red - actual.GetPixel(x, y).Red);
                Assert.True(difference <= 1,
                    $"Row {y}, column {x}: grey {actual.GetPixel(x, y).Red} against {expected.GetPixel(x, y).Red}");
            }
        }
        texture.Release();
    }

    [AvaloniaFact]
    public void FromBitmap_DisposedBitmap_ReturnsNull()
    {
        var bitmap = Filled(400, 200, PixelFormat.Bgra8888, AlphaFormat.Premul, static (_, _) => Red);
        bitmap.Dispose();

        var texture = PanoramaTexture.FromBitmap(bitmap, Info(400, 200, 400, 200), CancellationToken.None);

        Assert.Null(texture);
    }

    [AvaloniaTheory]
    [InlineData(400, 200, PanoramaTexture.MaximumWidth)]
    [InlineData(1024, 512, 512)]
    public void FromBitmap_CancelledToken_ReturnsNull(int width, int height, int maximumWidth)
    {
        using var bitmap = Filled(width, height, PixelFormat.Bgra8888, AlphaFormat.Premul, static (_, _) => Red);

        var texture = PanoramaTexture.FromBitmap(bitmap, Info(width, height, width, height),
            new CancellationToken(canceled: true), maximumWidth);

        Assert.Null(texture);
    }

    [AvaloniaFact]
    public void FromBitmap_CancelledToken_LogsNothing()
    {
        // The log is compiled into Debug builds only, so a Release run has nothing to see either way
        using var bitmap = Filled(400, 200, PixelFormat.Bgra8888, AlphaFormat.Premul, static (_, _) => Red);
        using var listener = new RecordingListener();
        Trace.Listeners.Add(listener);
        try
        {
            PanoramaTexture.FromBitmap(bitmap, Info(400, 200, 400, 200), new CancellationToken(canceled: true));
        }
        finally
        {
            Trace.Listeners.Remove(listener);
        }

        // A cancelled copy is routine, unlike a failed one; the message names the cancellation, so a failure another
        // test logs meanwhile does not count
        Assert.DoesNotContain(listener.Lines, static line =>
            line.Contains($"{nameof(PanoramaTexture)}.{nameof(PanoramaTexture.FromBitmap)}", StringComparison.Ordinal) &&
            line.Contains("cancel", StringComparison.OrdinalIgnoreCase));
    }

    [AvaloniaFact]
    public void FromBitmap_StopMidCopy_ReturnsNull()
    {
        using var bitmap = Filled(1024, 512, PixelFormat.Bgra8888, AlphaFormat.Premul, static (_, _) => Red);
        var calls = 0;

        var texture = PanoramaTexture.FromBitmap(bitmap, Info(1024, 512, 1024, 512), CancellationToken.None,
            maximumWidth: 512, beforeBand: () => ++calls < 2);

        Assert.Null(texture);
        Assert.Equal(2, calls);
    }

    #endregion

    #region Reference counting

    [Fact]
    public void Release_LastReference_DisposesImage()
    {
        var texture = SmallTexture();
        texture.Acquire();

        texture.Release();
        Assert.NotEqual(IntPtr.Zero, texture.Image.Handle);

        texture.Release();
        Assert.Equal(IntPtr.Zero, texture.Image.Handle);
    }

    [Fact]
    public async Task Release_FromPoolThread_DisposesOnce()
    {
        var texture = SmallTexture();
        texture.Acquire();

        await Task.Run(texture.Release, TestContext.Current.CancellationToken);
        Assert.NotEqual(IntPtr.Zero, texture.Image.Handle);

        texture.Release();
        Assert.Equal(IntPtr.Zero, texture.Image.Handle);
    }

    [Fact]
    public void AcquireRelease_ConcurrentPairs_KeepsImageAlive()
    {
        var texture = SmallTexture();

        Parallel.For(0, 10_000, _ => texture.Acquire().Release());
        Assert.NotEqual(IntPtr.Zero, texture.Image.Handle);

        texture.Release();
        Assert.Equal(IntPtr.Zero, texture.Image.Handle);
    }

    [Fact]
    public void Acquire_AfterLastRelease_Throws()
    {
        var texture = SmallTexture();
        texture.Release();

        Assert.Throws<ObjectDisposedException>(() => texture.Acquire());
    }

    #endregion

    #region Loading

    [AvaloniaFact]
    public async Task LoadAsync_UncachedShownModel_BuildsTexture() => await TabViewsHarness.WithWindowAsync(
        async (_, _, tab) =>
        {
            var model = PanoramaModel("shown.jpg");
            tab.Display(model);

            var texture = await PanoramaTextureLoader.LoadAsync(tab, model, CancellationToken.None);

            Assert.NotNull(texture);
            texture.Release();
        });

    [AvaloniaFact]
    public async Task LoadAsync_ModelNoLongerShownAndUncached_ReturnsNull() => await TabViewsHarness.WithWindowAsync(
        async (_, _, tab) =>
        {
            var first = PanoramaModel("first.jpg");
            tab.Display(first);
            tab.Display(PanoramaModel("second.jpg"));

            var texture = await PanoramaTextureLoader.LoadAsync(tab, first, CancellationToken.None);

            Assert.Null(texture);
        });

    [AvaloniaFact]
    public async Task LoadAsync_ModelCachedDuringCopy_HoldsIt() => await TabViewsHarness.WithWindowAsync(
        async (_, vm, tab) =>
        {
            // Wider than the maximum, so the copy runs in two bands of 256 rows
            var bitmap = Filled(PanoramaTexture.MaximumWidth + 1, 512, PixelFormat.Bgra8888, AlphaFormat.Premul,
                static (_, _) => Red);
            var model = PanoramaModel("cached.jpg", bitmap);
            var cache = vm.WindowTabs.SharedCache!;
            tab.Display(model);
            var bands = 0;
            var disposedDuringCopy = false;

            var texture = await PanoramaTextureLoader.LoadAsync(tab, model, CancellationToken.None, onBand: () =>
            {
                if (++bands is 1)
                {
                    // The tab lists no files, so the cache queues the model for disposal as soon as nothing holds it
                    cache.Put(tab.Id, model.FileInfo!, model);
                    Dispatcher.UIThread.Invoke(() => tab.Display(PanoramaModel("other.jpg")));
                    return;
                }

                cache.ForceDisposalQueue();
                disposedDuringCopy = IsDisposed(bitmap);
            });

            Assert.Equal(2, bands);
            Assert.False(disposedDuringCopy);
            Assert.NotNull(texture);
            texture.Release();

            // Once the load lets go of it, nothing keeps the model
            cache.ForceDisposalQueue();
            Assert.True(IsDisposed(bitmap));
        });

    #endregion

    private static PanoramaInfo Info(int width, int height, int fullWidth, int fullHeight) => new()
    {
        Source = PanoramaSource.XmpMetadata,
        Width = (uint)width,
        Height = (uint)height,
        FullWidth = (uint)fullWidth,
        FullHeight = (uint)fullHeight
    };

    private static PanoramaTexture SmallTexture() =>
        new(SKImage.Create(new SKImageInfo(4, 2)), Info(4, 2, 4, 2));

    private static ImageModel PanoramaModel(string name, WriteableBitmap? bitmap = null)
    {
        var model = TabViewsHarness.BitmapModel(name);
        if (bitmap is not null)
        {
            (model.Image as IDisposable)?.Dispose();
            model.Image = bitmap;
            model.PixelWidth = (uint)bitmap.PixelSize.Width;
            model.PixelHeight = (uint)bitmap.PixelSize.Height;
        }

        model.Panorama = Info((int)model.PixelWidth, (int)model.PixelHeight, (int)model.PixelWidth,
            (int)model.PixelHeight);
        return model;
    }

    private static Func<int, int, (byte R, byte G, byte B)> LeftRedRightBlue(int width) =>
        (x, _) => x < width / 2 ? Red : Blue;

    private static WriteableBitmap Filled(int width, int height, PixelFormat format, AlphaFormat alpha,
        Func<int, int, (byte R, byte G, byte B)> color)
    {
        var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), format, alpha);
        var isRgba = format == PixelFormat.Rgba8888;
        using var buffer = bitmap.Lock();
        var row = new byte[width * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (r, g, b) = color(x, y);
                row[x * 4] = isRgba ? r : b;
                row[x * 4 + 1] = g;
                row[x * 4 + 2] = isRgba ? b : r;
                row[x * 4 + 3] = 255;
            }

            Marshal.Copy(row, 0, buffer.Address + y * buffer.RowBytes, row.Length);
        }

        return bitmap;
    }

    private static SKBitmap ReadPixels(SKImage image)
    {
        var pixels = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888,
            SKAlphaType.Unpremul));
        Assert.True(image.ReadPixels(pixels.Info, pixels.GetPixels(), pixels.RowBytes, 0, 0));
        return pixels;
    }

    private static void AssertColor((byte R, byte G, byte B) expected, SKColor actual)
    {
        Assert.True(Math.Abs(expected.R - actual.Red) <= 8 && Math.Abs(expected.G - actual.Green) <= 8 &&
                    Math.Abs(expected.B - actual.Blue) <= 8, $"Expected {expected}, got {actual}");
    }

    // A disposed bitmap has no pixels to copy
    private static bool IsDisposed(Bitmap bitmap)
    {
        var pixel = Marshal.AllocHGlobal(4);
        try
        {
            bitmap.CopyPixels(new PixelRect(0, 0, 1, 1), pixel, 4, 4);
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(pixel);
        }
    }

    // Collects what the debug log writes while it is listened to
    private sealed class RecordingListener : TraceListener
    {
        private readonly List<string> _lines = [];

        public IReadOnlyList<string> Lines
        {
            get
            {
                lock (_lines)
                {
                    return [.. _lines];
                }
            }
        }

        public override void Write(string? message) => WriteLine(message);

        public override void WriteLine(string? message)
        {
            lock (_lines)
            {
                _lines.Add(message ?? string.Empty);
            }
        }
    }
}
