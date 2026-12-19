using System.Diagnostics;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using PicView.Core.DebugTools;
using PicView.Core.Panorama;
using SkiaSharp;

namespace PicView.Avalonia.Panorama;

/// <summary>
/// The sphere's pixels: a copy of the shown image, scaled down to at most <see cref="MaximumWidth"/>, with the
/// <see cref="PanoramaInfo"/> that places them in the sphere.
/// <para>
/// A 4096 pixel wide sphere is plenty for a view that fills any screen, and keeps the copy of a 12000 pixel wide phone
/// panorama to 32 MB rather than 280 MB.
/// </para>
/// <para>
/// It is shared by reference count, as the render thread draws it while the UI thread may already have let go of it.
/// The count starts at 1, for the creator. Whoever keeps it calls <see cref="Acquire"/> and, once done,
/// <see cref="Release"/>; the last <see cref="Release"/> disposes <see cref="Image"/>.
/// </para>
/// </summary>
internal sealed class PanoramaTexture
{
    /// <summary>The widest sphere that is kept, wider images being scaled down.</summary>
    public const int MaximumWidth = 4096;

    /// <summary>How many source rows a wide image is copied in at a time, so the copy never holds it whole.</summary>
    private const int BandHeight = 256;

    private int _references = 1;

    /// <param name="image">The pixels, which the texture now owns.</param>
    /// <param name="info">Where <paramref name="image"/> sits in the sphere, measured in its own pixels.</param>
    internal PanoramaTexture(SKImage image, PanoramaInfo info)
    {
        Image = image;
        Info = info;
    }

    /// <summary>The pixels: a raster image, in Bgra8888 premultiplied, in the color space the image was cached in.</summary>
    public SKImage Image { get; }

    /// <summary>The panorama, with its sizes and crop measured in the pixels of <see cref="Image"/>.</summary>
    public PanoramaInfo Info { get; }

    /// <summary>
    /// Copies <paramref name="bitmap"/>, scaled down to at most <paramref name="maximumWidth"/> pixels wide. A wider
    /// bitmap is copied a band of rows at a time, so the copy holds only one band at full size.
    /// </summary>
    /// <param name="bitmap">The image the panorama shows, which the caller keeps from being disposed if it can.</param>
    /// <param name="info">The panorama, measured in the pixels of <paramref name="bitmap"/>.</param>
    /// <param name="token">Stops the copy between bands.</param>
    /// <param name="maximumWidth">The widest texture to make.</param>
    /// <param name="beforeBand">Called before every copy from <paramref name="bitmap"/>. Returning false stops the
    /// copy.</param>
    /// <returns>
    /// The texture, which the caller owns one reference to, or null when the bitmap's format is not 32 bit RGBA or
    /// BGRA, the bitmap was disposed, or the copy was stopped or cancelled.
    /// </returns>
    /// <remarks>Does a few milliseconds of CPU work for a large image: call it off the UI thread.</remarks>
    public static PanoramaTexture? FromBitmap(Bitmap bitmap, PanoramaInfo info, CancellationToken token,
        int maximumWidth = MaximumWidth, Func<bool>? beforeBand = null)
    {
        SKImage? image = null;
        try
        {
            if (ColorTypeOf(bitmap.Format) is not { } colorType)
            {
                return null;
            }

            var alphaType = bitmap.AlphaFormat switch
            {
                AlphaFormat.Unpremul => SKAlphaType.Unpremul,
                AlphaFormat.Opaque => SKAlphaType.Opaque,
                _ => SKAlphaType.Premul
            };

            var size = bitmap.PixelSize;
            if (size.Width <= 0 || size.Height <= 0 || maximumWidth <= 0)
            {
                return null;
            }

            var width = Math.Min(size.Width, maximumWidth);
            var height = Math.Max(1, (int)Math.Round(size.Height * (double)width / size.Width));
            image = size.Width > maximumWidth
                ? CopyInBands(bitmap, size, colorType, alphaType, width, height, token, beforeBand)
                : CopyWhole(bitmap, size, colorType, alphaType, token, beforeBand);
            if (image is null)
            {
                return null;
            }

            var texture = new PanoramaTexture(image, Rescale(info, size.Width, width, height));
            image = null;
            return texture;
        }
        catch (OperationCanceledException)
        {
            // Routine: the sphere closed, or another image was shown, while it was copied
            return null;
        }
        catch (Exception e)
        {
            // A disposed bitmap, or a bitmap too large to copy
            DebugHelper.LogDebug(nameof(PanoramaTexture), nameof(FromBitmap), e);
            return null;
        }
        finally
        {
            image?.Dispose();
        }
    }

    /// <summary>
    /// Takes another reference, for a caller that already holds one, and returns this texture.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The last reference was released already.</exception>
    public PanoramaTexture Acquire()
    {
        if (Interlocked.Increment(ref _references) <= 1)
        {
            // Back to none, so a stray Release later cannot count down to zero and dispose the image again
            Interlocked.Decrement(ref _references);
            throw new ObjectDisposedException(nameof(PanoramaTexture));
        }

        return this;
    }

