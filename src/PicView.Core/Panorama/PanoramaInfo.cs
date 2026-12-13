namespace PicView.Core.Panorama;

/// <summary>
/// How a panorama was recognised.
/// </summary>
public enum PanoramaSource
{
    /// <summary>The file carries Google's GPano XMP metadata declaring an equirectangular panorama.</summary>
    XmpMetadata,

    /// <summary>The image has the 2:1 shape of an equirectangular panorama and nothing else to go by.</summary>
    AspectRatio
}

/// <summary>
/// The geometry a spherical (equirectangular) panorama is drawn with, read from the GPano XMP
/// metadata or taken from the image itself.
/// <para>
/// A panorama that was cropped keeps the size of the full sphere it was cut from, so the
/// part that is present is mapped where it belongs and the missing part stays empty.
/// </para>
/// </summary>
public sealed record PanoramaInfo
{
    /// <summary>What told us this is a panorama.</summary>
    public required PanoramaSource Source { get; init; }

    /// <summary>The width of the image in pixels, which is the width of the part of the sphere that is present.</summary>
    public required uint Width { get; init; }

    /// <summary>The height of the image in pixels.</summary>
    public required uint Height { get; init; }

    /// <summary>The width of the full 360° sphere the image was cut from.</summary>
    public uint FullWidth { get; init; }

    /// <summary>The height of the full 180° sphere the image was cut from.</summary>
    public uint FullHeight { get; init; }

    /// <summary>How far the left edge of the image lies into the full sphere.</summary>
    public uint CropLeft { get; init; }

    /// <summary>How far the top edge of the image lies into the full sphere.</summary>
    public uint CropTop { get; init; }

    /// <summary>The compass direction the panorama was shot towards, in degrees, when the camera recorded it.</summary>
    public double PoseHeading { get; init; }

    /// <summary>The pitch the panorama was shot at, in degrees, when the camera recorded it.</summary>
    public double PosePitch { get; init; }

    /// <summary>The horizontal field of view the panorama was shot with, in degrees.</summary>
    public double InitialHorizontalFov { get; init; } = PanoramaGeometry.DefaultHorizontalFov;

    /// <summary>Whether the image covers the whole sphere horizontally, so its left and right edges join up.</summary>
    public bool WrapsHorizontally => CropLeft == 0 && Width >= FullWidth;

    /// <summary>Whether the image covers the whole sphere vertically, so its top and bottom edges are the poles.</summary>
    public bool WrapsVertically => CropTop == 0 && Height >= FullHeight;

    /// <summary>The mapping this geometry gives the renderer, with the sphere sizes filled in when they were not told.</summary>
    public PanoramaMapping ToMapping() => new(
        (int)Width,
        (int)Height,
        (int)(FullWidth is 0 ? Width : FullWidth),
        (int)(FullHeight is 0 ? Height : FullHeight),
        (int)CropLeft,
        (int)CropTop);
}