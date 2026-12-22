#if LINUX
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using PicView.Core.Linux.Imaging;

namespace PicView.Tests.PlatformTests;

[Collection("Sequential")]
public class FreedesktopThumbnailCacheTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), $"PicView.FreedesktopThumbnails.{Guid.NewGuid():N}");

    private readonly string _cacheHome;
    private readonly string? _originalCacheHome;
    private readonly string _imagePath;

    public FreedesktopThumbnailCacheTests()
    {
        _cacheHome = Path.Combine(_directory, "cache");
        Directory.CreateDirectory(Path.Combine(_cacheHome, "thumbnails"));
        _originalCacheHome = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
        Environment.SetEnvironmentVariable("XDG_CACHE_HOME", _cacheHome);

        var images = Path.Combine(_directory, "images");
        Directory.CreateDirectory(images);
        _imagePath = Path.Combine(images, "holiday photo é#1 (copy).jpg");
        File.WriteAllBytes(_imagePath, [1, 2, 3]);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("XDG_CACHE_HOME", _originalCacheHome);
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (Exception)
        {
            // Leftover temp files should not fail the test run.
        }
    }

    [Theory]
    [InlineData("/tmp/a b.jpg", "file:///tmp/a%20b.jpg")]
    [InlineData("/tmp/é图.jpg", "file:///tmp/%C3%A9%E5%9B%BE.jpg")]
    [InlineData("/tmp/a#b%c(1)+&,;=:@!$'~*[x].jpg", "file:///tmp/a%23b%25c(1)+&,%3B=:@!$'~*%5Bx%5D.jpg")]
    [InlineData("/tmp/A_b-c.d~e.jpg", "file:///tmp/A_b-c.d~e.jpg")]
    public void BuildFileUri_EscapesLikeGlib(string path, string expected)
    {
        Assert.Equal(expected, FreedesktopThumbnailCache.BuildFileUri(path));
    }

    [Theory]
    [InlineData("file:///tmp/PicView.jpg", "7a9152af252ee1d63faa1b6393782fb2.png")]
    [InlineData("file:///tmp/a%20b.jpg", "45f1b47640b52dc5428fd58ac89fec15.png")]
    public void ComputeThumbnailFileName_IsLowercaseMd5OfUri(string uri, string expected)
    {
        Assert.Equal(expected, FreedesktopThumbnailCache.ComputeThumbnailFileName(uri));
    }

    [Theory]
    [InlineData(0, "normal")]
    [InlineData(128, "normal")]
    [InlineData(129, "large")]
    [InlineData(256, "large")]
    [InlineData(257, "x-large")]
    [InlineData(512, "x-large")]
    [InlineData(513, "xx-large")]
    [InlineData(1024, "xx-large")]
    [InlineData(1025, null)]
    public void GetSizeDirectory_ChoosesSmallestBucketThatFits(int requestedSize, string? expected)
    {
        Assert.Equal(expected, FreedesktopThumbnailCache.GetSizeDirectory(requestedSize));
    }

    [Fact]
    public void FindThumbnail_ReturnsCachedThumbnailAtOrAboveRequestedSize()
    {
        var thumbnail = WriteCachedThumbnail("large");

        Assert.Equal(thumbnail, FreedesktopThumbnailCache.FindThumbnail(_imagePath, 129));
        Assert.Equal(thumbnail, FreedesktopThumbnailCache.FindThumbnail(_imagePath, 256));
        Assert.Null(FreedesktopThumbnailCache.FindThumbnail(_imagePath, 128));
        Assert.Null(FreedesktopThumbnailCache.FindThumbnail(_imagePath, 257));
        Assert.Null(FreedesktopThumbnailCache.FindThumbnail(_imagePath, 2048));
    }

    [Fact]
    public void FindThumbnail_RejectsThumbnailWhoseModificationTimeIsStale()
    {
        var modified = GetModifiedSeconds(_imagePath);
        WriteCachedThumbnail("large", modifiedSeconds: modified - 1);

        Assert.Null(FreedesktopThumbnailCache.FindThumbnail(_imagePath, 200));
    }

    [Fact]
    public void FindThumbnail_RejectsThumbnailForAnotherUri()
    {
        WriteCachedThumbnail("large", storedUri: "file:///somewhere/else.jpg");

        Assert.Null(FreedesktopThumbnailCache.FindThumbnail(_imagePath, 200));
    }

    [Fact]
    public void FindThumbnail_RejectsThumbnailWithoutModificationTime()
    {
        WriteCachedThumbnail("large", includeModificationTime: false);

        Assert.Null(FreedesktopThumbnailCache.FindThumbnail(_imagePath, 200));
    }

    [Fact]
    public void FindThumbnail_RejectsCorruptOrMissingCacheFile()
    {
        var thumbnail = WriteCachedThumbnail("large");
        File.WriteAllText(thumbnail, "not a png");
        Assert.Null(FreedesktopThumbnailCache.FindThumbnail(_imagePath, 200));

        File.Delete(thumbnail);
        Assert.Null(FreedesktopThumbnailCache.FindThumbnail(_imagePath, 200));
    }

    [Fact]
    public void FindThumbnail_ReturnsNullWhenTheImageDoesNotExist()
    {
        var missing = Path.Combine(_directory, "images", "missing.jpg");
        WriteCachedThumbnail("large", imagePath: missing);

        Assert.Null(FreedesktopThumbnailCache.FindThumbnail(missing, 200));
    }

    [Fact]
    public void FindThumbnail_ReturnsNullForInvalidInput()
    {
        Assert.Null(FreedesktopThumbnailCache.FindThumbnail(string.Empty, 200));
        Assert.Null(FreedesktopThumbnailCache.FindThumbnail(_imagePath, 200));
    }

    private string WriteCachedThumbnail(string sizeDirectory, string? imagePath = null, long? modifiedSeconds = null,
        string? storedUri = null, bool includeModificationTime = true)
    {
        var path = imagePath ?? _imagePath;
        var fullPath = Path.GetFullPath(path);
        var uri = FreedesktopThumbnailCache.BuildFileUri(fullPath);
        var modified = modifiedSeconds ?? GetModifiedSeconds(fullPath);

        var thumbnailPath = Path.Combine(_cacheHome, "thumbnails", sizeDirectory,
            FreedesktopThumbnailCache.ComputeThumbnailFileName(uri));
        Directory.CreateDirectory(Path.GetDirectoryName(thumbnailPath)!);

        var entries = new List<(string Key, string Value)>
        {
            ("Thumb::URI", storedUri ?? uri)
        };
        if (includeModificationTime)
        {
            entries.Add(("Thumb::MTime", modified.ToString(CultureInfo.InvariantCulture)));
        }

        entries.Add(("Software", "PicView.Tests"));
        File.WriteAllBytes(thumbnailPath, CreatePngWithText(entries));
        return thumbnailPath;
    }

    private static long GetModifiedSeconds(string path) =>
        new DateTimeOffset(File.GetLastWriteTimeUtc(path)).ToUnixTimeSeconds();

    private static byte[] CreatePngWithText(IEnumerable<(string Key, string Value)> entries)
    {
        using var stream = new MemoryStream();
        stream.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WriteChunk(stream, "IHDR", new byte[13]);
        foreach (var (key, value) in entries)
        {
            var keyBytes = Encoding.Latin1.GetBytes(key);
            var valueBytes = Encoding.Latin1.GetBytes(value);
            var data = new byte[keyBytes.Length + 1 + valueBytes.Length];
            keyBytes.CopyTo(data, 0);
            data[keyBytes.Length] = 0;
            valueBytes.CopyTo(data, keyBytes.Length + 1);
            WriteChunk(stream, "tEXt", data);
        }

        WriteChunk(stream, "IEND", []);
        return stream.ToArray();
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
        stream.Write(length);
        stream.Write(Encoding.ASCII.GetBytes(type));
        stream.Write(data);
        stream.Write([0, 0, 0, 0]); // CRC is not read by the cache lookup
    }
}
#endif