    /// <summary>
    /// Lets go of a reference, disposing <see cref="Image"/> with the last one. Safe on any thread.
    /// </summary>
    public void Release()
    {
        var left = Interlocked.Decrement(ref _references);
        if (left == 0)
        {
            Image.Dispose();
            return;
        }

        if (left < 0)
        {
            Debug.Fail($"{nameof(PanoramaTexture)} was released more often than it was acquired.");
        }
    }

    // The bitmap whole, in one copy. It is at most as wide as the texture, so this holds no more than the texture
    private static SKImage? CopyWhole(Bitmap bitmap, PixelSize size, SKColorType colorType, SKAlphaType alphaType,
        CancellationToken token, Func<bool>? beforeBand)
    {
        token.ThrowIfCancellationRequested();
        if (beforeBand?.Invoke() == false)
        {
            return null;
        }

        using var pixels = new SKBitmap(new SKImageInfo(size.Width, size.Height, colorType, alphaType));
        bitmap.CopyPixels(new PixelRect(size), pixels.GetPixels(), pixels.ByteCount, pixels.RowBytes);
        if (colorType is SKColorType.Bgra8888 && alphaType is not SKAlphaType.Unpremul)
        {
            // Immutable, the image shares the pixels rather than copying them
            pixels.SetImmutable();
            return SKImage.FromBitmap(pixels);
        }

        using var surface = CreateSurface(size.Width, size.Height);
        using var source = SKImage.FromPixels(pixels.Info, pixels.GetPixels(), pixels.RowBytes);
        surface.Canvas.DrawImage(source, 0, 0);
        return surface.Snapshot();
    }

    // A band of rows at a time into one reused buffer, each drawn scaled into the texture
    private static SKImage? CopyInBands(Bitmap bitmap, PixelSize size, SKColorType colorType, SKAlphaType alphaType,
        int width, int height, CancellationToken token, Func<bool>? beforeBand)
    {
        // Rows scale by the texture's own height, so the last band ends on its bottom edge
        var scale = (double)height / size.Height;
        // Each band takes a few rows of its neighbors on either side, which the filter reads past the source rectangle,
        // so where two bands meet the texture matches one draw of the whole bitmap rather than showing a seam
        var overlap = (int)Math.Ceiling(1 / scale) + 1;
        var bandRows = Math.Min(size.Height, BandHeight + 2 * overlap);
        var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);

        using var surface = CreateSurface(width, height);
        using var band = new SKBitmap(new SKImageInfo(size.Width, bandRows, colorType, alphaType));
        for (var y = 0; y < size.Height; y += BandHeight)
        {
            token.ThrowIfCancellationRequested();
            if (beforeBand?.Invoke() == false)
            {
                return null;
            }

            var rows = Math.Min(BandHeight, size.Height - y);
            var top = Math.Max(0, y - overlap);
            var bottom = Math.Min(size.Height, y + rows + overlap);
            bitmap.CopyPixels(new PixelRect(0, top, size.Width, bottom - top), band.GetPixels(), band.ByteCount,
                band.RowBytes);

            using var source = SKImage.FromPixels(new SKImageInfo(size.Width, bottom - top, colorType, alphaType),
                band.GetPixels(), band.RowBytes);
            var sourceRect = SKRect.Create(0, y - top, size.Width, rows);
            var destinationRect = new SKRect(0, (float)(y * scale), width, (float)((y + rows) * scale));
            surface.Canvas.DrawImage(source, sourceRect, destinationRect, sampling);
        }

        return surface.Snapshot();
    }

    private static SKSurface CreateSurface(int width, int height) =>
        SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul))
        ?? throw new InvalidOperationException($"Could not create a {width}x{height} surface.");

    // The crop of a panorama is measured against the full sphere, so it scales with the image
    private static PanoramaInfo Rescale(PanoramaInfo info, int sourceWidth, int width, int height)
    {
        var scale = (double)width / sourceWidth;
        return info with
        {
            Width = (uint)width,
            Height = (uint)height,
            FullWidth = (uint)Math.Max(width, (int)Math.Round(info.FullWidth * scale)),
            FullHeight = (uint)Math.Max(height, (int)Math.Round(info.FullHeight * scale)),
            CropLeft = (uint)Math.Round(info.CropLeft * scale),
            CropTop = (uint)Math.Round(info.CropTop * scale)
        };
    }

    private static SKColorType? ColorTypeOf(PixelFormat? format)
    {
        if (format == PixelFormat.Bgra8888)
        {
            return SKColorType.Bgra8888;
        }

        if (format == PixelFormat.Rgba8888)
        {
            return SKColorType.Rgba8888;
        }

        return null;
    }
}
