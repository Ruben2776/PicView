using System.Globalization;
using System.Text;
using ImageMagick;

namespace PicView.Core.Exif;

/// <summary>
///     Builds an <see cref="ExifProfile" /> from ImageMagick attributes and artifacts, for formats whose metadata is
///     not an Exif profile, such as DNG and camera RAW files
/// </summary>
internal static class MagickAttributeExifMapper
{
    /// <summary>
    ///     Maps every attribute and artifact of <paramref name="magick" />
    /// </summary>
    internal static ExifProfile? Map(MagickImage magick)
    {
        // Check both Attributes and Artifacts as RAW metadata can reside in either
        var names = magick.AttributeNames.Concat(magick.ArtifactNames).Distinct(StringComparer.OrdinalIgnoreCase);
        return Map(names.Select(name => (name, magick.GetAttribute(name) ?? magick.GetArtifact(name) ?? string.Empty)));
    }

    /// <summary>
    ///     Maps name and value pairs. Null when every pair is skipped (blank value or ImageMagick's own date: attribute), otherwise a profile.
    /// </summary>
    internal static ExifProfile? Map(IEnumerable<(string Name, string Value)> attributes)
    {
        ExifProfile? profile = null;
        foreach (var (name, val) in attributes)
        {
            if (string.IsNullOrWhiteSpace(val))
            {
                continue;
            }

            // ImageMagick's own file times, such as date:create and date:modify, are not a capture date
            if (name.StartsWith("date:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            profile ??= new ExifProfile();

            // Normalize name to lowercase for easier matching
            var key = name.ToLowerInvariant();

            // --- Date and Time ---
            if (key.Contains("date", StringComparison.OrdinalIgnoreCase) &&
                (key.Contains("create", StringComparison.OrdinalIgnoreCase)
                 || key.Contains("original", StringComparison.OrdinalIgnoreCase)))
            {
                if (DateTime.TryParse(val, CultureInfo.InvariantCulture, out var date))
                {
                    profile.SetValue(ExifTag.DateTimeOriginal,
                        date.ToString("yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture));
                }
            }
            // --- Camera Details ---
            else if (key.Contains("camera.model.name", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:model", StringComparison.OrdinalIgnoreCase))
            {
                profile.SetValue(ExifTag.Model, val);
            }
            else if (key.Contains("camera.make.name", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:make", StringComparison.OrdinalIgnoreCase))
            {
                profile.SetValue(ExifTag.Make, val);
            }
            // --- Exposure Settings ---
            else if (key.Contains("exposure.time", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:exposuretime", StringComparison.OrdinalIgnoreCase))
            {
                if (ExifFunctions.TryParseRational(val, out var rational))
                {
                    profile.SetValue(ExifTag.ExposureTime, rational);
                }
            }
            else if (key.Contains("f.number", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:fnumber", StringComparison.OrdinalIgnoreCase))
            {
                if (ExifFunctions.TryParseRational(val, out var rational))
                {
                    profile.SetValue(ExifTag.FNumber, rational);
                }
            }
            else if (key.Contains("iso", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:isospeedratings", StringComparison.OrdinalIgnoreCase))
            {
                if (ushort.TryParse(val, out var iso))
                {
                    profile.SetValue(ExifTag.ISOSpeedRatings, [iso]);
                }
            }
            else if (key.Contains("exposure.bias", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:exposurebiasvalue", StringComparison.OrdinalIgnoreCase))
            {
                if (ExifFunctions.TryParseSignedRational(val, out var rational))
                {
                    profile.SetValue(ExifTag.ExposureBiasValue, rational);
                }
            }
            // --- Optics ---
            else if (key.Contains("focal.length", StringComparison.OrdinalIgnoreCase)
                     && !key.Contains("35mm", StringComparison.OrdinalIgnoreCase))
            {
                if (ExifFunctions.TryParseRational(val, out var rational))
                {
                    profile.SetValue(ExifTag.FocalLength, rational);
                }
            }
            else if (key.Contains("focal.length.in.35mm", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:focallengthin35mmfilm", StringComparison.OrdinalIgnoreCase))
            {
                if (ushort.TryParse(val, out var num))
                {
                    profile.SetValue(ExifTag.FocalLengthIn35mmFilm, num);
                }
            }
            else if (key.Contains("lens.model", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:lensmodel", StringComparison.OrdinalIgnoreCase))
            {
                profile.SetValue(ExifTag.LensModel, val);
            }

            // --- GPS Coordinates (Lat/Long are Rational Arrays) ---
            else if (key.Contains("gps.latitude", StringComparison.OrdinalIgnoreCase)
                     && !key.Contains("ref", StringComparison.OrdinalIgnoreCase))
            {
                var parts = val.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
                var rationals = parts
                    .Select(p => ExifFunctions.TryParseRational(p, out var r) ? r : default).ToArray();
                if (rationals.Length > 0)
                {
                    profile.SetValue(ExifTag.GPSLatitude, rationals);
                }
            }
            else if (key.Contains("gps.longitude", StringComparison.OrdinalIgnoreCase)
                     && !key.Contains("ref", StringComparison.OrdinalIgnoreCase))
            {
                var parts = val.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
                var rationals = parts
                    .Select(p => ExifFunctions.TryParseRational(p, out var r) ? r : default).ToArray();
                if (rationals.Length > 0)
                {
                    profile.SetValue(ExifTag.GPSLongitude, rationals);
                }
            }
            else if (key.Contains("gps.latituderef", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:gpslatituderef", StringComparison.OrdinalIgnoreCase))
            {
                profile.SetValue(ExifTag.GPSLatitudeRef, val.Trim());
            }
            else if (key.Contains("gps.longituderef", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:gpslongituderef", StringComparison.OrdinalIgnoreCase))
            {
                profile.SetValue(ExifTag.GPSLongitudeRef, val.Trim());
            }

            // --- Shooting Info ---
            else if (key.Contains("white.balance", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:whitebalance", StringComparison.OrdinalIgnoreCase))
            {
                // Typically 0 = Auto, 1 = Manual in EXIF
                if (val.Contains("auto", StringComparison.OrdinalIgnoreCase))
                {
                    profile.SetValue(ExifTag.WhiteBalance, (ushort)0);
                }
                else if (val.Contains("manual", StringComparison.OrdinalIgnoreCase))
                {
                    profile.SetValue(ExifTag.WhiteBalance, (ushort)1);
                }
            }

            // --- Identification & Rights ---
            if (key.Contains("artist", StringComparison.OrdinalIgnoreCase)
                || key.Contains("author", StringComparison.OrdinalIgnoreCase)
                || key.Contains("exif:artist", StringComparison.OrdinalIgnoreCase))
            {
                profile.SetValue(ExifTag.Artist, val);
            }
            else if (key.Contains("copyright", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:copyright", StringComparison.OrdinalIgnoreCase))
            {
                profile.SetValue(ExifTag.Copyright, val);
            }
            else if (key.Contains("software", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:software", StringComparison.OrdinalIgnoreCase))
            {
                profile.SetValue(ExifTag.Software, val);
            }

            // --- Titles & Comments ---
            else if (key.Contains("comment", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:usercomment", StringComparison.OrdinalIgnoreCase))
            {
                // ExifReader expects ASCII/UNICODE prefixing for UserComment
                var bytes = Encoding.ASCII.GetBytes("ASCII\0\0\0" + val);
                profile.SetValue(ExifTag.UserComment, bytes);
            }
            else if (key.Contains("description", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:imagedescription", StringComparison.OrdinalIgnoreCase))
            {
                profile.SetValue(ExifTag.ImageDescription, val);
            }

            // --- Rating ---
            else if (key.Contains("rating", StringComparison.OrdinalIgnoreCase)
                     || key.Contains("exif:rating", StringComparison.OrdinalIgnoreCase))
            {
                if (ushort.TryParse(val, out var rating))
                {
                    profile.SetValue(ExifTag.Rating, rating);
                }
            }

            // --- Color Representation ---
            // Only the Exif tag: ImageMagick's own colorspace attributes, such as jpeg:colorspace, are
            // how the pixels are encoded, not the Exif ColorSpace
            else if (key.Contains("exif:colorspace", StringComparison.OrdinalIgnoreCase))
            {
                if (val.Contains("srgb", StringComparison.OrdinalIgnoreCase))
                {
                    profile.SetValue(ExifTag.ColorSpace, (ushort)1);
                }
                else if (val.Contains("adobe", StringComparison.OrdinalIgnoreCase))
                {
                    profile.SetValue(ExifTag.ColorSpace, (ushort)2);
                }
                else if (ushort.TryParse(val, out var space))
                {
                    profile.SetValue(ExifTag.ColorSpace, space);
                }
            }
        }

        return profile;
    }
}
