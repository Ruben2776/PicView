namespace PicView.Core.Panorama;

/// <summary>
/// Decides whether a picture is opened as a sphere on its own, which is what the
/// "open 2:1 photos as panoramas" setting turns on.
/// <para>
/// The shape has to be almost exactly 2:1 here, stricter than the tolerance the detector
/// uses: an image that only nearly has the shape is fine to draw as a sphere when the user
/// asks for it, but wrong to take over the window with unasked. A file whose metadata says
/// it is an equirectangular panorama is trusted whatever its size.
/// </para>
/// </summary>
public static class PanoramaAutoOpen
{
    /// <summary>How far from exactly 2:1 an image may be and still open by itself.</summary>
    public const double TwoToOneTolerance = 0.05;

    /// <summary>
    /// Whether the panorama of the shown image should open without being asked.
    /// </summary>
    /// <param name="panorama">The geometry the image was recognised with, or null when it is not a panorama.</param>
    /// <param name="isEnabled">Whether the setting is on.</param>
    public static bool ShouldOpen(PanoramaInfo? panorama, bool isEnabled)
    {
        if (!isEnabled || panorama is null)
        {
            return false;
        }

        if (panorama.Source == PanoramaSource.XmpMetadata)
        {
            return true;
        }

        if (panorama.Width is 0 || panorama.Height is 0)
        {
            return false;
        }

        var ratio = (double)panorama.Width / panorama.Height;
        return Math.Abs(ratio - 2) <= TwoToOneTolerance;
    }
}