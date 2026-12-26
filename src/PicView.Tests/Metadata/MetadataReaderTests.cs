using System.Text;
using ImageMagick;
using PicView.Core.Exif;
using PicView.Core.Metadata;

namespace PicView.Tests.Metadata;

public class MetadataReaderTests
{
    private static readonly DateTime Taken = new(2021, 2, 3, 4, 5, 6);

    [Fact]
    public void Read_WebPWithExifChunk_HasItsDateTaken()
    {
        var path = WriteWebPTakenAt();
        try
        {
            var snapshot = MetadataReader.Read(new FileInfo(path));

            Assert.NotNull(snapshot.Profile);
            Assert.Equal(Taken, ExifReader.GetDateTaken(snapshot.Profile));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadDateTaken_WebPWithExifChunk_ReturnsIt()
    {
        var path = WriteWebPTakenAt();
        try
        {
            Assert.Equal(Taken, MetadataReader.ReadDateTaken(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadExifProfile_JpegWithExif_HasIt()
    {
        var written = new ExifProfile();
        written.SetValue(ExifTag.Make, "TestMake");
        var path = WriteImage(".jpg", MagickFormat.Jpeg, written);
        try
        {
            var profile = MetadataReader.ReadExifProfile(new FileInfo(path));

            Assert.Equal("TestMake", profile?.GetValue(ExifTag.Make)?.Value);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadExifProfile_WebPWithExifChunk_HasIt()
    {
        var path = WriteWebPTakenAt();
        try
        {
            var profile = MetadataReader.ReadExifProfile(new FileInfo(path));

            Assert.NotNull(profile);
            Assert.Equal(Taken, ExifReader.GetDateTaken(profile));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(".jpg", MagickFormat.Jpeg)]
    [InlineData(".png", MagickFormat.Png)]
    public void ReadExifProfile_WithoutExif_IsNull(string extension, MagickFormat format)
    {
        var path = WriteImage(extension, format);
        try
        {
            Assert.Null(MetadataReader.ReadExifProfile(new FileInfo(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Read_CameraRaw_HasItsDateTakenAndCamera_AndIsNotWritable()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".dng");
        try
        {
            DngTestFile.Write(path, "2021:02:03 04:05:06");

            var snapshot = MetadataReader.Read(new FileInfo(path));

            Assert.Equal(MagickFormat.Dng, snapshot.Format);
            Assert.False(snapshot.IsExifWritable);
            Assert.NotNull(snapshot.Profile);
            Assert.Equal(Taken, ExifReader.GetDateTaken(snapshot.Profile));
            Assert.Equal(DngTestFile.Model, snapshot.Profile.GetValue(ExifTag.Model)?.Value);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Writing either would drop every frame but the first
    [Theory]
    [InlineData(".webp", MagickFormat.WebP)]
    [InlineData(".png", MagickFormat.Png)]
    public void Read_Animation_IsNotWritable(string extension, MagickFormat format)
    {
        var animated = Path.Combine(Path.GetTempPath(), $"picview_meta_{Guid.NewGuid():N}{extension}");
        var still = WriteImage(extension, format);
        try
        {
            if (format is MagickFormat.Png)
            {
                AnimatedTestFiles.WritePng(animated, "a cat");
            }
            else
            {
                AnimatedTestFiles.WriteWebP(animated, "a cat");
            }

            var snapshot = MetadataReader.Read(new FileInfo(animated));

            Assert.Equal(format, snapshot.Format);
            Assert.False(snapshot.IsExifWritable);
            Assert.True(MetadataReader.Read(new FileInfo(still)).IsExifWritable);
        }
        finally
        {
            File.Delete(animated);
            File.Delete(still);
        }
    }

    [Fact]
    public void Read_LegacyBigEndianComment_Decodes()
    {
        var path = SdTestFiles.WriteJpegWithBigEndianUnicodeUserComment("中文");
        try
        {
            Assert.Equal("中文", MetadataReader.Read(new FileInfo(path)).Comment);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadDateTaken_PngWithoutExif_IsNull()
    {
        var path = WriteImage(".png", MagickFormat.Png);
        try
        {
            Assert.Null(MetadataReader.ReadDateTaken(path));
            AssertNoDateTaken(MetadataReader.Read(new FileInfo(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadDateTaken_JpegWithoutExif_IsNull()
    {
        var path = WriteImage(".jpg", MagickFormat.Jpeg);
        try
        {
            Assert.Null(MetadataReader.ReadDateTaken(path));
            AssertNoDateTaken(MetadataReader.Read(new FileInfo(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Read_Container_IsNone()
    {
        var path = WriteBase64Container();
        try
        {
            Assert.Same(MetadataSnapshot.None, MetadataReader.Read(new FileInfo(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadDateTaken_Container_IsNull()
    {
        var path = WriteBase64Container();
        try
        {
            Assert.Null(MetadataReader.ReadDateTaken(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadExifProfile_Container_IsNull()
    {
        var path = WriteBase64Container();
        try
        {
            Assert.Null(MetadataReader.ReadExifProfile(new FileInfo(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Read_MissingFile_IsNone()
    {
        var missing = new FileInfo(Path.Combine(Path.GetTempPath(), $"picview_absent_{Guid.NewGuid():N}.jpg"));

        Assert.Same(MetadataSnapshot.None, MetadataReader.Read(missing));
    }

    [Fact]
    public void Read_Null_IsNone()
    {
        Assert.Same(MetadataSnapshot.None, MetadataReader.Read(null));
    }

    [Fact]
    public void ReadDateTaken_MissingFile_IsNull()
    {
        Assert.Null(MetadataReader.ReadDateTaken(
            Path.Combine(Path.GetTempPath(), $"picview_absent_{Guid.NewGuid():N}.jpg")));
    }

    [Fact]
    public void ReadExifProfile_MissingFile_IsNull()
    {
        var missing = new FileInfo(Path.Combine(Path.GetTempPath(), $"picview_absent_{Guid.NewGuid():N}.jpg"));

        Assert.Null(MetadataReader.ReadExifProfile(missing));
    }

    [Fact]
    public void ReadExifProfile_NotAnImage_IsNull()
    {
        var path = Path.Combine(Path.GetTempPath(), $"picview_text_{Guid.NewGuid():N}.jpg");
        File.WriteAllText(path, "This is not an image, only text named like one.");
        try
        {
            Assert.Null(MetadataReader.ReadExifProfile(new FileInfo(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Read_NotAnImage_IsNone()
    {
        var path = Path.Combine(Path.GetTempPath(), $"picview_text_{Guid.NewGuid():N}.jpg");
        File.WriteAllText(path, "This is not an image, only text named like one.");
        try
        {
            Assert.Same(MetadataSnapshot.None, MetadataReader.Read(new FileInfo(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void None_IsEmpty()
    {
        var none = MetadataSnapshot.None;

        Assert.Null(none.Profile);
        Assert.Null(none.Comment);
        Assert.Null(none.ImageComment);
        Assert.Null(none.Format);
        Assert.Equal(0, none.DensityX);
        Assert.Equal(0, none.DensityY);
        Assert.Equal(0u, none.Depth);
        Assert.Equal(ExifOrientation.None, none.Orientation);
        Assert.Null(none.AiMetadata);
        Assert.False(none.IsExifWritable);
        Assert.False(none.IsStealthCandidate);
        Assert.False(none.HasFile);
    }

    [Theory]
    [InlineData(".jpg", MagickFormat.Jpeg, true)]
    [InlineData(".png", MagickFormat.Png, true)]
    [InlineData(".webp", MagickFormat.WebP, true)]
    [InlineData(".tif", MagickFormat.Tiff, false)]
    [InlineData(".gif", MagickFormat.Gif, false)]
    public void Read_IsExifWritable(string extension, MagickFormat format, bool writable)
    {
        var path = WriteImage(extension, format);
        try
        {
            var snapshot = MetadataReader.Read(new FileInfo(path));

            Assert.True(snapshot.HasFile);
            Assert.Equal(format, snapshot.Format);
            Assert.Equal(writable, snapshot.IsExifWritable);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // The stealth scan goes by the extension, as the file's name says what it is meant to be
    [Fact]
    public void Read_JpegNamedPng_IsWritableAndStealthCandidate()
    {
        var path = Path.Combine(Path.GetTempPath(), $"picview_meta_{Guid.NewGuid():N}.png");
        using (var image = new MagickImage(MagickColors.Gray, 8, 8))
        {
            image.Write(path, MagickFormat.Jpeg);
        }

        try
        {
            var snapshot = MetadataReader.Read(new FileInfo(path));

            Assert.Equal(MagickFormat.Jpeg, snapshot.Format);
            Assert.True(snapshot.IsExifWritable);
            Assert.True(snapshot.IsStealthCandidate);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // SdTestFiles.WritePng is not a decodable image, so its ping fails and the read is None; a real PNG carries the
    // parameters chunk here instead
    [Fact]
    public void Read_A1111Png_HasAiMetadataAndIsNotStealthCandidate()
    {
        byte[] png;
        using (var image = new MagickImage(MagickColors.Gray, 8, 8))
        {
            png = image.ToByteArray(MagickFormat.Png);
        }

        var path = Path.Combine(Path.GetTempPath(), $"picview_meta_{Guid.NewGuid():N}.png");
        File.WriteAllBytes(path, SdTestFiles.InsertTextChunk(png, "parameters",
            "a prompt\nNegative prompt: a negative\nSteps: 20, Sampler: Euler a, CFG scale: 7, Seed: 1"));
        try
        {
            var snapshot = MetadataReader.Read(new FileInfo(path));

            Assert.NotNull(snapshot.AiMetadata);
            Assert.Equal(SdSource.PngText, snapshot.AiMetadata.Source);
            Assert.Contains("Steps: 20", snapshot.AiMetadata.Settings);
            Assert.False(snapshot.IsStealthCandidate);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Read_PngWithoutAiMetadata_IsStealthCandidate()
    {
        var path = WriteImage(".png", MagickFormat.Png);
        try
        {
            var snapshot = MetadataReader.Read(new FileInfo(path));

            Assert.Null(snapshot.AiMetadata);
            Assert.True(snapshot.IsStealthCandidate);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Read_Jpeg_IsNotStealthCandidate()
    {
        var path = WriteImage(".jpg", MagickFormat.Jpeg);
        try
        {
            var snapshot = MetadataReader.Read(new FileInfo(path));

            Assert.True(snapshot.HasFile);
            Assert.False(snapshot.IsStealthCandidate);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Read_ReleasesTheFile()
    {
        var path = WriteWebPTakenAt();
        try
        {
            Assert.True(MetadataReader.Read(new FileInfo(path)).HasFile);

            // An exclusive open fails while any handle is left, even one shared for delete, which File.Delete would
            // not notice under POSIX delete semantics
            using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadDateTaken_ReleasesTheFile()
    {
        var path = WriteWebPTakenAt();
        try
        {
            Assert.Equal(Taken, MetadataReader.ReadDateTaken(path));

            // An exclusive open fails while any handle is left, even one shared for delete, which File.Delete would
            // not notice under POSIX delete semantics
            using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Read_LockedFile_IsNone()
    {
        Assert.SkipWhen(OperatingSystem.IsLinux(), "Linux does not stop others from using a file that is open");
        var path = WriteImage(".jpg", MagickFormat.Jpeg);
        try
        {
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.Same(MetadataSnapshot.None, MetadataReader.Read(new FileInfo(path)));
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string WriteWebPTakenAt() =>
        SdTestFiles.WriteWebPWithExif(p => p.SetValue(ExifTag.DateTimeOriginal, "2021:02:03 04:05:06"));

    private static string WriteImage(string extension, MagickFormat format, IExifProfile? profile = null)
    {
        var path = Path.Combine(Path.GetTempPath(), $"picview_meta_{Guid.NewGuid():N}{extension}");
        using var image = new MagickImage(MagickColors.Gray, 8, 8);
        if (profile is not null)
        {
            image.SetProfile(profile);
        }

        image.Write(path, format);
        return path;
    }

    // A .b64 file holds an image as base64 text; ImageMagick only throws on it
    private static string WriteBase64Container()
    {
        byte[] jpeg;
        using (var image = new MagickImage(MagickColors.Gray, 8, 8))
        {
            jpeg = image.ToByteArray(MagickFormat.Jpeg);
        }

        var path = Path.Combine(Path.GetTempPath(), $"picview_meta_{Guid.NewGuid():N}.b64");
        File.WriteAllText(path, Convert.ToBase64String(jpeg), Encoding.ASCII);
        return path;
    }

    // Never the time of reading: without a capture date there is no date taken at all
    private static void AssertNoDateTaken(MetadataSnapshot snapshot)
    {
        Assert.True(snapshot.HasFile);
        Assert.Null(snapshot.Profile is null ? null : ExifReader.GetDateTaken(snapshot.Profile));
    }
}
