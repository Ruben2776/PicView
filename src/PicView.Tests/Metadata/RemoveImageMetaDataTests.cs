using System.IO.Compression;
using System.Text;
using ImageMagick;
using PicView.Core.Exif;
using PicView.Core.Metadata;

namespace PicView.Tests.Metadata;

public class RemoveImageMetaDataTests
{
    private const string Parameters = "a cat\nNegative prompt: dog\nSteps: 20, Sampler: Euler";

    [Theory]
    [InlineData("png")]
    [InlineData("jpeg-usercomment")]
    [InlineData("webp-usercomment")]
    [InlineData("jpeg-com")]
    public async Task RemoveImageMetaData_StripsStoredAiMetadata(string kind)
    {
        var path = kind switch
        {
            "png" => WriteA1111Png(),
            "jpeg-usercomment" => SdTestFiles.WriteJpegWithUserComment(SdTestFiles.AsciiUserComment(Parameters)),
            "webp-usercomment" => SdTestFiles.WriteWebPWithUserComment(SdTestFiles.AsciiUserComment(Parameters)),
            _ => SdTestFiles.WriteJpegWithComment(Parameters)
        };
        try
        {
            var file = new FileInfo(path);
            Assert.NotNull(MetadataReader.Read(file).AiMetadata);

            Assert.True(await ExifWriter.RemoveImageMetaData(file));

            var snapshot = MetadataReader.Read(new FileInfo(path));
            Assert.Null(snapshot.AiMetadata);

            // PNG and JPEG still report a non-null Exif profile after removal (it comes from PingProfile, not
            // the attribute mapper), so no Exif values is the check
            Assert.True(snapshot.Profile is null || !snapshot.Profile.Values.Any());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task RemoveImageMetaData_StealthPng_KeepsThePixelPrompt()
    {
        var path = SdTestFiles.WriteStealthPng("stealth_pngcomp", compressed: true, useAlpha: true);
        try
        {
            File.WriteAllBytes(path, SdTestFiles.InsertTextChunk(File.ReadAllBytes(path), "parameters", Parameters));
            var file = new FileInfo(path);
            Assert.NotNull(MetadataReader.Read(file).AiMetadata);
            var before = SdMetadataReader.ReadStealth(file);
            Assert.NotNull(before);

            Assert.True(await ExifWriter.RemoveImageMetaData(file));

            var snapshot = MetadataReader.Read(new FileInfo(path));
            Assert.Null(snapshot.AiMetadata);
            Assert.True(snapshot.IsStealthCandidate);
            var after = SdMetadataReader.ReadStealth(new FileInfo(path));
            Assert.NotNull(after);
            Assert.Equal(SdSource.Pixels, after.Source);
            Assert.Equal(before.Prompt, after.Prompt);
            Assert.Equal(before.Settings, after.Settings);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ImageMagick reads an SVG as pixels, so encoding it again would leave a bitmap in place of the drawing
    [Theory]
    [InlineData(".svg")]
    [InlineData(".svgz")]
    public async Task RemoveImageMetaData_Svg_ReturnsFalseAndKeepsTheFile(string extension)
    {
        var path = WriteSvg(extension);
        try
        {
            var before = File.ReadAllBytes(path);

            Assert.False(await ExifWriter.RemoveImageMetaData(new FileInfo(path)));

            Assert.Equal(before, File.ReadAllBytes(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // SdTestFiles.WritePng is not decodable, so a real PNG gets the parameters chunk
    private static string WriteA1111Png()
    {
        byte[] png;
        using (var image = new MagickImage(MagickColors.Gray, 8, 8))
        {
            png = image.ToByteArray(MagickFormat.Png);
        }

        var path = Path.Combine(Path.GetTempPath(), $"picview_rm_{Guid.NewGuid():N}.png");
        File.WriteAllBytes(path, SdTestFiles.InsertTextChunk(png, "parameters", Parameters));
        return path;
    }

    private static string WriteSvg(string extension)
    {
        var svg = Encoding.UTF8.GetBytes(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"40\" height=\"20\"><metadata>Ann</metadata>" +
            "<rect width=\"40\" height=\"20\" fill=\"red\"/></svg>");
        var path = Path.Combine(Path.GetTempPath(), $"picview_rm_{Guid.NewGuid():N}{extension}");
        using var file = File.Create(path);
        if (extension is ".svgz")
        {
            using var gzip = new GZipStream(file, CompressionLevel.Optimal);
            gzip.Write(svg);
        }
        else
        {
            file.Write(svg);
        }

        return path;
    }
}
