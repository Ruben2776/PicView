using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using PicView.Avalonia.Clipboard;
using PicView.Core.ImageDecoding;
using PicView.Core.Models;
using PicView.Core.IPlatform;
using PicView.Core.ViewModels;
using PicView.Tests.Svg;

namespace PicView.Tests.Clipboard;

[Collection("Sequential")]
public class ClipboardCopyServiceTests
{
    public ClipboardCopyServiceTests()
    {
        SetDefaults();
    }

    private class RecordingImageClipboard : IImageClipboard
    {
        public PixelSize? Size { get; private set; }
        public byte[] Png { get; private set; } = [];

        public bool SetImage(IntPtr bgra, int width, int height, ReadOnlySpan<byte> png)
        {
            Size = new PixelSize(width, height);
            Png = png.ToArray();
            return true;
        }
    }

    private class TestPlatformService : IPlatformSpecificService
    {
        public IImageClipboard? ImageClipboard { get; init; }
        public bool CutFileResult { get; set; } = true;
        public string? LastCutFilePath { get; private set; }

        public Task<bool> CutFile(string path)
        {
            LastCutFilePath = path;
            return Task.FromResult(CutFileResult);
        }

        public void SetTaskbarProgress(ulong progress, ulong maximum) { }
        public void StopTaskbarProgress() { }
        public void SetCursorPos(int x, int y) { }
        public int CompareStrings(string str1, string str2) => string.CompareOrdinal(str1, str2);
        public void OpenWith(string path) { }
        public void LocateOnDisk(string path) { }
        public void ShowFileProperties(string path) { }
        public Task SetAsWallpaper(string path, WallpaperStyle style) => Task.CompletedTask;
        public Task<bool> SetAsLockScreen(string path) => Task.FromResult(false);
        public bool CopyFile(string path) => false;
        public Task CopyImageToClipboard(object bitmap) => Task.CompletedTask;
        public Task<object?> GetImageFromClipboard() => Task.FromResult<object?>(null);
        public Task<bool> ExtractWithLocalSoftwareAsync(string path, string tempDirectory) => Task.FromResult(false);
        public string DefaultJsonKeyMap() => "{}";
        public void InitiateFileAssociationService() { }
        public Task<bool> DeleteFile(string path, bool recycle) => Task.FromResult(false);
        public bool CanMoveToRecycleBin(string path) => true;
        public byte[]? GetShellThumbnail(string path, int width, int height, out int pixelWidth, out int pixelHeight)
        {
            pixelWidth = 0;
            pixelHeight = 0;
            return null;
        }
        public byte[]? GetPixelsFromNativeImagingComponent(string path, out int pixelWidth, out int pixelHeight)
        {
            pixelWidth = 0;
            pixelHeight = 0;
            return null;
        }
    }

    [AvaloniaFact]
    public async Task CopyTextAsync_WithValidText_SetsClipboardAndInvokesOnCopied()
    {
        var window = new Window();
        var clipboard = window.Clipboard;
        var copiedInvoked = false;
        var service = new ClipboardCopyService(clipboard, onCopied: () => copiedInvoked = true);

        var result = await service.CopyTextAsync("Hello World");

        Assert.True(result);
        Assert.True(copiedInvoked);
    }

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CopyTextAsync_WithNullOrWhitespace_ReturnsFalse(string? text)
    {
        var window = new Window();
        var clipboard = window.Clipboard;
        var copiedInvoked = false;
        var service = new ClipboardCopyService(clipboard, onCopied: () => copiedInvoked = true);

        var result = await service.CopyTextAsync(text);

        Assert.False(result);
        Assert.False(copiedInvoked);
    }

    [AvaloniaFact]
    public async Task CopyImageAsync_WithNonBitmap_ReturnsFalse()
    {
        var window = new Window();
        var clipboard = window.Clipboard;
        var copiedInvoked = false;
        var service = new ClipboardCopyService(clipboard, onCopied: () => copiedInvoked = true);

        var result = await service.CopyImageAsync("Not a bitmap");

        Assert.False(result);
        Assert.False(copiedInvoked);
    }

    [AvaloniaFact]
    public async Task KeepCopiedDataAsync_AfterCopyingText_FlushesTheClipboard()
    {
        var clipboard = FlushRecordingClipboard.Create(new Window().Clipboard!, out var flushes);
        var images = new RecordingImageClipboard();
        var service = new ClipboardCopyService(clipboard, platformService: new TestPlatformService { ImageClipboard = images });
        Assert.True(await service.CopyTextAsync("copied"));

        await await service.KeepCopiedDataAsync();

        Assert.Equal(1, flushes.Count);
        Assert.Null(images.Size);
    }

