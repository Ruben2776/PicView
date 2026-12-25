using PicView.Core.ImageDecoding;

namespace PicView.Tests.ImageDecoding;

public sealed class Base64DecoderTests
{
    [Theory]
    [InlineData("data:image/jpg;base64,AQID")]
    [InlineData("data:image/bmp;base64,AQID")]
    [InlineData("data:image/svg+xml;base64,AQID")]
    [InlineData("data:image/avif;base64,AQID")]
    [InlineData("data:image/svg+xml;charset=utf-8;base64,AQID")]
    [InlineData("data:;base64,AQID")]
    [InlineData("DATA:IMAGE/JPEG;BASE64,AQID")]
    public void IsBase64String_StripsAnyBase64DataUriScheme(string source)
    {
        Assert.True(Base64Decoder.IsBase64String(source, out var result));
        Assert.Equal("AQID", result);
    }

    [Theory]
    [InlineData("AQID", "AQID")]
    [InlineData("data:image/png;base64,AQID", "AQID")]
    [InlineData("data:image/webp;base64,AQID", "AQID")]
    [InlineData("data:image/jpeg;base64,AQID", "AQID")]
    [InlineData("data:image/gif;base64,AQID", "AQID")]
    public void IsBase64String_KeepsExistingSupport(string source, string expected)
    {
        Assert.True(Base64Decoder.IsBase64String(source, out var result));
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("data:image/png,AQID")]
    [InlineData("data:image/png;base64,not base64!")]
    [InlineData("data:image/png;base64;charset=utf-8,AQID")]
    [InlineData("")]
    public void IsBase64String_RejectsNonBase64Input(string source)
    {
        Assert.False(Base64Decoder.IsBase64String(source, out var result));
        Assert.Null(result);
    }
}