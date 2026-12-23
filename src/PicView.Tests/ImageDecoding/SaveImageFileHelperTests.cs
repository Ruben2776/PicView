using ImageMagick;
using PicView.Core.ImageDecoding;

namespace PicView.Tests.ImageDecoding;

public class SaveImageFileHelperTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "PicViewSaveImageFileHelperTests_" + Guid.NewGuid());

    public SaveImageFileHelperTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
        GC.SuppressFinalize(this);
    }

    // ImageMagick takes the extension for a video format when it reads or writes asynchronously by path
    [Theory]
    [InlineData("image.png")]
    [InlineData("image.apng")]
    public async Task SaveImageAsync_ResizePngOverItself_StaysAPng(string name)
    {
        var path = Path.Combine(_directory, name);
        using (var image = new MagickImage(MagickColors.Red, 16, 16))
        {
            image.Write(path, MagickFormat.Png);
        }

        Assert.True(await SaveImageFileHelper.SaveImageAsync(null, path, width: 8));

        using var saved = new MagickImage();
        saved.Ping(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal((MagickFormat.Png, 8u), (saved.Format, saved.Width));
    }
}
