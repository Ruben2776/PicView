using PicView.Core.Http;

namespace PicView.Tests.Http;

public sealed class HttpManagerTests
{
    [Theory]
    [InlineData("https://example.com/photos/sunset.jpg?token=abc/def", "sunset.jpg")]
    [InlineData("https://example.com/photos/sunset.jpg#gallery/2", "sunset.jpg")]
    [InlineData("https://example.com/photo.png?w=800&redirect=/home#top", "photo.png")]
    [InlineData("https://example.com/photo.jpg?token=abc", "photo.jpg")]
    [InlineData("https://example.com/photo.jpg", "photo.jpg")]
    public void GetSafeFileName_StripsQueryAndFragmentBeforeTakingPath(string url, string expected)
    {
        Assert.Equal(expected, HttpManager.GetSafeFileName(url));
    }

    [Fact]
    public void GetSafeFileName_UrlWithoutFileName_FallsBackToGeneratedName()
    {
        var result = HttpManager.GetSafeFileName("https://example.com/?size=large/wide");

        Assert.StartsWith("download_", result);
        Assert.DoesNotContain('/', result);
    }

    [Fact]
    public void GetDownloadClient_UsesSafeFileNameInsideOneTempDirectory()
    {
        var download = HttpManager.GetDownloadClient("https://example.com/photos/sunset.jpg?token=abc/def");
        try
        {
            var directory = Path.GetDirectoryName(download.DownloadPath);
            Assert.NotNull(directory);
            Assert.True(Directory.Exists(directory));
            Assert.Equal("sunset.jpg", Path.GetFileName(download.DownloadPath));

            var tempRoot = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            Assert.Equal(tempRoot, Path.GetDirectoryName(directory));
        }
        finally
        {
            download.Client?.Dispose();
            var directory = Path.GetDirectoryName(download.DownloadPath);
            if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}