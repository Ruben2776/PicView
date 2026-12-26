using ImageMagick;
using PicView.Core.Exif;

namespace PicView.Tests.Exif;

public class GpsHelperTests
{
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
}