    [AvaloniaFact]
    public async Task KeepCopiedDataAsync_AfterCopyingAnImage_KeepsItThoughItIsDisposedMeanwhile()
    {
        var clipboard = FlushRecordingClipboard.Create(new Window().Clipboard!, out var flushes);
        var images = new RecordingImageClipboard();
        var service = new ClipboardCopyService(clipboard, platformService: new TestPlatformService { ImageClipboard = images });
        var bitmap = CreateBitmap(4, 3);
        Assert.True(await service.CopyImageAsync(bitmap));

        var keeping = await service.KeepCopiedDataAsync();
        bitmap.Dispose();
        await keeping;

        Assert.Equal(new PixelSize(4, 3), images.Size);
        using var png = new Bitmap(new MemoryStream(images.Png));
        Assert.Equal(new PixelSize(4, 3), png.PixelSize);
        Assert.Equal(0, flushes.Count);
    }

    [AvaloniaFact]
    public async Task KeepCopiedDataAsync_SomethingElseCopiedMeanwhile_LeavesIt()
    {
        var clipboard = new Window().Clipboard!;
        var images = new RecordingImageClipboard();
        var service = new ClipboardCopyService(clipboard, platformService: new TestPlatformService { ImageClipboard = images });
        Assert.True(await service.CopyImageAsync(CreateBitmap(4, 3)));

        // The rest waits for the UI thread, which this test holds until the text is copied
        var keeping = await service.KeepCopiedDataAsync();
        Assert.True(await service.CopyTextAsync("newer"));
        await keeping;

        Assert.Null(images.Size);
        Assert.Equal("newer", await clipboard.TryGetTextAsync());
    }

    [AvaloniaFact]
    public async Task KeepCopiedDataAsync_WithNothingCopied_LeavesTheClipboardAlone()
    {
        var clipboard = FlushRecordingClipboard.Create(new Window().Clipboard!, out var flushes);
        await clipboard.ClearAsync();

        await await new ClipboardCopyService(clipboard).KeepCopiedDataAsync();

        Assert.Equal(0, flushes.Count);
    }

    [AvaloniaFact]
    public async Task CopyImageAsync_FromBackgroundThread_CopiesItOnTheUIThread()
    {
        var window = new Window();
        bool? copiedOnUIThread = null;
        // The headless clipboard works on any thread, unlike the platform ones, so the thread is checked when it is done
        var service = new ClipboardCopyService(window.Clipboard,
            onCopied: () => copiedOnUIThread = Dispatcher.UIThread.CheckAccess());
        var bitmap = CreateBitmap(4, 3);

        var result = await Task.Run(() => service.CopyImageAsync(bitmap));

        Assert.True(result);
        Assert.True(copiedOnUIThread);
    }

