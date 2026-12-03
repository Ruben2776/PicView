using ImageMagick;
using PicView.Core.Icc;

namespace PicView.Tests.Icc;

public class IccProfileReaderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "PicViewIccTests_" + Guid.NewGuid().ToString("N"));

    public IccProfileReaderTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
        }
    }

    private string Write(string fileName, byte[] bytes)
    {
        var path = Path.Combine(_directory, fileName);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void Read_AdobeRgb_IsRgbWithDescription()
    {
        var result = IccProfileReader.Read(Write("a.icc", ColorProfiles.AdobeRGB1998.ToByteArray()));

        Assert.Equal(IccRejection.None, result.Rejection);
        Assert.NotNull(result.Profile);
        Assert.Equal(IccDataColorSpace.Rgb, result.Profile.ColorSpace);
        Assert.Contains("Adobe RGB", result.Profile.Description);
    }

    [Fact]
    public void Read_CoatedFogra39_IsCmyk()
    {
        var result = IccProfileReader.Read(Write("c.icc", ColorProfiles.CoatedFOGRA39.ToByteArray()));

        Assert.Equal(IccRejection.None, result.Rejection);
        Assert.Equal(IccDataColorSpace.Cmyk, result.Profile?.ColorSpace);
    }

    [Fact]
    public void Read_MissingFile_IsMissing()
    {
        var result = IccProfileReader.Read(Path.Combine(_directory, "nope.icc"));

        Assert.Null(result.Profile);
        Assert.Equal(IccRejection.Missing, result.Rejection);
    }

    [Fact]
    public void Read_PngRenamedToIcc_IsNotIcc()
    {
        var png = new byte[200];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(png, 0);
        var result = IccProfileReader.Read(Write("p.icc", png));

        Assert.Null(result.Profile);
        Assert.Equal(IccRejection.NotIcc, result.Rejection);
    }

    [Fact]
    public void Read_FirstHundredBytes_IsTruncated()
    {
        var result = IccProfileReader.Read(Write("t.icc", ColorProfiles.AdobeRGB1998.ToByteArray().AsSpan(0, 100).ToArray()));

        Assert.Null(result.Profile);
        Assert.Equal(IccRejection.Truncated, result.Rejection);
    }

    [Fact]
    public void Read_FileUnderFortyBytes_IsTruncated()
    {
        var result = IccProfileReader.Read(Write("tiny.icc", new byte[10]));

        Assert.Equal(IccRejection.Truncated, result.Rejection);
    }

    [Fact]
    public void Read_ProfileWithoutDesc_UsesFileName()
    {
        var bytes = ColorProfiles.AdobeRGB1998.ToByteArray();
        bytes.AsSpan(128, 4).Clear();
        var result = IccProfileReader.Read(Write("My Monitor.icm", bytes));

        Assert.Equal(IccRejection.None, result.Rejection);
        Assert.Equal("My Monitor", result.Profile?.Description);
    }
}
