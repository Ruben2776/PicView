namespace PicView.Core.Panorama;

/// <summary>
/// Decides whether a picture is opened as a sphere on its own, which is what the
/// "open 360° panoramas automatically" setting turns on.
/// <para>
/// Only a file whose XMP metadata declares a GPano panorama opens by itself. A plain 2:1
/// picture stays flat, since the shape alone does not say it is a sphere, but the user can
/// still open it as one.
/// </para>
/// </summary>
public static class PanoramaAutoOpen
{
    /// <summary>
    /// Whether the panorama of the shown image should open without being asked.
    /// </summary>
    /// <param name="panorama">The geometry the image was recognised with, or null when it is not a panorama.</param>
    /// <param name="isEnabled">Whether the setting is on.</param>
    public static bool ShouldOpen(PanoramaInfo? panorama, bool isEnabled)
    {
        return isEnabled && panorama?.Source == PanoramaSource.XmpMetadata;
    }
}