    [AvaloniaFact]
    public async Task CopyImageAsync_SvgDrawingTab_CopiesABitmap()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".svg");
        await File.WriteAllTextAsync(path, SvgFallbackTests.FilterAndTextSvg, TestContext.Current.CancellationToken);
        try
        {
            var window = new Window();
            var service = new ClipboardCopyService(window.Clipboard);
            var tab = SvgFallbackTests.CreateTab(new ImageModel
            {
                Image = SvgFallbackTests.Drawing(), FileInfo = new FileInfo(path), ImageType = ImageType.Svg
            });

            Assert.True(await service.CopyImageAsync(tab));

            using var copied = await window.Clipboard!.TryGetBitmapAsync();
            Assert.NotNull(copied);
            Assert.Equal(2d, copied.PixelSize.Width / (double)copied.PixelSize.Height, 0.01);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public async Task CopyImageAsync_TurnedSvgDrawingTab_CopiesItTurned()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".svg");
        await File.WriteAllTextAsync(path, SvgFallbackTests.FilterAndTextSvg, TestContext.Current.CancellationToken);
        try
        {
            var window = new Window();
            var service = new ClipboardCopyService(window.Clipboard);
            var tab = SvgFallbackTests.CreateTab(new ImageModel
            {
                Image = SvgFallbackTests.Drawing(), FileInfo = new FileInfo(path), ImageType = ImageType.Svg
            });
            // Displaying a model resets the Orientation, so it is turned after
            tab.Orientation.TurnTo(1);

            Assert.True(await service.CopyImageAsync(tab));

            using var copied = await window.Clipboard!.TryGetBitmapAsync();
            Assert.NotNull(copied);
            Assert.Equal(0.5d, copied.PixelSize.Width / (double)copied.PixelSize.Height, 0.01);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public async Task CopyTextAsync_FromBackgroundThread_CopiesItOnTheUIThread()
    {
        var window = new Window();
        bool? copiedOnUIThread = null;
        var service = new ClipboardCopyService(window.Clipboard,
            onCopied: () => copiedOnUIThread = Dispatcher.UIThread.CheckAccess());

        var result = await Task.Run(() => service.CopyTextAsync("text"));

        Assert.True(result);
        Assert.True(copiedOnUIThread);
        Assert.Equal("text", await window.Clipboard!.TryGetTextAsync());
    }

    [AvaloniaFact]
    public async Task CopyBase64Async_FromBackgroundThread_CopiesItOnTheUIThread()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".bin");
        await File.WriteAllBytesAsync(path, [1, 2, 3], TestContext.Current.CancellationToken);
        try
        {
            var window = new Window();
            bool? copiedOnUIThread = null;
            var service = new ClipboardCopyService(window.Clipboard,
                onCopied: () => copiedOnUIThread = Dispatcher.UIThread.CheckAccess());

            var result = await Task.Run(() => service.CopyBase64Async(path));

            Assert.True(result);
            Assert.True(copiedOnUIThread);
            Assert.Equal("AQID", await window.Clipboard!.TryGetTextAsync());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public async Task CopyAxamlAsync_FromBackgroundThread_CopiesItOnTheUIThread()
    {
        // Reading the file can finish on a thread pool thread, which is the same as being called from one
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".svg");
        await File.WriteAllTextAsync(path, SvgToXamlConverterTests.FillAndStrokeSvg, TestContext.Current.CancellationToken);
        try
        {
            var window = new Window();
            bool? copiedOnUIThread = null;
            var service = new ClipboardCopyService(window.Clipboard,
                onCopied: () => copiedOnUIThread = Dispatcher.UIThread.CheckAccess());

            var result = await Task.Run(() => service.CopyAxamlAsync(path));

            Assert.True(result);
            Assert.True(copiedOnUIThread);
            Assert.StartsWith("<DrawingImage Viewbox=\"0 0 24 24\">", await window.Clipboard!.TryGetTextAsync());
        }
        finally
        {
            File.Delete(path);
        }
    }

    private const int Black = unchecked((int)0xFF000000);
    private const int Red = unchecked((int)0xFFFF0000);

    /// <summary>
    /// A tab showing <paramref name="image"/> upright and unflipped.
    /// </summary>
    private static TabViewModel CreateTab(Bitmap? image)
    {
        var vm = new MainWindowViewModel(null!, null!, null!, null!);
        var tab = new TabViewModel(vm);
        tab.Image.Value = image;
        return tab;
    }

    private static WriteableBitmap CreateBitmap(int width, int height) =>
        new(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);

    /// <summary>
    /// A black bitmap 3 pixels wide and 2 high with its top-left pixel red, so where that pixel ends up shows how it
    /// was turned and flipped.
    /// </summary>
    private static WriteableBitmap CreateMarkedBitmap()
    {
        const int width = 3;
        const int height = 2;
        var bitmap = CreateBitmap(width, height);
        var pixels = new int[width * height];
        Array.Fill(pixels, Black);
        pixels[0] = Red;
        using var buffer = bitmap.Lock();
        for (var y = 0; y < height; y++)
        {
            Marshal.Copy(pixels, y * width, buffer.Address + y * buffer.RowBytes, width);
        }

        return bitmap;
    }

    /// <summary>
    /// Every pixel of <paramref name="bitmap"/> as premultiplied BGRA, row by row.
    /// </summary>
    private static int[] ReadPixels(Bitmap bitmap)
    {
        var (width, height) = (bitmap.PixelSize.Width, bitmap.PixelSize.Height);
        using var copy = CreateBitmap(width, height);
        using var buffer = copy.Lock();
        bitmap.CopyPixels(buffer);
        var pixels = new int[width * height];
        for (var y = 0; y < height; y++)
        {
            Marshal.Copy(buffer.Address + y * buffer.RowBytes, pixels, y * width, width);
        }

        return pixels;
    }

    [AvaloniaFact]
    public async Task CopyImageAsync_TabWithoutBitmap_ReturnsFalse()
    {
        var window = new Window();
        var copiedInvoked = false;
        var service = new ClipboardCopyService(window.Clipboard, onCopied: () => copiedInvoked = true);
        var tab = CreateTab(null);
        tab.Orientation.TurnTo(1);

        var result = await service.CopyImageAsync(tab);

        Assert.False(result);
        Assert.False(copiedInvoked);
    }

    [AvaloniaTheory]
    [InlineData(0, 3, 2, 0, 0)]
    [InlineData(1, 2, 3, 1, 0)]
    [InlineData(2, 3, 2, 2, 1)]
    [InlineData(3, 2, 3, 0, 2)]
    public async Task CopyImageAsync_TurnedTab_CopiesItTurnedClockwise(int quarterTurns, int width, int height,
        int markedX, int markedY)
    {
        var window = new Window();
        var service = new ClipboardCopyService(window.Clipboard);
        var tab = CreateTab(CreateMarkedBitmap());
        tab.Orientation.TurnTo(quarterTurns);

        var result = await service.CopyImageAsync(tab);

        Assert.True(result);
        using var copied = await window.Clipboard!.TryGetBitmapAsync();
        Assert.NotNull(copied);
        Assert.Equal(new PixelSize(width, height), copied.PixelSize);
        var pixels = ReadPixels(copied);
        Assert.Equal(markedY * width + markedX, Array.IndexOf(pixels, Red));
        Assert.Equal(width * height - 1, pixels.Count(p => p == Black));
    }

    [AvaloniaTheory]
    [InlineData(0, 3, 2, 2, 0)]
    [InlineData(1, 2, 3, 0, 0)]
    [InlineData(2, 3, 2, 0, 1)]
    [InlineData(3, 2, 3, 1, 2)]
    public async Task CopyImageAsync_FlippedTab_CopiesItTurnedThenMirrored(int quarterTurns, int width, int height,
        int markedX, int markedY)
    {
        var window = new Window();
        var service = new ClipboardCopyService(window.Clipboard);
        var tab = CreateTab(CreateMarkedBitmap());
        tab.Orientation.TurnTo(quarterTurns);
        tab.Orientation.Flip();

        var result = await service.CopyImageAsync(tab);

        Assert.True(result);
        using var copied = await window.Clipboard!.TryGetBitmapAsync();
        Assert.NotNull(copied);
        Assert.Equal(new PixelSize(width, height), copied.PixelSize);
        var pixels = ReadPixels(copied);
        Assert.Equal(markedY * width + markedX, Array.IndexOf(pixels, Red));
        Assert.Equal(width * height - 1, pixels.Count(p => p == Black));
    }

    [AvaloniaFact]
    public async Task CutFileAsync_WithValidPath_DelegatesToPlatformServiceAndInvokesOnCopied()
    {
        var platform = new TestPlatformService { CutFileResult = true };
        var copiedInvoked = false;
        var service = new ClipboardCopyService(clipboard: null, platformService: platform, onCopied: () => copiedInvoked = true);

        var result = await service.CutFileAsync("C:/test/file.png");

        Assert.True(result);
        Assert.Equal("C:/test/file.png", platform.LastCutFilePath);
        Assert.True(copiedInvoked);
    }

    [AvaloniaFact]
    public async Task CutFileAsync_WhenPlatformServiceFails_ReturnsFalseAndDoesNotInvokeOnCopied()
    {
        var platform = new TestPlatformService { CutFileResult = false };
        var copiedInvoked = false;
        var service = new ClipboardCopyService(clipboard: null, platformService: platform, onCopied: () => copiedInvoked = true);

        var result = await service.CutFileAsync("C:/test/file.png");

        Assert.False(result);
        Assert.False(copiedInvoked);
    }

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CutFileAsync_WithNullOrEmpty_ReturnsFalse(string? path)
    {
        var platform = new TestPlatformService();
        var service = new ClipboardCopyService(clipboard: null, platformService: platform);

        var result = await service.CutFileAsync(path);

        Assert.False(result);
        Assert.Null(platform.LastCutFilePath);
    }

    [AvaloniaFact]
    public async Task CopyAxamlAsync_ConvertibleSvg_CopiesDrawingImageText()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".svg");
        await File.WriteAllTextAsync(path, SvgToXamlConverterTests.FillAndStrokeSvg, TestContext.Current.CancellationToken);
        try
        {
            var window = new Window();
            var copiedInvoked = false;
            var service = new ClipboardCopyService(window.Clipboard, onCopied: () => copiedInvoked = true);

            var result = await service.CopyAxamlAsync(path);

            Assert.True(result);
            Assert.True(copiedInvoked);
            var text = await window.Clipboard!.TryGetTextAsync();
            Assert.StartsWith("<DrawingImage Viewbox=\"0 0 24 24\">", text);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public async Task CopyAxamlAsync_UnsupportedSvg_ReturnsFalseAndLeavesClipboard()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".svg");
        await File.WriteAllTextAsync(path, "<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24'><text/></svg>",
            TestContext.Current.CancellationToken);
        try
        {
            var window = new Window();
            await window.Clipboard!.SetTextAsync("before");
            var copiedInvoked = false;
            var service = new ClipboardCopyService(window.Clipboard, onCopied: () => copiedInvoked = true);

            var result = await service.CopyAxamlAsync(path);

            Assert.False(result);
            Assert.False(copiedInvoked);
            Assert.Equal("before", await window.Clipboard.TryGetTextAsync());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaTheory]
    [InlineData(".png", false)]
    [InlineData(".svg.txt", false)]
    [InlineData(".SVG", true)]
    [InlineData(".Svgz", true)]
    public async Task CopyAxamlAsync_ByExtension_CopiesOnlySvgFiles(string extension, bool copies)
    {
        // The file holds a convertible SVG whatever it is named, so only the extension decides.
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + extension);
        await File.WriteAllTextAsync(path, SvgToXamlConverterTests.FillAndStrokeSvg, TestContext.Current.CancellationToken);
        try
        {
            var window = new Window();
            var copiedInvoked = false;
            var service = new ClipboardCopyService(window.Clipboard, onCopied: () => copiedInvoked = true);

            var result = await service.CopyAxamlAsync(path);

            Assert.Equal(copies, result);
            Assert.Equal(copies, copiedInvoked);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("does-not-exist.svg")]
    public async Task CopyAxamlAsync_NullOrMissingPath_ReturnsFalse(string? path)
    {
        var window = new Window();
        var copiedInvoked = false;
        var service = new ClipboardCopyService(window.Clipboard, onCopied: () => copiedInvoked = true);

        var result = await service.CopyAxamlAsync(path);

        Assert.False(result);
        Assert.False(copiedInvoked);
    }

    [AvaloniaFact]
    public async Task CopySvgAsync_UnsupportedSvg_CopiesSourceTextUnchanged()
    {
        // Text the SVG parser does not support still copies, character for character
        const string source = "<?xml version=\"1.0\"?>\r\n<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24'>\n  <text>Hi</text>\n</svg>\n";
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".svg");
        await File.WriteAllTextAsync(path, source, TestContext.Current.CancellationToken);
        try
        {
            var window = new Window();
            var copiedInvoked = false;
            var service = new ClipboardCopyService(window.Clipboard, onCopied: () => copiedInvoked = true);

            var result = await service.CopySvgAsync(path);

            Assert.True(result);
            Assert.True(copiedInvoked);
            Assert.Equal(source, await window.Clipboard!.TryGetTextAsync());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public async Task CopySvgAsync_Svgz_CopiesDecompressedSourceText()
    {
        var source = SvgToXamlConverterTests.FillAndStrokeSvg;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".svgz");
        await using (var file = File.Create(path))
        await using (var gzip = new GZipStream(file, CompressionLevel.Optimal))
        {
            await gzip.WriteAsync(Encoding.UTF8.GetBytes(source), TestContext.Current.CancellationToken);
        }

        try
        {
            var window = new Window();
            var service = new ClipboardCopyService(window.Clipboard);

            var result = await service.CopySvgAsync(path);

            Assert.True(result);
            Assert.Equal(source, await window.Clipboard!.TryGetTextAsync());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaTheory]
    [InlineData(".png", false)]
    [InlineData(".svg.txt", false)]
    [InlineData(".SVG", true)]
    public async Task CopySvgAsync_ByExtension_CopiesOnlySvgFiles(string extension, bool copies)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + extension);
        await File.WriteAllTextAsync(path, SvgToXamlConverterTests.FillAndStrokeSvg, TestContext.Current.CancellationToken);
        try
        {
            var window = new Window();
            var copiedInvoked = false;
            var service = new ClipboardCopyService(window.Clipboard, onCopied: () => copiedInvoked = true);

            var result = await service.CopySvgAsync(path);

            Assert.Equal(copies, result);
            Assert.Equal(copies, copiedInvoked);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("does-not-exist.svg")]
    public async Task CopySvgAsync_NullOrMissingPath_ReturnsFalse(string? path)
    {
        var window = new Window();
        var copiedInvoked = false;
        var service = new ClipboardCopyService(window.Clipboard, onCopied: () => copiedInvoked = true);

        var result = await service.CopySvgAsync(path);

        Assert.False(result);
        Assert.False(copiedInvoked);
    }
}
