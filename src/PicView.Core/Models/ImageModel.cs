using System.Diagnostics;
using PicView.Core.ImageDecoding;
using PicView.Core.MotionPhoto;
using PicView.Core.Navigation.Tiff;
using PicView.Core.Panorama;

namespace PicView.Core.Models;

[DebuggerDisplay("{FileInfo.Name}, {PixelWidth}x{PixelHeight}")]
public class ImageModel : IDisposable
{
    public object? Image { get; set; }
    public FileInfo? FileInfo { get; set; }
    public uint PixelWidth { get; set; }
    public uint PixelHeight { get; set; }
    public ImageType ImageType { get; set; }
    public TiffNavigationInfo? TiffNavigation { get; set; }
    public MotionPhotoInfo? MotionPhoto { get; set; }

    /// <summary>
    /// The sphere a 360° photo is shown in, or null when the image is not a panorama. Only the geometry is
    /// recorded here; the pixels come from the cached bitmap when the sphere opens.
    /// </summary>
    public PanoramaInfo? Panorama { get; set; }

    /// <summary>
    /// The SVG file a Single Image was drawn from, when the model names no <see cref="FileInfo"/>: the temp file
    /// that holds pasted SVG code. It is there to read the SVG's source again, never to browse from.
    /// </summary>
    public string? SvgSourcePath { get; set; }

    /// <summary>
    /// Whether <see cref="FileInfo"/> is an SVG that states no size, so it cannot be written turned, flipped or resized
    /// and still be an SVG.
    /// </summary>
    public bool IsSvgWithoutSize { get; set; }

    public void Dispose()
    {
        if (Image is IDisposable img)
        {
            img.Dispose();
        }

        if (TiffNavigation is not null)
        {
            foreach (var page in TiffNavigation.Pages)
            {
                if (page is IDisposable disposable)
                {
                    disposable.Dispose();
                }
            }
        }
        GC.SuppressFinalize(this);
    }
}