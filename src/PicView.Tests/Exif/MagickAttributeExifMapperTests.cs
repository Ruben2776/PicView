using System.Text;
using ImageMagick;
using PicView.Core.Exif;

namespace PicView.Tests.Exif;

public class MagickAttributeExifMapperTests
{
    private static ExifProfile Map(string name, string value) =>
        MagickAttributeExifMapper.Map([(name, value)])!;

    [Theory]
    [InlineData("exif:DateTimeOriginal", "2020-05-06T07:08:09")]
    [InlineData("dng:create.date", "2020-05-06T07:08:09")]
    public void Map_CaptureDate_SetsDateTimeOriginal(string name, string value) =>
        Assert.Equal("2020:05:06 07:08:09", Map(name, value).GetValue(ExifTag.DateTimeOriginal)!.Value);

    [Theory]
    [InlineData("date:create")]
    [InlineData("date:modify")]
    [InlineData("date:timestamp")]
    [InlineData("DATE:CREATE")]
    public void Map_ImageMagickFileTime_SetsNoDate(string name) =>
        Assert.Null(MagickAttributeExifMapper.Map([(name, "2020-05-06T07:08:09")])?.GetValue(ExifTag.DateTimeOriginal));

    [Fact]
    public void Map_UnparsableDate_SetsNoDate() =>
        Assert.Null(Map("exif:DateTimeOriginal", "not a date").GetValue(ExifTag.DateTimeOriginal));

    [Fact]
    public void Map_NoAttributes_ReturnsNull() =>
        Assert.Null(MagickAttributeExifMapper.Map([]));

    [Fact]
    public void Map_BlankValue_IsSkipped() =>
        Assert.Null(MagickAttributeExifMapper.Map([("exif:Make", "  "), ("exif:Model", "")]));

    [Fact]
    public void Map_CameraMakeAndModel()
    {
        var profile = MagickAttributeExifMapper.Map([("exif:Make", "Canon"), ("camera.model.name", "EOS R")])!;
        Assert.Equal("Canon", profile.GetValue(ExifTag.Make)!.Value);
        Assert.Equal("EOS R", profile.GetValue(ExifTag.Model)!.Value);
    }

    [Fact]
    public void Map_ExposureTime_SetsRational() =>
        Assert.Equal(new Rational(1, 200), Map("exif:ExposureTime", "1/200").GetValue(ExifTag.ExposureTime)!.Value);

    [Fact]
    public void Map_FNumber_SetsRational() =>
        Assert.Equal(new Rational(28, 10), Map("exif:FNumber", "28/10").GetValue(ExifTag.FNumber)!.Value);

    [Fact]
    public void Map_Iso_SetsIsoSpeedRatings() =>
        Assert.Equal([(ushort)400], Map("exif:ISOSpeedRatings", "400").GetValue(ExifTag.ISOSpeedRatings)!.Value);

    [Fact]
    public void Map_FocalLength_SetsRational() =>
        Assert.Equal(new Rational(50, 1), Map("dng:focal.length", "50/1").GetValue(ExifTag.FocalLength)!.Value);

    [Fact]
    public void Map_FocalLengthIn35mm_SetsNumber() =>
        Assert.Equal((ushort)75, Map("exif:FocalLengthIn35mmFilm", "75").GetValue(ExifTag.FocalLengthIn35mmFilm)!.Value);

    [Fact]
    public void Map_Flash_IsNotMapped() =>
        Assert.Null(Map("exif:Flash", "1").GetValue(ExifTag.Flash));

    [Theory]
    [InlineData("exif:WhiteBalance", "Auto", 0)]
    [InlineData("exif:WhiteBalance", "Manual", 1)]
    public void Map_WhiteBalance(string name, string value, int expected) =>
        Assert.Equal((ushort)expected, Map(name, value).GetValue(ExifTag.WhiteBalance)!.Value);

    [Fact]
    public void Map_ArtistCopyrightSoftware()
    {
        Assert.Equal("Jane", Map("exif:Artist", "Jane").GetValue(ExifTag.Artist)!.Value);
        Assert.Equal("(c) Jane", Map("exif:Copyright", "(c) Jane").GetValue(ExifTag.Copyright)!.Value);
        Assert.Equal("Editor 1", Map("exif:Software", "Editor 1").GetValue(ExifTag.Software)!.Value);
    }

    [Fact]
    public void Map_Comment_SetsUserCommentWithAsciiPrefix() =>
        Assert.Equal(Encoding.ASCII.GetBytes("ASCII\0\0\0hello"),
            Map("exif:UserComment", "hello").GetValue(ExifTag.UserComment)!.Value);

    [Fact]
    public void Map_Description_SetsImageDescription() =>
        Assert.Equal("A view", Map("exif:ImageDescription", "A view").GetValue(ExifTag.ImageDescription)!.Value);

    [Fact]
    public void Map_Rating_SetsRating() =>
        Assert.Equal((ushort)4, Map("exif:Rating", "4").GetValue(ExifTag.Rating)!.Value);

    [Theory]
    [InlineData("sRGB", 1)]
    [InlineData("Adobe RGB", 2)]
    [InlineData("65535", 65535)]
    public void Map_ExifColorSpace(string value, int expected) =>
        Assert.Equal((ushort)expected, Map("exif:colorspace", value).GetValue(ExifTag.ColorSpace)!.Value);

    [Fact]
    public void Map_JpegColorSpace_IsNotTheExifColorSpace() =>
        Assert.Null(Map("jpeg:colorspace", "2").GetValue(ExifTag.ColorSpace));

    [Fact]
    public void Map_MagickImage_MapsAttributesAndSkipsFileTimes()
    {
        using var magick = new MagickImage(MagickColors.Red, 1, 1);
        magick.SetAttribute("exif:Make", "Canon");
        magick.SetAttribute("date:create", "2020-05-06T07:08:09");

        var profile = MagickAttributeExifMapper.Map(magick)!;

        Assert.Equal("Canon", profile.GetValue(ExifTag.Make)!.Value);
        Assert.Null(profile.GetValue(ExifTag.DateTimeOriginal));
    }

    [Fact]
    public void Map_GpsLatitude_SetsRationalsAndRefIsNotTheLatitude()
    {
        var profile = MagickAttributeExifMapper.Map([("gps.latitude", "52/1 30/1 0/1"), ("gps.latitude.ref", "N")])!;

        Assert.Equal([new Rational(52, 1), new Rational(30, 1), new Rational(0, 1)],
            profile.GetValue(ExifTag.GPSLatitude)!.Value);
    }

    [Fact]
    public void Map_KeyMatchingARuleInEachChain_AppliesBoth()
    {
        // Matches "f.number" in the first chain and "comment" in the second
        var profile = Map("f.number.comment", "28/10");
        Assert.Equal(new Rational(28, 10), profile.GetValue(ExifTag.FNumber)!.Value);
        Assert.Equal(Encoding.ASCII.GetBytes("ASCII\0\0\0" + "28/10"), profile.GetValue(ExifTag.UserComment)!.Value);
    }
}
