using System.Numerics;

namespace PicView.Core.Panorama;

/// <summary>
/// Where the viewer looks from the inside of the sphere: the direction and how wide the view is.
/// </summary>
/// <param name="Yaw">The heading in radians, 0 looking at the middle of the image.</param>
/// <param name="Pitch">The elevation in radians, positive looking up.</param>
/// <param name="VerticalFieldOfView">The vertical field of view in radians.</param>
public readonly record struct PanoramaCamera(double Yaw, double Pitch, double VerticalFieldOfView)
{
    /// <summary>The camera turned to <paramref name="yawDegrees"/> and <paramref name="pitchDegrees"/>.</summary>
    public static PanoramaCamera FromDegrees(double yawDegrees, double pitchDegrees, double verticalFovDegrees) =>
        new(yawDegrees * PanoramaGeometry.DegreesToRadians,
            pitchDegrees * PanoramaGeometry.DegreesToRadians,
            verticalFovDegrees * PanoramaGeometry.DegreesToRadians);
}

/// <summary>
/// The arithmetic of the view of the sphere: where the camera looks, and how wide its view is.
/// Pure and allocation free, so it can be tested without UI (ADR-0054 style). The shader that draws the sphere
/// (<c>PanoramaShader</c>) turns each pixel into a point of the sphere with <see cref="Basis"/>.
/// <para>
/// The sphere is described the way an equirectangular image lays it out: longitude runs from the
/// middle of the image at 0 to ±180° at its edges, and latitude runs from +90° at the top edge to
/// −90° at the bottom one.
/// </para>
/// </summary>
public static class PanoramaGeometry
{
    public const double DegreesToRadians = Math.PI / 180.0;

    public const double RadiansToDegrees = 180.0 / Math.PI;

    /// <summary>The vertical field of view a panorama opens with, giving about a 100° wide view at 16:9.</summary>
    public const double DefaultVerticalFov = 70;

    /// <summary>The horizontal field of view an image claims when its metadata names none.</summary>
    public const double DefaultHorizontalFov = 90;

    /// <summary>The narrowest view the viewer zooms into.</summary>
    public const double MinVerticalFov = 15;

    /// <summary>The widest view the viewer zooms out to.</summary>
    public const double MaxVerticalFov = 100;

    /// <summary>How far up or down the view may turn, keeping it off the pole where the projection degenerates.</summary>
    public const double MaxPitchDegrees = 85;

    /// <summary>Wraps <paramref name="degrees"/> into <c>[0, 360)</c>.</summary>
    public static double WrapDegrees(double degrees)
    {
        var wrapped = degrees % 360;
        return wrapped < 0 ? wrapped + 360 : wrapped;
    }

    /// <summary>
    /// The direction the camera looks at, the direction of its right hand, and its up, all unit vectors
    /// with X to the right, Y up and Z into the image.
    /// </summary>
    public static (Vector3 Forward, Vector3 Right, Vector3 Up) Basis(in PanoramaCamera camera)
    {
        var (sinYaw, cosYaw) = Math.SinCos(camera.Yaw);
        var (sinPitch, cosPitch) = Math.SinCos(camera.Pitch);

        var forward = new Vector3(
            (float)(sinYaw * cosPitch),
            (float)sinPitch,
            (float)(cosYaw * cosPitch));
        var right = new Vector3((float)cosYaw, 0, (float)-sinYaw);

        // forward × right, which points up for this handedness
        var up = new Vector3(
            (float)(-sinPitch * sinYaw),
            (float)cosPitch,
            (float)(-sinPitch * cosYaw));

        return (forward, right, up);
    }

    /// <summary>
    /// The vertical field of view that keeps a horizontal one of <paramref name="horizontalFovDegrees"/> on a
    /// view of <paramref name="aspectRatio"/>.
    /// </summary>
    public static double VerticalFovForHorizontal(double horizontalFovDegrees, double aspectRatio)
    {
        if (aspectRatio <= 0)
        {
            return horizontalFovDegrees;
        }

        var horizontal = horizontalFovDegrees * DegreesToRadians;
        var vertical = 2 * Math.Atan(Math.Tan(horizontal / 2) / aspectRatio);
        return vertical * RadiansToDegrees;
    }

    /// <summary>Clamps a vertical field of view into what the viewer allows.</summary>
    public static double ClampVerticalFov(double degrees) =>
        Math.Clamp(degrees, MinVerticalFov, MaxVerticalFov);

    /// <summary>Clamps a pitch into what the viewer allows, so the view never turns past the pole.</summary>
    public static double ClampPitch(double degrees) =>
        Math.Clamp(degrees, -MaxPitchDegrees, MaxPitchDegrees);
}