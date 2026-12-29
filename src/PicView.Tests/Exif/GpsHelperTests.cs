using ImageMagick;
using PicView.Core.Exif;

namespace PicView.Tests.Exif;

[Collection("Sequential")]
public class GpsHelperTests : IDisposable
{
    private readonly string _directory =
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"picview-gps-{Guid.NewGuid():N}")).FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // Cleaning up the temp directory is best effort
        }
    }

    // What a camera writes when it has no fix
    private static readonly Rational Empty = new(0, 0, false);

    [Fact]
    public void GetGpsValues_EmptyTags_ReturnsNull()
    {
        var profile = Location([Empty, Empty, Empty], "N", [Empty, Empty, Empty], "E");

        Assert.Null(GpsHelper.GetGpsValues(profile));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void GetGpsValues_OneEmptyLatitudePart_ReturnsNull(int part)
    {
        Rational[] latitude = [new(55, 1, false), new(30, 1, false), new(0, 1, false)];
        latitude[part] = Empty;
        var profile = Location(latitude, "N", [new(12, 1, false), new(15, 1, false), new(0, 1, false)], "E");

        Assert.Null(GpsHelper.GetGpsValues(profile));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void GetGpsValues_OneEmptyLongitudePart_ReturnsNull(int part)
    {
        Rational[] longitude = [new(12, 1, false), new(15, 1, false), new(0, 1, false)];
        longitude[part] = Empty;
        var profile = Location([new(55, 1, false), new(30, 1, false), new(0, 1, false)], "N", longitude, "E");

        Assert.Null(GpsHelper.GetGpsValues(profile));
    }

    [Fact]
    public void GetGpsValues_OnTheEquator_IsALocation()
    {
        var profile = Location([new(0, 1, false), new(0, 1, false), new(0, 1, false)], "N",
            [new(12, 1, false), new(15, 1, false), new(0, 1, false)], "E");

        Assert.Equal(
        [
            "0°0'0\"N",
            "12°15'0\"E",
            "https://www.google.com/maps/search/?api=1&query=0,12.25",
            "https://bing.com/maps/default.aspx?cp=0~12.25&lvl=16.0&sty=c"
        ], GpsHelper.GetGpsValues(profile));
    }

    [Fact]
    public void GetGpsValues_OnThePrimeMeridian_IsALocation()
    {
        var profile = Location([new(51, 1, false), new(30, 1, false), new(0, 1, false)], "N",
            [new(0, 1, false), new(0, 1, false), new(0, 100, false)], "E");

        Assert.Equal(
        [
            "51°30'0\"N",
            "0°0'0\"E",
            "https://www.google.com/maps/search/?api=1&query=51.5,0",
            "https://bing.com/maps/default.aspx?cp=51.5~0&lvl=16.0&sty=c"
        ], GpsHelper.GetGpsValues(profile));
    }

    [Fact]
    public void GetGpsValues_OrdinaryLocation_GivesTheCoordinatesAndLinks()
    {
        var profile = Location([new(33, 1, false), new(45, 1, false), new(900, 100, false)], "S",
            [new(70, 1, false), new(30, 1, false), new(1800, 100, false)], "W");

        Assert.Equal(
        [
            "33°45'9\"S",
            "70°30'18\"W",
            "https://www.google.com/maps/search/?api=1&query=-33.7525,-70.505",
            "https://bing.com/maps/default.aspx?cp=-33.7525~-70.505&lvl=16.0&sty=c"
        ], GpsHelper.GetGpsValues(profile));
    }

    private static ExifProfile Location(Rational[] latitude, string latitudeRef, Rational[] longitude,
        string longitudeRef)
    {
        var profile = new ExifProfile();
        profile.SetValue(ExifTag.GPSLatitude, latitude);
        profile.SetValue(ExifTag.GPSLatitudeRef, latitudeRef);
        profile.SetValue(ExifTag.GPSLongitude, longitude);
        profile.SetValue(ExifTag.GPSLongitudeRef, longitudeRef);
        return profile;
    }

    [Theory]
    [InlineData("40.446195", true, 40.446195, "N")]
    [InlineData("-33.8688", true, -33.8688, "S")]
    [InlineData("40°26'46.8\"N", true, 40.44633333333333, "N")]
    [InlineData("33°52'7.68\"S", true, -33.8688, "S")]
    [InlineData("40°26.78'N", true, 40.44633333333333, "N")]
    [InlineData("40 26 46.8 N", true, 40.44633333333333, "N")]
    [InlineData("40d26m46.8sN", true, 40.44633333333333, "N")]
    [InlineData("S 40", true, -40, "S")]
    [InlineData("90", true, 90, "N")]
    [InlineData("2.2945 E", false, 2.2945, "E")]
    [InlineData("E 2.2945", false, 2.2945, "E")]
    [InlineData("W 74°0'21.6\"", false, -74.006, "W")]
    [InlineData("-74.006", false, -74.006, "W")]
    [InlineData("-180", false, -180, "W")]
    public void TryParseCoordinate_ValidValue_ParsesDegreesAndReference(
        string input, bool isLatitude, double expected, string expectedReference)
    {
        Assert.True(GpsHelper.TryParseCoordinate(input, isLatitude, out var coordinate, out var reference));
        Assert.Equal(expected, coordinate, 6);
        Assert.Equal(expectedReference, reference);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("abc", true)]
    [InlineData("91", true)]
    [InlineData("-90.0001", true)]
    [InlineData("180.0001", false)]
    [InlineData("40°60'N", true)]
    [InlineData("40°26'60\"N", true)]
    [InlineData("40.5°26'N", true)]
    [InlineData("40°26.5'10\"N", true)]
    [InlineData("40 E", true)]
    [InlineData("-40 N", true)]
    [InlineData("N40N", true)]
    [InlineData("S 40 N", true)]
    public void TryParseCoordinate_InvalidValue_ReturnsFalse(string input, bool isLatitude)
    {
        Assert.False(GpsHelper.TryParseCoordinate(input, isLatitude, out _, out _));
    }

    [Theory]
    [InlineData("123.5", 123.5)]
    [InlineData("-5.25 m", -5.25)]
    [InlineData("12 Meter", 12)]
    [InlineData("12.5 metres", 12.5)]
    [InlineData("0", 0)]
    public void TryParseAltitude_ValidValue_ParsesMeters(string input, double expected)
    {
        Assert.True(GpsHelper.TryParseAltitude(input, out var meters));
        Assert.Equal(expected, meters, 6);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("m")]
    [InlineData("12ft")]
    [InlineData("12.5.3")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1000001")]
    public void TryParseAltitude_InvalidValue_ReturnsFalse(string input)
    {
        Assert.False(GpsHelper.TryParseAltitude(input, out _));
    }

    [Theory]
    [InlineData(MagickFormat.Jpeg)]
    [InlineData(MagickFormat.Png)]
    [InlineData(MagickFormat.WebP)]
    public async Task AddLatitudeAndLongitude_WritableFormat_ReadsBack(MagickFormat format)
    {
        var file = CreateImage(format);

        Assert.True(await GpsHelper.AddLatitude(file, "40°26'46.8\"N"));
        Assert.True(await GpsHelper.AddLongitude(file, "74°0'21.6\"W"));

        var profile = ReadProfile(file);
        Assert.Equal("N", profile.GetValue(ExifTag.GPSLatitudeRef)?.Value);
        Assert.Equal("W", profile.GetValue(ExifTag.GPSLongitudeRef)?.Value);

        var latitude = profile.GetValue(ExifTag.GPSLatitude)?.Value;
        Assert.NotNull(latitude);
        Assert.Equal(40, latitude[0].ToDouble(), 6);
        Assert.Equal(26, latitude[1].ToDouble(), 6);
        Assert.Equal(46.8, latitude[2].ToDouble(), 3);

        var longitude = profile.GetValue(ExifTag.GPSLongitude)?.Value;
        Assert.NotNull(longitude);
        Assert.Equal(74, longitude[0].ToDouble(), 6);
        Assert.Equal(0, longitude[1].ToDouble(), 6);
        Assert.Equal(21.6, longitude[2].ToDouble(), 3);

        var values = GpsHelper.GetGpsValues(profile);
        Assert.NotNull(values);
        Assert.Equal("40°26'46.8\"N", values[0]);
        Assert.Equal("74°0'21.6\"W", values[1]);
        Assert.Contains("40.446333", values[2]);
        Assert.Contains("-74.006", values[2]);
    }

    [Fact]
    public async Task AddLatitude_KeepsExistingLongitudeAndOtherExif()
    {
        var file = CreateImage(MagickFormat.Jpeg, profile =>
        {
            profile.SetValue(ExifTag.Artist, "Ann");
            profile.SetValue(ExifTag.GPSLongitudeRef, "E");
            profile.SetValue(ExifTag.GPSLongitude,
                new[] { new Rational(2, 1), new Rational(17, 1), new Rational(40, 1) });
        });

        Assert.True(await GpsHelper.AddLatitude(file, "-33.8688"));

        var profile = ReadProfile(file);
        Assert.Equal(-33.8688, Coordinate(profile, ExifTag.GPSLatitude, ExifTag.GPSLatitudeRef), 6);
        Assert.Equal(2.294444, Coordinate(profile, ExifTag.GPSLongitude, ExifTag.GPSLongitudeRef), 5);
        Assert.Equal("Ann", profile.GetValue(ExifTag.Artist)?.Value);
    }

    [Theory]
    [InlineData(MagickFormat.Jpeg)]
    [InlineData(MagickFormat.Png)]
    [InlineData(MagickFormat.WebP)]
    public async Task AddAltitude_PositiveAndNegative_WriteReferenceAndReadBack(MagickFormat format)
    {
        var file = CreateImage(format);

        Assert.True(await GpsHelper.AddAltitude(file, "-12.5 m"));
        var negative = ReadProfile(file);
        Assert.Equal(12.5, negative.GetValue(ExifTag.GPSAltitude)!.Value.ToDouble(), 3);
        Assert.Equal((byte)1, (byte)negative.GetValue(ExifTag.GPSAltitudeRef)!.Value);
        var negativeAltitude = GpsHelper.GetAltitude(negative);
        Assert.NotNull(negativeAltitude);
        Assert.Equal(-12.5, negativeAltitude.Value, 3);

        Assert.True(await GpsHelper.AddAltitude(file, "12.5 Meter"));
        var positive = ReadProfile(file);
        Assert.Equal(12.5, positive.GetValue(ExifTag.GPSAltitude)!.Value.ToDouble(), 3);
        Assert.Equal((byte)0, (byte)positive.GetValue(ExifTag.GPSAltitudeRef)!.Value);
        var positiveAltitude = GpsHelper.GetAltitude(positive);
        Assert.NotNull(positiveAltitude);
        Assert.Equal(12.5, positiveAltitude.Value, 3);
    }

    [Fact]
    public void GetAltitude_NoAltitude_ReturnsNull()
    {
        Assert.Null(GpsHelper.GetAltitude(null));
        Assert.Null(GpsHelper.GetAltitude(new ExifProfile()));
    }

    [Theory]
    [InlineData(0, 0)] // What a camera writes when it has no fix
    [InlineData(120, 0)]
    public void GetAltitude_EmptyTag_ReturnsNull(uint numerator, uint denominator)
    {
        var profile = new ExifProfile();
        profile.SetValue(ExifTag.GPSAltitude, new Rational(numerator, denominator, false));

        Assert.Null(GpsHelper.GetAltitude(profile));
    }

    [Fact]
    public async Task InvalidCoordinate_ReturnsFalseAndLeavesFileUntouched()
    {
        var file = CreateImage(MagickFormat.Jpeg);
        var before = await File.ReadAllBytesAsync(file.FullName, TestContext.Current.CancellationToken);

        Assert.False(await GpsHelper.AddLatitude(file, "91"));
        Assert.False(await GpsHelper.AddLongitude(file, "181"));

        Assert.Equal(before, await File.ReadAllBytesAsync(file.FullName, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InvalidAltitude_ReturnsFalseAndLeavesFileUntouched()
    {
        var file = CreateImage(MagickFormat.Jpeg);
        var before = await File.ReadAllBytesAsync(file.FullName, TestContext.Current.CancellationToken);

        Assert.False(await GpsHelper.AddAltitude(file, "12ft"));

        Assert.Equal(before, await File.ReadAllBytesAsync(file.FullName, TestContext.Current.CancellationToken));
    }

    private FileInfo CreateImage(MagickFormat format, Action<ExifProfile>? editProfile = null)
    {
        var path = Path.Combine(_directory, $"image-{Guid.NewGuid():N}.{format.ToString().ToLowerInvariant()}");
        using var image = new MagickImage(MagickColors.White, 8, 8) { Format = format };
        if (editProfile is not null)
        {
            var profile = new ExifProfile();
            editProfile(profile);
            image.SetProfile(profile);
        }

        image.Write(path);
        return new FileInfo(path);
    }

    private static IExifProfile ReadProfile(FileInfo file)
    {
        using var image = new MagickImage(file.FullName);
        return image.GetExifProfile() ?? WebPExifReader.ReadProfile(file);
    }

    private static double Coordinate(IExifProfile profile, ExifTag<Rational[]> valueTag, ExifTag<string> refTag)
    {
        var rationals = profile.GetValue(valueTag)!.Value;
        var value = rationals[0].ToDouble() + rationals[1].ToDouble() / 60d + rationals[2].ToDouble() / 3600d;
        return profile.GetValue(refTag)?.Value is "S" or "W" ? -value : value;
    }
}
