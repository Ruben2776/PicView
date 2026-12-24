using System.Globalization;
using System.Text.RegularExpressions;
using ImageMagick;
using PicView.Core.Localization;

namespace PicView.Core.Exif;

public static partial class GpsHelper
{
    private const uint SecondsDenominator = 10_000;
    private const uint AltitudeDenominator = 1_000;
    private const double MaxAltitudeMeters = 1_000_000d;

    [GeneratedRegex("""^\s*(?<pre>[NSEW])?\s*(?<deg>[+-]?\d+(?:\.\d+)?)\s*(?:[°º˚]|[dD](?:eg)?)?\s*(?:(?<min>\d+(?:\.\d+)?)\s*(?:['′’]|[mM](?:in)?)?)?\s*(?:(?<sec>\d+(?:\.\d+)?)\s*(?:["″”]|[sS](?:ec)?)?)?\s*(?<suf>[NSEW])?\s*$""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CoordinateRegex();

    /// <summary>
    /// Gets the GPS values from the provided EXIF profile, or null when it has no location.
    /// </summary>
    /// <param name="profile">The EXIF profile.</param>
    /// <returns>An array containing the latitude, longitude, Google Maps link, and Bing Maps link.</returns>
    public static string?[]? GetGpsValues(IExifProfile? profile)
    {
        if (profile is null)
        {
            return null;
        }

        var gpsLong = profile.GetValue(ExifTag.GPSLongitude);
        var gpsLongRef = profile.GetValue(ExifTag.GPSLongitudeRef);
        var gpsLatitude = profile.GetValue(ExifTag.GPSLatitude);
        var gpsLatitudeRef = profile.GetValue(ExifTag.GPSLatitudeRef);

        if (gpsLong?.Value is not { Length: >= 3 } || gpsLongRef is null ||
            gpsLatitude?.Value is not { Length: >= 3 } || gpsLatitudeRef is null)
        {
            return null;
        }

        // Some cameras write the tags as 0/0 when they have no fix. A real zero, such as on the equator, is 0/1
        if (HasEmptyPart(gpsLatitude.Value) || HasEmptyPart(gpsLong.Value))
        {
            return null;
        }

        var latitudeValue = GetCoordinates(gpsLatitudeRef.ToString(), gpsLatitude.Value)
            .ToString(CultureInfo.InvariantCulture);
        var longitudeValue =
            GetCoordinates(gpsLongRef.ToString(), gpsLong.Value).ToString(CultureInfo.InvariantCulture);

        var googleLink = $"https://www.google.com/maps/search/?api=1&query={latitudeValue},{longitudeValue}";
        var bingLink = $"https://bing.com/maps/default.aspx?cp={latitudeValue}~{longitudeValue}&lvl=16.0&sty=c";

        var latitudeString =
            $"{gpsLatitude.Value[0]}\u00b0{gpsLatitude.Value[1]}'{gpsLatitude.Value[2].ToDouble().ToString("0.##", CultureInfo.InvariantCulture)}\"{gpsLatitudeRef}";
        var longitudeString =
            $"{gpsLong.Value[0]}\u00b0{gpsLong.Value[1]}'{gpsLong.Value[2].ToDouble().ToString("0.##", CultureInfo.InvariantCulture)}\"{gpsLongRef}";

        return [latitudeString, longitudeString, googleLink, bingLink];

        static bool HasEmptyPart(Rational[] rationals) =>
            rationals[0].Denominator == 0 || rationals[1].Denominator == 0 || rationals[2].Denominator == 0;

        double GetCoordinates(string gpsRef, IReadOnlyList<Rational> rationals)
        {
            var degrees = rationals[0].ToDouble();
            var minutes = rationals[1].ToDouble();
            var seconds = rationals[2].ToDouble();

            var coordinate = degrees + minutes / 60d + seconds / 3600d;
            if (gpsRef.Trim().Equals("S", StringComparison.OrdinalIgnoreCase) ||
                gpsRef.Trim().Equals("W", StringComparison.OrdinalIgnoreCase))
            {
                coordinate *= -1;
            }

            return coordinate;
        }
    }

    /// <summary>
    /// Gets the altitude in meters from the provided EXIF profile, negative below sea level.
    /// </summary>
    internal static double? GetAltitude(IExifProfile? profile)
    {
        var altitude = profile?.GetValue(ExifTag.GPSAltitude)?.Value;
        // Some cameras write 0/0 when they have no fix. A real zero, at sea level, is 0/1
        if (altitude is not { Denominator: not 0 })
        {
            return null;
        }

        var meters = altitude.Value.ToDouble();
        return profile?.GetValue(ExifTag.GPSAltitudeRef)?.Value is 1 ? -meters : meters;
    }

    /// <summary>
    /// Sets the GPS latitude, either as decimal degrees (<c>40.446195</c>, <c>-33.8688</c>) or degrees, minutes
    /// and seconds (<c>40°26'46.8"N</c>, <c>33°52'7.68"S</c>). A direction letter may also be put in front.
    /// </summary>
    public static Task<bool> AddLatitude(FileInfo? fileInfo, string? value) =>
        AddCoordinate(fileInfo, value, isLatitude: true, nameof(AddLatitude));

    /// <summary>
    /// Sets the GPS longitude, either as decimal degrees (<c>-74.006</c>) or degrees, minutes and seconds
    /// (<c>74°0'21.6"W</c>, <c>W 74°0'21.6"</c>).
    /// </summary>
    public static Task<bool> AddLongitude(FileInfo? fileInfo, string? value) =>
        AddCoordinate(fileInfo, value, isLatitude: false, nameof(AddLongitude));

    /// <summary>
    /// Sets the GPS altitude in meters, negative below sea level. An <c>m</c> or the localized meter unit may trail it.
    /// </summary>
    public static Task<bool> AddAltitude(FileInfo? fileInfo, string? value) =>
        ExifFunctions.TryUpdateImageProfileAsync(fileInfo, magickImage =>
        {
            if (!TryParseAltitude(value, out var altitude))
            {
                return false;
            }

            var profile = magickImage.GetExifProfile() ?? new ExifProfile();
            var absolute = Math.Abs(altitude);
            var numerator = (uint)Math.Round(absolute * AltitudeDenominator, MidpointRounding.AwayFromZero);
            profile.SetValue(ExifTag.GPSAltitude, new Rational(numerator, AltitudeDenominator));
            profile.SetValue(ExifTag.GPSAltitudeRef, (byte)(altitude < 0 ? 1 : 0));
            magickImage.SetProfile(profile);
            return true;
        }, nameof(GpsHelper), nameof(AddAltitude));

    private static Task<bool> AddCoordinate(FileInfo? fileInfo, string? value, bool isLatitude, string methodName) =>
        ExifFunctions.TryUpdateImageProfileAsync(fileInfo, magickImage =>
        {
            if (!TryParseCoordinate(value, isLatitude, out var coordinate, out var reference))
            {
                return false;
            }

            var profile = magickImage.GetExifProfile() ?? new ExifProfile();
            var dms = ToDmsRationals(coordinate);
            if (isLatitude)
            {
                profile.SetValue(ExifTag.GPSLatitude, dms);
                profile.SetValue(ExifTag.GPSLatitudeRef, reference);
            }
            else
            {
                profile.SetValue(ExifTag.GPSLongitude, dms);
                profile.SetValue(ExifTag.GPSLongitudeRef, reference);
            }

            magickImage.SetProfile(profile);
            return true;
        }, nameof(GpsHelper), methodName);

    internal static bool TryParseCoordinate(string? input, bool isLatitude, out double coordinate, out string reference)
    {
        coordinate = 0;
        reference = isLatitude ? "N" : "E";

        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var match = CoordinateRegex().Match(input.Trim());
        if (!match.Success)
        {
            return false;
        }

        var prefix = match.Groups["pre"].Value;
        var suffix = match.Groups["suf"].Value;
        if (prefix.Length > 0 && suffix.Length > 0)
        {
            return false;
        }

        var direction = prefix.Length > 0 ? prefix : suffix;
        if (direction.Length > 0)
        {
            var d = char.ToUpperInvariant(direction[0]);
            if (isLatitude ? d is not ('N' or 'S') : d is not ('E' or 'W'))
            {
                return false;
            }
        }

        var degreesText = match.Groups["deg"].Value;
        if (!double.TryParse(degreesText, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var degrees))
        {
            return false;
        }

        var hasMinutes = match.Groups["min"].Success;
        var hasSeconds = match.Groups["sec"].Success;
        if (hasMinutes && degreesText.Contains('.'))
        {
            return false;
        }

        if (hasSeconds && (!hasMinutes || match.Groups["min"].Value.Contains('.')))
        {
            return false;
        }

        var minutes = 0d;
        if (hasMinutes && !double.TryParse(match.Groups["min"].Value, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out minutes))
        {
            return false;
        }

        var seconds = 0d;
        if (hasSeconds && !double.TryParse(match.Groups["sec"].Value, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out seconds))
        {
            return false;
        }

        if (minutes is < 0 or >= 60 || seconds is < 0 or >= 60)
        {
            return false;
        }

        var magnitude = Math.Abs(degrees) + minutes / 60d + seconds / 3600d;
        var maxAbs = isLatitude ? 90d : 180d;
        if (!double.IsFinite(magnitude) || magnitude > maxAbs)
        {
            return false;
        }

        var isNegative = degrees < 0 || (degrees == 0 && degreesText.StartsWith('-'));
        if (direction.Length > 0)
        {
            var negativeDirection = isLatitude ? 'S' : 'W';
            if (char.ToUpperInvariant(direction[0]) == negativeDirection)
            {
                isNegative = true;
            }
            else if (isNegative)
            {
                return false;
            }
        }

        reference = isLatitude
            ? isNegative ? "S" : "N"
            : isNegative ? "W" : "E";
        coordinate = isNegative ? -magnitude : magnitude;
        return true;
    }

    internal static bool TryParseAltitude(string? input, out double meters)
    {
        meters = 0;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var span = input.AsSpan().Trim();
        var end = 0;
        while (end < span.Length &&
               (char.IsAsciiDigit(span[end]) || span[end] is '+' or '-' or '.' or 'e' or 'E'))
        {
            end++;
        }

        if (end == 0)
        {
            return false;
        }

        var number = span[..end];
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
            !double.TryParse(number, NumberStyles.Float, CultureInfo.CurrentCulture, out parsed))
        {
            return false;
        }

        var unit = span[end..].Trim();
        if (unit.Length > 0 && !IsMeterUnit(unit))
        {
            return false;
        }

        if (!double.IsFinite(parsed) || Math.Abs(parsed) > MaxAltitudeMeters)
        {
            return false;
        }

        meters = parsed;
        return true;
    }

    private static bool IsMeterUnit(ReadOnlySpan<char> unit)
    {
        if (unit.Equals("m", StringComparison.OrdinalIgnoreCase) ||
            unit.Equals("meter", StringComparison.OrdinalIgnoreCase) ||
            unit.Equals("meters", StringComparison.OrdinalIgnoreCase) ||
            unit.Equals("metre", StringComparison.OrdinalIgnoreCase) ||
            unit.Equals("metres", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var localized = TranslationManager.Translation.Meter;
        return !string.IsNullOrWhiteSpace(localized) &&
               unit.Equals(localized.AsSpan().Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static Rational[] ToDmsRationals(double coordinate)
    {
        const long secondsPerDegree = 3600L * SecondsDenominator;
        const long secondsPerMinute = 60L * SecondsDenominator;

        var total = (long)Math.Round(Math.Abs(coordinate) * 3600d * SecondsDenominator,
            MidpointRounding.AwayFromZero);
        var degrees = (uint)(total / secondsPerDegree);
        var remainder = total % secondsPerDegree;
        var minutes = (uint)(remainder / secondsPerMinute);
        var secondsNumerator = (uint)(remainder % secondsPerMinute);

        return
        [
            new Rational(degrees, 1),
            new Rational(minutes, 1),
            new Rational(secondsNumerator, SecondsDenominator)
        ];
    }
}