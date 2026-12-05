using System.Globalization;

namespace PicView.Core.Panorama;

/// <summary>
/// Recognises a spherical panorama, either from Google's GPano XMP metadata (written by phone
/// cameras, 360 cameras and panorama stitchers) or, when the file carries none, from the 2:1 shape
/// an equirectangular panorama always has.
/// <para>
/// The metadata is read with plain string searches rather than an XML parser, because the GPano
/// namespace prefix differs between vendors, the same approach <c>MotionPhotoDetector</c> takes.
/// </para>
/// </summary>
public static class PanoramaDetector
{
    private const string UsePanoramaViewer = "UsePanoramaViewer";
    private const string ProjectionType = "ProjectionType";
    private const string Equirectangular = "equirectangular";

    /// <summary>Images narrower than this are never taken for a panorama from their shape alone.</summary>
    private const uint MinimumHeuristicWidth = 1500;

    /// <summary>How far from exactly 2:1 an image may be and still count as an equirectangular panorama.</summary>
    private const double AspectTolerance = 0.12;

    /// <summary>
    /// The panorama geometry of an image, or <c>null</c> when it is not one.
    /// </summary>
    /// <param name="width">The width of the image in pixels.</param>
    /// <param name="height">The height of the image in pixels.</param>
    /// <param name="xmp">The file's XMP packet, when it has one.</param>
    public static PanoramaInfo? TryDetect(uint width, uint height, string? xmp = null)
    {
        if (width is 0 || height is 0)
        {
            return null;
        }

        var fromMetadata = TryDetectFromMetadata(width, height, xmp);
        if (fromMetadata is not null)
        {
            return fromMetadata;
        }

        // A packet that calls itself another projection is left to the flat viewer, whatever its shape
        return DeclaresAnotherProjection(xmp) ? null : TryDetectFromShape(width, height);
    }

    /// <summary>
    /// Whether the metadata declares a panorama of a projection this viewer cannot draw, such as a cylindrical
    /// or a cubemap one.
    /// </summary>
    private static bool DeclaresAnotherProjection(string? xmp) =>
        !string.IsNullOrEmpty(xmp) &&
        TryReadAttribute(xmp, UsePanoramaViewer, out var viewer) &&
        viewer.Equals("True", StringComparison.OrdinalIgnoreCase) &&
        TryReadAttribute(xmp, ProjectionType, out var projection) &&
        !projection.Equals(Equirectangular, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads the GPano metadata of a file that declares itself a panorama, or returns null when the
    /// packet does not (or says something other than equirectangular, which is all the viewer draws).
    /// </summary>
    private static PanoramaInfo? TryDetectFromMetadata(uint width, uint height, string? xmp)
    {
        if (string.IsNullOrEmpty(xmp))
        {
            return null;
        }

        var declaresPanorama = TryReadAttribute(xmp, UsePanoramaViewer, out var viewer) &&
                               viewer.Equals("True", StringComparison.OrdinalIgnoreCase);
        if (!declaresPanorama)
        {
            return null;
        }

        // A panorama that names another projection (cylindrical, cubemap…) is left to the flat viewer
        if (TryReadAttribute(xmp, ProjectionType, out var projection) &&
            !projection.Equals(Equirectangular, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var fullWidth = ReadUInt(xmp, "FullPanoWidthPixels", width);
        var fullHeight = ReadUInt(xmp, "FullPanoHeightPixels", height);
        var cropLeft = ReadUInt(xmp, "CroppedAreaLeftPixels", 0);
        var cropTop = ReadUInt(xmp, "CroppedAreaTopPixels", 0);

        // A sphere smaller than the image it holds cannot be, so the image decides
        if (fullWidth < width)
        {
            fullWidth = width;
            cropLeft = 0;
        }

        if (fullHeight < height)
        {
            fullHeight = height;
            cropTop = 0;
        }

        var horizontalFov = ReadDouble(xmp, "InitialHorizontalFovDegrees");

        return new PanoramaInfo
        {
            Source = PanoramaSource.XmpMetadata,
            Width = width,
            Height = height,
            FullWidth = fullWidth,
            FullHeight = fullHeight,
            CropLeft = cropLeft,
            CropTop = cropTop,
            PoseHeading = ReadDouble(xmp, "PoseHeadingDegrees"),
            PosePitch = ReadDouble(xmp, "PosePitchDegrees"),
            InitialHorizontalFov = horizontalFov > 0 ? horizontalFov : PanoramaGeometry.DefaultHorizontalFov
        };
    }

    /// <summary>
    /// Takes an image whose shape is the 2:1 of an equirectangular panorama. Every 360° photo the
    /// metadata was stripped from still lands here, and a stitched panorama is never square.
    /// </summary>
    private static PanoramaInfo? TryDetectFromShape(uint width, uint height)
    {
        if (width < MinimumHeuristicWidth)
        {
            return null;
        }

        var ratio = (double)width / height;
        if (Math.Abs(ratio - 2) > AspectTolerance)
        {
            return null;
        }

        return new PanoramaInfo
        {
            Source = PanoramaSource.AspectRatio,
            Width = width,
            Height = height,
            FullWidth = width,
            FullHeight = height,
            CropLeft = 0,
            CropTop = 0
        };
    }

    /// <summary>
    /// Reads a value the packet records for <paramref name="name"/>, whatever prefix it puts in front, in either of the
    /// two forms XMP writes it: the attribute <c>GPano:Name="value"</c> and the element
    /// <c>&lt;GPano:Name&gt;value&lt;/GPano:Name&gt;</c>.
    /// </summary>
    private static bool TryReadAttribute(string packet, string name, out string value)
    {
        value = string.Empty;
        for (var index = packet.IndexOf(name, StringComparison.Ordinal);
             index >= 0;
             index = packet.IndexOf(name, index + name.Length, StringComparison.Ordinal))
        {
            var after = index + name.Length;
            if (after >= packet.Length)
            {
                return false;
            }

            // The element form, whose text runs to the closing tag
            if (packet[after] is '>')
            {
                var end = packet.IndexOf('<', after);
                if (end > after)
                {
                    value = packet[(after + 1)..end].Trim();
                    return true;
                }

                continue;
            }

            // The attribute form, with the spacing the packet may put around the equals sign
            var cursor = after;
            while (cursor < packet.Length && char.IsWhiteSpace(packet[cursor]))
            {
                cursor++;
            }

            if (cursor >= packet.Length || packet[cursor] is not '=')
            {
                continue;
            }

            cursor++;
            while (cursor < packet.Length && char.IsWhiteSpace(packet[cursor]))
            {
                cursor++;
            }

            if (cursor >= packet.Length || packet[cursor] is not ('"' or '\''))
            {
                continue;
            }

            var quote = packet[cursor];
            var valueEnd = packet.IndexOf(quote, cursor + 1);
            if (valueEnd < 0)
            {
                continue;
            }

            value = packet[(cursor + 1)..valueEnd];
            return true;
        }

        return false;
    }

    private static uint ReadUInt(string packet, string name, uint fallback) =>
        TryReadAttribute(packet, name, out var text) &&
        uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;

    private static double ReadDouble(string packet, string name) =>
        TryReadAttribute(packet, name, out var text) &&
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : 0;
}