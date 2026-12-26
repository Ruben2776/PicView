using ImageMagick;
using PicView.Core.BatchResize;
using PicView.Core.Extensions;
using PicView.Core.Models;
using PicView.Core.Saving;
using PicView.Core.ToolWindows;
using PicView.Core.ViewModels;
using PicView.Tests.Saving;
using R3;

namespace PicView.Tests.Resizing;

/// <summary>
/// The Size Estimate the Resize tool shows: the size a save would write, blank until it is ready.
/// </summary>
[Collection("Sequential")]
public class ResizeSizeEstimateTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly string _testDirectory = Path.Combine(Path.GetTempPath(), "PicViewResizeEstimate_" + Guid.NewGuid());
    private readonly List<IDisposable> _disposables = [];
    private readonly ResizeToolStub _tool = new();

    public ResizeSizeEstimateTests()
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

        try
        {
            Directory.Delete(_testDirectory, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best effort: a background preload of the tab's folder can still hold a file for a moment
        }
    }

    [Fact]
    public async Task Estimate_WithEveryOption_IsTheSizeSaved()
    {
        var path = WritePhoto("a.jpg");
        var (_, resizeVm, _) = await CreateAsync(path);
        resizeVm.DesiredPixelWidth.Value = "200";
        resizeVm.IsRemovingMetadata.Value = true;
        resizeVm.Compression.Value = CompressionMode.Lossy;

        var estimate = await NextEstimateAsync(resizeVm);
        await resizeVm.SaveImage();

        Assert.Equal(new FileInfo(path).Length.GetReadableFileSize(), estimate);
    }

    [Fact]
    public async Task Estimate_Converting_IsTheSizeSaved()
    {
        var (_, resizeVm, _) = await CreateAsync(WritePhoto("a.jpg"));
        // WebP
        resizeVm.SelectedConversionIndex.Value = 3;

        var estimate = await NextEstimateAsync(resizeVm);
        await resizeVm.SaveImage();

        Assert.Equal(new FileInfo(Path.Combine(_testDirectory, "a.webp")).Length.GetReadableFileSize(), estimate);
    }

    [Fact]
    public async Task Estimate_SaveWouldChangeNothing_IsTheFilesOwnSize()
    {
        var (_, resizeVm, _) = await CreateAsync(WritePhoto("a.jpg"));
        resizeVm.IsNoResize.Value = true;

        Assert.Equal(resizeVm.OriginalFileSize.Value, await NextEstimateAsync(resizeVm));
    }

    [Fact]
    public async Task Estimate_PastedImage_IsTheSizeSaved()
    {
        var (mainVm, resizeVm, tab) = await CreateAsync(null);
        mainVm.Core.Writer.SingleImagePixels = new NoisePixels();
        tab.DisplaySingleImage(new ImageModel { PixelWidth = 60, PixelHeight = 40 }, SingleImageType.Clipboard);
        _tool.PickedPath = Path.Combine(_testDirectory, "pasted.png");

        var estimate = await NextEstimateAsync(resizeVm);
        await resizeVm.SaveImage();

        Assert.Equal(new FileInfo(_tool.PickedPath).Length.GetReadableFileSize(), estimate);
    }

    [Theory]
    [InlineData("metadata")]
    [InlineData("compression")]
    [InlineData("aspect")]
    [InlineData("turn")]
    [InlineData("flip")]
    [InlineData("effects")]
    [InlineData("effects discarded")]
    public async Task Estimate_WhatItDependsOnChanges_IsBlankUntilTheNewOne(string change)
    {
        var (mainVm, resizeVm, tab) = await CreateAsync(WritePhoto("a.jpg"));
        if (change is "effects discarded")
        {
            mainVm.Effects = CreateEffects(tab);
            await RenderAsync(mainVm.Effects);
        }

        await NextEstimateAsync(resizeVm);

        switch (change)
        {
            case "metadata":
                resizeVm.IsRemovingMetadata.Value = true;
                break;
            case "compression":
                resizeVm.Compression.Value = CompressionMode.Lossy;
                break;
            case "aspect":
                resizeVm.ToggleAspectRatio();
                break;
            case "turn":
                tab.Orientation.TurnRight();
                break;
            case "flip":
                tab.Orientation.Flip();
                break;
            case "effects":
                // The Effects tool opens for the first time while Resize is open
                mainVm.Effects = CreateEffects(tab);
                await RenderAsync(mainVm.Effects);
                break;
            case "effects discarded":
                mainVm.Effects!.DiscardEffects();
                break;
        }

        Assert.Equal(string.Empty, resizeVm.OutputFileSize.Value);
        Assert.NotEmpty(await NextEstimateAsync(resizeVm));
    }

    [Fact]
    public async Task Estimate_SettingChangedWhileWorkedOut_NeverShowsTheOldOne()
    {
        using var pixels = new HeldPixels(600, 400);
        var resizeVm = await CreateForPastedAsync(pixels, 600, 400);
        await pixels.FirstRead.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        resizeVm.DesiredPixelWidth.Value = "6";
        var next = NextEstimateAsync(resizeVm);
        pixels.LetGo();
        var estimate = await next;
        await resizeVm.SaveImage();

        Assert.Equal(new FileInfo(_tool.PickedPath!).Length.GetReadableFileSize(), estimate);
    }

    [Fact]
    public async Task Estimate_SettingChangedWhileItCompresses_NeverShowsTheOldOne()
    {
        // A compression runs to its end. Encoding this takes about 0.3 s and compressing it 0.7 s, so the change comes
        // while it compresses. On a computer of another speed it may not, which tests less but does not fail
        using var noise = Noise(1500, 1000);
        using var pixels = new HeldPixels(() => new MagickImage(noise));
        var resizeVm = await CreateForPastedAsync(pixels, 1500, 1000);
        resizeVm.Compression.Value = CompressionMode.Lossless;
        await pixels.FirstRead.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        pixels.LetGo();
        await Task.Delay(650, TestContext.Current.CancellationToken);

        resizeVm.DesiredPixelWidth.Value = "6";
        var estimate = await NextEstimateAsync(resizeVm);
        await resizeVm.SaveImage();

        Assert.Equal(new FileInfo(_tool.PickedPath!).Length.GetReadableFileSize(), estimate);
    }

    [Theory]
    [InlineData("saved.png")]
    // Fails, as the folder does not exist
    [InlineData("missing/saved.png")]
    public async Task Estimate_StoppedByASaveThatLeavesTheToolOpen_IsWorkedOutAfterIt(string picked)
    {
        using var pixels = new HeldPixels(60, 40);
        var resizeVm = await CreateForPastedAsync(pixels, 60, 40);
        resizeVm.State.Value = ToolWindowState.DockedLeft;
        _tool.PickedPath = Path.Combine(_testDirectory, picked);
        await pixels.FirstRead.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        var saving = resizeVm.SaveImage();
        pixels.LetGo();
        await saving.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        Assert.Single(_tool.Messages);
        Assert.False(_tool.IsClosed);
        Assert.NotEmpty(await NextEstimateAsync(resizeVm));
    }

    [Fact]
    public async Task Estimate_NoImage_IsBlank()
    {
        var (mainVm, resizeVm, _) = await CreateAsync(WritePhoto("a.jpg"));
        await NextEstimateAsync(resizeVm);

        mainVm.WindowTabs.CreateTab();

        Assert.Equal(string.Empty, resizeVm.OutputFileSize.Value);
    }

    // The estimate shown now, or the next one when it is blank
    private static async Task<string> NextEstimateAsync(ResizeImageViewModel resizeVm)
    {
        var shown = await resizeVm.OutputFileSize.AsObservable()
            .FirstAsync(static size => !string.IsNullOrEmpty(size), TestContext.Current.CancellationToken)
            .WaitAsync(Timeout, TestContext.Current.CancellationToken);
        return shown;
    }

    private async Task<(MainWindowViewModel MainVm, ResizeImageViewModel ResizeVm, TabViewModel Tab)> CreateAsync(
        string? path)
    {
        var (mainVm, tab) = await ResizeToolStub.CreateWindowAsync(path);
        _disposables.Add(mainVm);
        _disposables.Add(tab);
        var resizeVm = _tool.CreateFor(mainVm);
        _disposables.Add(resizeVm);
        return (mainVm, resizeVm, tab);
    }

    // The Resize tool of a tab that shows a pasted image with these pixels
    private async Task<ResizeImageViewModel> CreateForPastedAsync(HeldPixels pixels, uint width, uint height)
    {
        var (mainVm, resizeVm, tab) = await CreateAsync(null);
        mainVm.Core.Writer.SingleImagePixels = pixels;
        tab.DisplaySingleImage(new ImageModel { PixelWidth = width, PixelHeight = height }, SingleImageType.Clipboard);
        _tool.PickedPath = Path.Combine(_testDirectory, "pasted.png");
        return resizeVm;
    }

    // Its Effects Render of the tab's file is blue
    private static EffectsViewModel CreateEffects(TabViewModel tab) =>
        new(tab.FileInfo, static (file, _, _) =>
        {
            using var shown = new MagickImage(file);
            return Task.FromResult<MagickImage?>(new MagickImage(MagickColors.Blue, shown.Width, shown.Height));
        });

    private static async Task RenderAsync(EffectsViewModel effects)
    {
        var rendered = effects.Rendered.FirstAsync(TestContext.Current.CancellationToken);
        effects.Sharpen.Value = 5;
        await rendered.WaitAsync(Timeout, TestContext.Current.CancellationToken);
    }

    private string WritePhoto(string name)
    {
        var path = Path.Combine(_testDirectory, name);
        using var image = Noise(300, 200);
        image.Quality = 92;
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Artist, new string('a', 5000));
        image.SetProfile(exif);
        image.Write(path);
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
        public MagickImage Read(TabViewModel tab) => Noise(60, 40);
    }
}
