using ImageMagick;
using PicView.Core.BatchResize;
using PicView.Core.ImageDecoding;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Saving;
using PicView.Core.ViewModels;
using PicView.Tests.Navigation;
using R3;

namespace PicView.Tests.Saving;

/// <summary>
/// The Size Estimate: the size of the file a save would write, found without saving.
/// </summary>
[Collection("Sequential")]
public class SizeEstimateTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly string _testDirectory = Path.Combine(Path.GetTempPath(), "PicViewEstimateTests_" + Guid.NewGuid());
    private readonly SharedImageCache _cache = new(static file => new ImageModel { FileInfo = file });
    private readonly List<IDisposable> _disposables = [];
    private readonly RecordingPlatform _platform = new();

    public SizeEstimateTests()
    {
        SetDefaults();
        Directory.CreateDirectory(_testDirectory);
    }

    public void Dispose()
    {
        foreach (var disposable in _disposables)
        {
            disposable.Dispose();
        }

        Directory.Delete(_testDirectory, true);
    }

    public static TheoryData<string, WriteEdits> Jobs => new()
    {
        { ".jpg", new WriteEdits(Width: 40, Height: 40) },
        { ".jpg", new WriteEdits(Width: 40, Height: 40, IgnoreAspectRatio: true) },
        { ".jpg", new WriteEdits(Quality: 30) },
        { ".jpg", new WriteEdits(StripMetadata: true) },
        { ".jpg", new WriteEdits(Compression: CompressionMode.Lossless) },
        { ".jpg", new WriteEdits(Compression: CompressionMode.Lossy) },
        { ".png", new WriteEdits(Compression: CompressionMode.Lossless) },
        { ".webp", default }
    };

    // The photo is turned by its EXIF orientation and carries other metadata, so each step of a save shows in the size
    [Theory]
    [MemberData(nameof(Jobs))]
    public async Task EstimateSizeAsync_Photo_IsTheSizeOfTheFileSaved(string extension, WriteEdits edits)
    {
        var tab = CreateTab(WritePhoto("photo.jpg"));

        await AssertEstimateIsTheSavedSizeAsync(new ShownFileWriter(static () => null), tab, extension, edits);
    }

    [Fact]
    public async Task EstimateSizeAsync_TurnedAndFlippedTab_IsTheSizeOfTheFileSaved()
    {
        var tab = CreateTab(WritePhoto("photo.jpg"));
        tab.Orientation.TurnRight();
        tab.Orientation.Flip();

        await AssertEstimateIsTheSavedSizeAsync(new ShownFileWriter(static () => null), tab, ".jpg", default);
    }

    [Fact]
    public async Task EstimateSizeAsync_Effects_IsTheSizeOfTheFileSaved()
    {
        var tab = CreateTab(WritePhoto("photo.jpg"));
        var effects = await RenderBlueAsync(tab);

        await AssertEstimateIsTheSavedSizeAsync(new ShownFileWriter(() => effects), tab, ".jpg",
            new WriteEdits(Quality: 80));
    }

    [Theory]
    [InlineData(".svg")]
    [InlineData(".svgz")]
    [InlineData(".png")]
    public async Task EstimateSizeAsync_Svg_IsTheSizeOfTheFileSaved(string extension)
    {
        var tab = CreateTab(WriteSvg("a.svg", "width=\"20\" height=\"10\""));
        tab.ImageType.Value = ImageType.Svg;
        tab.Orientation.TurnRight();

        await AssertEstimateIsTheSavedSizeAsync(new ShownFileWriter(static () => null), tab, extension,
            new WriteEdits(Width: 40));
    }

    [Fact]
    public async Task EstimateSizeAsync_SingleImage_IsTheSizeOfTheFileSaved()
    {
        var writer = new ShownFileWriter(static () => null) { SingleImagePixels = new NoisePixels() };

        await AssertEstimateIsTheSavedSizeAsync(writer, CreateTab(null), ".png", new WriteEdits(Width: 20));
    }

    [Fact]
    public async Task EstimateSizeAsync_SaveWouldChangeNothing_IsTheFilesOwnSize()
    {
        var path = WritePhoto("photo.jpg");

        var estimate = await new ShownFileWriter(static () => null).EstimateSizeAsync(CreateTab(path), OverItself(default),
            TestContext.Current.CancellationToken);

        Assert.Equal(new FileInfo(path).Length, estimate);
    }

    [Fact]
    public async Task EstimateSizeAsync_NameTaken_IsStillTheConvertedSize()
    {
        // The save asks for another name; the size is what it would be
        var tab = CreateTab(WritePhoto("photo.jpg"));
        var taken = Path.Combine(_testDirectory, "photo.webp");
        await File.WriteAllTextAsync(taken, "taken", TestContext.Current.CancellationToken);

        var estimate = await new ShownFileWriter(static () => null).EstimateSizeAsync(tab,
            new ShownFileWrite(WriteSource.SaveSource, default, new WriteDestination.Replace(taken)),
            TestContext.Current.CancellationToken);

        Assert.True(estimate > "taken".Length);
        Assert.Equal("taken", await File.ReadAllTextAsync(taken, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EstimateSizeAsync_SaveWouldBeRefused_IsNothing()
    {
        var tab = CreateTab(WriteSvg("a.svg", string.Empty));
        tab.ImageType.Value = ImageType.Svg;

        Assert.Null(await new ShownFileWriter(static () => null).EstimateSizeAsync(tab,
            OverItself(new WriteEdits(Width: 40)), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EstimateSizeAsync_Cancelled_IsNothing()
    {
        var tab = CreateTab(WritePhoto("photo.jpg"));

        Assert.Null(await new ShownFileWriter(static () => null).EstimateSizeAsync(tab,
            OverItself(new WriteEdits(Quality: 30)), new CancellationToken(canceled: true)));
    }

    [Fact]
    public async Task EstimateSizeAsync_LeavesTheTabAndItsFileAlone()
    {
        var path = WritePhoto("photo.jpg");
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var tab = CreateTab(path);
        tab.Orientation.TurnRight();
        var model = tab.Model;
        var wasBusy = false;
        using var busy = tab.IsBusy.AsObservable().Subscribe(isBusy => wasBusy |= isBusy);

        var estimate = await new ShownFileWriter(static () => null).EstimateSizeAsync(tab,
            OverItself(new WriteEdits(Quality: 30)), TestContext.Current.CancellationToken);

        Assert.NotNull(estimate);
        Assert.False(wasBusy);
        Assert.Empty(_platform.Deleted);
        Assert.Same(model, tab.Model);
        Assert.Equal(1, tab.Orientation.Current.CurrentValue.QuarterTurns);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal([path], Directory.GetFiles(_testDirectory));
    }

    [Fact]
    public async Task EstimateSizeAsync_DuringAWrite_ReadsTheImageAfterIt()
    {
        // The write holds the pixels it reads until the test lets go
        using var pixels = new HeldPixels(40, 20);
        var writer = new ShownFileWriter(static () => null) { SingleImagePixels = pixels };
        var tab = CreateTab(null);
        var job = new ShownFileWrite(WriteSource.SaveSource, default,
            new WriteDestination.Copy(Path.Combine(_testDirectory, "saved.png")));
        var writing = writer.WriteAsync(tab, job).AsTask();
        await pixels.FirstRead.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        var estimating = writer.EstimateSizeAsync(tab, job, TestContext.Current.CancellationToken);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(1, pixels.Reads);

        pixels.LetGo();
        await writing.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        Assert.NotNull(await estimating.WaitAsync(Timeout, TestContext.Current.CancellationToken));
        Assert.Equal(2, pixels.Reads);
    }

    // Estimates, then saves the same job, and compares. A save in the tab's own format goes over its file
    private async Task AssertEstimateIsTheSavedSizeAsync(ShownFileWriter writer, TabViewModel tab, string extension,
        WriteEdits edits)
    {
        var file = tab.FileInfo.CurrentValue;
        WriteDestination destination = file is null
            ? new WriteDestination.Copy(Path.Combine(_testDirectory, "saved" + extension))
            : file.Extension == extension
                ? new WriteDestination.OverItself()
                : new WriteDestination.Copy(Path.ChangeExtension(file.FullName, extension));
        var job = new ShownFileWrite(WriteSource.SaveSource, edits, destination);

        var estimate = await writer.EstimateSizeAsync(tab, job, TestContext.Current.CancellationToken);
        var result = await writer.WriteAsync(tab, job);

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.Equal(new FileInfo(result.WrittenPath!).Length, estimate);
    }

    private static ShownFileWrite OverItself(WriteEdits edits) =>
        new(WriteSource.SaveSource, edits, new WriteDestination.OverItself());

    private TabViewModel CreateTab(string? path)
    {
        var tab = new TabViewModel(new MainWindowViewModel(null!, null!, null!, null!),
            TestTabServices.For(_cache, platform: _platform));
        _disposables.Add(tab);
        if (path is not null)
        {
            tab.FileInfo.Value = new FileInfo(path);
        }

        return tab;
    }

    // An effects view model whose Effects Render of the tab's file is blue, rendered for a non-default sharpen
    private async Task<EffectsViewModel> RenderBlueAsync(TabViewModel tab)
    {
        var effects = new EffectsViewModel(tab.FileInfo, static (_, _, _) =>
            Task.FromResult<MagickImage?>(new MagickImage(MagickColors.Blue, 120, 80)));
        _disposables.Add(effects);
        var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = effects.Rendered.Subscribe(_ => published.TrySetResult());
        effects.Sharpen.Value = 5;
        await published.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        return effects;
    }

    private string WritePhoto(string name)
    {
        var path = Path.Combine(_testDirectory, name);
        using var image = Noise(120, 80);
        image.Quality = 92;
        image.Orientation = ImageMagick.Orientation.RightTop;
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Artist, new string('a', 500));
        exif.SetValue(ExifTag.Orientation, (ushort)6);
        image.SetProfile(exif);
        image.Write(path);
        return path;
    }

    private string WriteSvg(string name, string size)
    {
        var path = Path.Combine(_testDirectory, name);
        File.WriteAllText(path,
            $"""<svg xmlns="http://www.w3.org/2000/svg" {size}><rect width="20" height="10" fill="red"/></svg>""");
        return path;
    }

    // The same each time, so an estimate and a save read the same pixels
    private static MagickImage Noise(uint width, uint height)
    {
        var bytes = new byte[width * height * 3];
        new Random(1).NextBytes(bytes);
        var image = new MagickImage();
        image.ReadPixels(bytes, new PixelReadSettings(width, height, StorageType.Char, PixelMapping.RGB));
        image.Blur(0, 1.5);
        return image;
    }

    private sealed class NoisePixels : ISingleImagePixels
    {
        public MagickImage Read(TabViewModel tab) => Noise(40, 20);
    }
}
