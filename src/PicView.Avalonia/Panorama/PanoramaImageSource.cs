using ImageMagick;
using PicView.Core.DebugTools;
using PicView.Core.Panorama;

namespace PicView.Avalonia.Panorama;

/// <summary>
/// The pixels of a panorama, ready for <see cref="PanoramaRenderer"/> to sample, and the mapping that
/// places them in the sphere.
/// <para>
/// A 4096 pixel wide sphere is plenty for a view that fills any screen, so the image is scaled down to
/// that on load. That keeps a 12000 pixel wide phone panorama from taking 90 MB of memory, and keeps a
/// redraw of the view in the few milliseconds a drag needs.
/// </para>
/// </summary>
public sealed class PanoramaImageSource : IDisposable
{
    /// <summary>The widest sphere that is kept, wider images being scaled down.</summary>
    private const int MaximumWidth = 4096;

    private bool _isDisposed;

    private PanoramaImageSource(PanoramaInfo info, byte[] pixels, PanoramaMapping mapping)
    {
        Info = info;
        Pixels = pixels;
        Mapping = mapping;
    }

    /// <summary>The panorama the pixels belong to.</summary>
    public PanoramaInfo Info { get; }

    /// <summary>The pixels as 32 bit BGRA, row by row.</summary>
    public byte[] Pixels { get; }

    /// <summary>Where the pixels sit in the sphere.</summary>
    public PanoramaMapping Mapping { get; }

    /// <summary>
    /// Reads <paramref name="file"/> into memory as a sphere. Returns null when it cannot be read, so the
    /// viewer can fall back to the flat image.
    /// </summary>
    /// <remarks>Does its own disk and CPU work: call it off the UI thread.</remarks>
    public static PanoramaImageSource? Load(PanoramaInfo info, FileInfo file)
    {
        try
        {
            if (!file.Exists)
            {
                return null;
            }

            using var image = new MagickImage(file);
            image.AutoOrient();

            var originalWidth = image.Width;
            var originalHeight = image.Height;
            if (originalWidth is 0 || originalHeight is 0)
            {
                return null;
            }

            if (image.Width > MaximumWidth)
            {
                image.Resize(new MagickGeometry(MaximumWidth, 0));
            }

            var pixels = image.GetPixels().ToByteArray(PixelMapping.BGRA);
            if (pixels is null)
            {
                return null;
            }

            // The crop of a panorama is measured against the full sphere, so it scales with the image
            var scale = (double)image.Width / originalWidth;
            var mapping = new PanoramaMapping(
                (int)image.Width,
                (int)image.Height,
                Math.Max((int)image.Width, (int)Math.Round(info.FullWidth * scale)),
                Math.Max((int)image.Height, (int)Math.Round(info.FullHeight * scale)),
                (int)Math.Round(info.CropLeft * scale),
                (int)Math.Round(info.CropTop * scale));

            var scaled = info with
            {
                Width = image.Width,
                Height = image.Height,
                FullWidth = (uint)mapping.FullWidth,
                FullHeight = (uint)mapping.FullHeight,
                CropLeft = (uint)mapping.CropLeft,
                CropTop = (uint)mapping.CropTop
            };

            return new PanoramaImageSource(scaled, pixels, mapping);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(PanoramaImageSource), nameof(Load), e);
            return null;
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        // The pixels are needed only while the sphere is shown
        Array.Clear(Pixels);
    }
}