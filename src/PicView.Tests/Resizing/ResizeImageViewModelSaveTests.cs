using ImageMagick;
using PicView.Core.BatchResize;
using PicView.Core.Extensions;
using PicView.Core.ImageDecoding;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Saving;
using PicView.Core.ToolWindows;
using PicView.Core.ViewModels;
using PicView.Tests.Saving;
using R3;
using Orientation = PicView.Core.ImageTransformations.Orientation;

namespace PicView.Tests.Resizing;

/// <summary>
/// The resize dialog's Save and Save As, which write through the save module.
/// </summary>
[Collection("Sequential")]
public class ResizeImageViewModelSaveTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly string _testDirectory = Path.Combine(Path.GetTempPath(), "PicViewResizeTests_" + Guid.NewGuid());
    private readonly List<IDisposable> _disposables = [];
    private readonly ResizeToolStub _tool = new();

    public ResizeImageViewModelSaveTests()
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
            if (Directory.Exists(_testDirectory))
            {
                Directory.Delete(_testDirectory, true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Best effort: a background preload of the tab's folder can still hold a file for a moment
        }
    }

    [Fact]
    public async Task SaveImage_SameFormatTurned_TurnsTheFileOnceAcrossTwoSaves()
    {
        var path = WriteImage("a.png", 4, 2);
        var (_, resizeVm, tab) = await CreateAsync(path);
        tab.Orientation.TurnRight();
        AskFor(resizeVm, 2, 4);

        await resizeVm.SaveImage();
        await resizeVm.SaveImage();

        // Turned a second time, the 4x2 file would fit the 2x4 box as 2x1
        AssertSize(path, 2, 4);
        Assert.Equal(Orientation.Upright, tab.Orientation.Current.CurrentValue);
    }

    [Fact]
    public async Task SaveImage_SameFormat_ShowsTheNewPixels()
    {
        var path = WriteImage("a.png", 4, 2);
        var (_, resizeVm, tab) = await CreateAsync(path);
        AskFor(resizeVm, 2, 1);

        await resizeVm.SaveImage();

        AssertSize(path, 2, 1);
        Assert.Equal(path, tab.Model.FileInfo?.FullName);
        Assert.Equal((2u, 1u), (tab.Model.PixelWidth, tab.Model.PixelHeight));
    }

    [Fact]
    public async Task SaveImage_OtherFormatTurned_ShowsUprightWithResetZoomOff()
    {
        var wasReset = Settings.Zoom.ResetZoomOnChange;
        Settings.Zoom.ResetZoomOnChange = false;
        try
        {
            var path = WriteImage("a.png", 4, 2);
            var (_, resizeVm, tab) = await CreateAsync(path);
            tab.Orientation.TurnRight();
            AskFor(resizeVm, 2, 4);
            // WebP
            resizeVm.SelectedConversionIndex.Value = 3;

            await resizeVm.SaveImage();

            var converted = Path.ChangeExtension(path, ".webp");
            Assert.Equal(converted, tab.Model.FileInfo?.FullName);
            Assert.Equal(Orientation.Upright, tab.Orientation.Current.CurrentValue);
            Assert.False(File.Exists(path));
            AssertSize(converted, 2, 4);
        }
        finally
        {
            Settings.Zoom.ResetZoomOnChange = wasReset;
        }
    }

    [Fact]
    public async Task SaveImage_NoResizeOtherFormat_ConvertsAtTheImagesOwnSize()
    {
        var path = WriteImage("a.png", 4, 2);
        var (_, resizeVm, tab) = await CreateAsync(path);
        AskFor(resizeVm, 2, 1);
        resizeVm.IsNoResize.Value = true;
        // WebP
        resizeVm.SelectedConversionIndex.Value = 3;

        await resizeVm.SaveImage();

        var converted = Path.ChangeExtension(path, ".webp");
        Assert.Equal(converted, tab.Model.FileInfo?.FullName);
        Assert.False(File.Exists(path));
        AssertSize(converted, 4, 2);
    }

    [Fact]
    public async Task IsNoResize_AsksForTheImagesOwnPixels()
    {
        var path = WriteImage("a.png", 4, 2);
        var (_, resizeVm, _) = await CreateAsync(path);
        AskFor(resizeVm, 2, 1);

        resizeVm.IsNoResize.Value = true;

        Assert.Equal(("4", "2"), (resizeVm.DesiredPixelWidth.Value, resizeVm.DesiredPixelHeight.Value));
    }

    [Fact]
    public async Task SaveImage_SingleImage_AsksForAPathAndWrites()
    {
        var (mainVm, resizeVm, tab) = await CreateAsync(null);
        mainVm.Core.Writer.SingleImagePixels = new FixedPixels(4, 2);
        tab.DisplaySingleImage(new ImageModel { PixelWidth = 4, PixelHeight = 2 }, SingleImageType.Clipboard);
        var destination = Path.Combine(_testDirectory, "single.png");
        _tool.PickedPath = destination;
        AskFor(resizeVm, 2, 1);

        await resizeVm.SaveImage();

        Assert.Equal(1, _tool.TimesAsked);
        AssertSize(destination, 2, 1);
        Assert.True(_tool.IsClosed);
        Assert.Null(tab.FileInfo.CurrentValue);
    }

    [Fact]
    public async Task SaveImage_WithEffects_KeepsThemInTheFile()
    {
        var path = WriteImage("a.png", 4, 2);
        var (mainVm, resizeVm, tab) = await CreateAsync(path);
        mainVm.Effects = await RenderBlueAsync(tab);
        AskFor(resizeVm, 2, 1);

        await resizeVm.SaveImage();

        AssertSize(path, 2, 1);
        Assert.Equal(Rgb(MagickColors.Blue), PixelAt(path));
    }

    [Theory]
    [InlineData(ToolWindowState.Windowed)]
    [InlineData(ToolWindowState.Floating)]
    public async Task SaveImage_NotDocked_Closes(ToolWindowState state)
    {
        var (_, resizeVm, _) = await CreateAsync(WriteImage("a.png", 8, 4));
        resizeVm.State.Value = state;
        resizeVm.DesiredPixelWidth.Value = "4";

        await resizeVm.SaveImage();

        Assert.True(_tool.IsClosed);
    }

    [Theory]
    [InlineData(ToolWindowState.DockedLeft)]
    [InlineData(ToolWindowState.DockedRight)]
    public async Task SaveImage_Docked_StaysOpenAndStartsOverFromTheImageAsSaved(ToolWindowState state)
    {
        var path = WriteImage("a.png", 8, 4);
        var (_, resizeVm, _) = await CreateAsync(path);
        resizeVm.State.Value = state;
        resizeVm.DesiredPixelWidth.Value = "4";

        await resizeVm.SaveImage();

        Assert.False(_tool.IsClosed);
        Assert.False(resizeVm.IsLoading.Value);
        Assert.Empty(_tool.Messages);
        AssertSize(path, 4, 2);
        Assert.Equal((4u, 2u), (resizeVm.OriginalPixelWidth.Value, resizeVm.OriginalPixelHeight.Value));
        Assert.Equal(("4", "2"), (resizeVm.DesiredPixelWidth.Value, resizeVm.DesiredPixelHeight.Value));
        Assert.False(resizeVm.ShowReset.Value);
    }

    [Fact]
    public async Task SaveImage_Docked_ShowsTheFileSizeAsSaved()
    {
        var path = WriteImage("a.png", 800, 400);
        var (_, resizeVm, _) = await CreateAsync(path);
        resizeVm.State.Value = ToolWindowState.DockedLeft;
        var before = resizeVm.OriginalFileSize.Value;
        resizeVm.DesiredPixelWidth.Value = "4";

        await resizeVm.SaveImage();

        Assert.NotEqual(before, resizeVm.OriginalFileSize.Value);
        Assert.Equal(new FileInfo(path).Length.GetReadableFileSize(), resizeVm.OriginalFileSize.Value);
    }

    [Fact]
    public async Task SaveImageAs_Docked_KeepsTheSizeTypedAndSaysItIsSaved()
    {
        var path = WriteImage("a.png", 8, 4);
        var (_, resizeVm, tab) = await CreateAsync(path);
        resizeVm.State.Value = ToolWindowState.DockedLeft;
        resizeVm.DesiredPixelWidth.Value = "4";
        _tool.PickedPath = Path.Combine(_testDirectory, "copy.png");
        var previous = TranslationManager.Swap(new LanguageModel { FileSaved = "Saved" });
        try
        {
            await resizeVm.SaveImageAs();
        }
        finally
        {
            TranslationManager.Swap(previous);
        }

        Assert.False(_tool.IsClosed);
        Assert.Equal("Saved" + Environment.NewLine + "copy.png", Assert.Single(_tool.Messages));
        AssertSize(_tool.PickedPath, 4, 2);
        Assert.Equal(path, tab.Model.FileInfo?.FullName);
        Assert.Equal((8u, 4u), (resizeVm.OriginalPixelWidth.Value, resizeVm.OriginalPixelHeight.Value));
        Assert.Equal(("4", "2"), (resizeVm.DesiredPixelWidth.Value, resizeVm.DesiredPixelHeight.Value));
    }

    [Fact]
    public async Task SaveImageAs_DockedOntoTheShownFile_ShowsItWithoutAMessage()
    {
        var path = WriteImage("a.png", 8, 4);
        var (_, resizeVm, _) = await CreateAsync(path);
        resizeVm.State.Value = ToolWindowState.DockedLeft;
        resizeVm.DesiredPixelWidth.Value = "4";
        _tool.PickedPath = path;

        await resizeVm.SaveImageAs();

        Assert.False(_tool.IsClosed);
        Assert.Empty(_tool.Messages);
        Assert.Equal((4u, 2u), (resizeVm.OriginalPixelWidth.Value, resizeVm.OriginalPixelHeight.Value));
    }

    [Fact]
    public async Task SaveImageAs_Windowed_ClosesWithoutAMessage()
    {
        var (_, resizeVm, _) = await CreateAsync(WriteImage("a.png", 8, 4));
        _tool.PickedPath = Path.Combine(_testDirectory, "copy.png");

        await resizeVm.SaveImageAs();

        Assert.True(_tool.IsClosed);
        Assert.Empty(_tool.Messages);
    }

    [Fact]
    public async Task SaveImage_ToolClosedMeanwhile_EndsWithoutClosingItAgain()
    {
        // Closing again would close a tool opened since
        using var pixels = new HeldPixels(4, 2);
        var (mainVm, resizeVm, tab) = await CreateAsync(null);
        mainVm.Core.Writer.SingleImagePixels = pixels;
        tab.DisplaySingleImage(new ImageModel { PixelWidth = 4, PixelHeight = 2 }, SingleImageType.Clipboard);
        _tool.PickedPath = Path.Combine(_testDirectory, "single.png");

        var saving = resizeVm.SaveImage();
        await pixels.FirstRead.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        resizeVm.Dispose();
        pixels.LetGo();
        await saving.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        AssertSize(_tool.PickedPath, 4, 2);
        Assert.False(_tool.IsClosed);
        Assert.Empty(_tool.Messages);
    }

    [Fact]
    public async Task SaveImage_OtherFormatNameTaken_ShowsMessageAndKeepsBothFiles()
    {
        var path = WriteImage("a.png", 4, 2);
        var taken = WriteImage("a.webp", 3, 3);
        var takenBytes = await File.ReadAllBytesAsync(taken, TestContext.Current.CancellationToken);
        var (_, resizeVm, tab) = await CreateAsync(path);
        AskFor(resizeVm, 2, 1);
        // WebP
        resizeVm.SelectedConversionIndex.Value = 3;
        // Read before the save: a test elsewhere may load another language while this one runs
        var fileAlreadyExists = TranslationManager.Translation.FileAlreadyExists;

        await resizeVm.SaveImage();

        var message = Assert.Single(_tool.Messages);
        Assert.EndsWith(Environment.NewLine + "a.webp", message, StringComparison.Ordinal);
        Assert.Equal(fileAlreadyExists + Environment.NewLine + "a.webp", message);
        Assert.False(_tool.IsClosed);
        AssertSize(path, 4, 2);
        Assert.Equal(takenBytes, await File.ReadAllBytesAsync(taken, TestContext.Current.CancellationToken));
        Assert.Equal(path, tab.Model.FileInfo?.FullName);
    }

    [Fact]
    public async Task SaveImage_NameTakenInARightToLeftLanguage_KeepsTheNameInOrder()
    {
        var path = WriteImage("1.png", 4, 2);
        WriteImage("1.webp", 3, 3);
        var (_, resizeVm, _) = await CreateAsync(path);
        AskFor(resizeVm, 2, 1);
        // WebP
        resizeVm.SelectedConversionIndex.Value = 3;
        TranslationManager.LoadLanguage("he");
        try
        {
            await resizeVm.SaveImage();
        }
        finally
        {
            TranslationManager.LoadLanguage("en");
        }

        // Without the marks around it, which are invisible, the name would read "webp.1"
        Assert.EndsWith(Environment.NewLine + "\u20661.webp\u2069", Assert.Single(_tool.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveImageAs_DockedInARightToLeftLanguage_KeepsTheNameInOrder()
    {
        var (_, resizeVm, _) = await CreateAsync(WriteImage("a.png", 8, 4));
        resizeVm.State.Value = ToolWindowState.DockedLeft;
        resizeVm.DesiredPixelWidth.Value = "4";
        _tool.PickedPath = Path.Combine(_testDirectory, "1.png");
        TranslationManager.LoadLanguage("he");
        try
        {
            await resizeVm.SaveImageAs();
        }
        finally
        {
            TranslationManager.LoadLanguage("en");
        }

        Assert.EndsWith(Environment.NewLine + "\u20661.png\u2069", Assert.Single(_tool.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveImage_TabSwitchedDuringWrite_ShowsInTheWritingTab()
    {
        var path = WriteImage("a.png", 4, 2);
        var (mainVm, resizeVm, tab) = await CreateAsync(path);
        AskFor(resizeVm, 2, 1);

        // SaveImage takes the tab before its first await, and the write runs off this thread, so the other tab is
        // active while the write and its follow-up run
        var saving = resizeVm.SaveImage();
        var other = mainVm.WindowTabs.CreateTab();
        Assert.Same(other, mainVm.WindowTabs.ActiveTab.CurrentValue);
        await saving.WaitAsync(Timeout, TestContext.Current.CancellationToken);

        AssertSize(path, 2, 1);
        Assert.Equal((2u, 1u), (tab.Model.PixelWidth, tab.Model.PixelHeight));
        Assert.Equal(path, tab.Model.FileInfo?.FullName);
        Assert.Null(other.FileInfo.CurrentValue);
    }

    [Fact]
    public async Task SaveImage_AnotherTabBecameActive_SavesItsImageAtItsOwnSize()
    {
        var first = WriteImage("a.png", 8, 4);
        var second = WriteImage("b.png", 2, 3);
        var (mainVm, resizeVm, _) = await CreateAsync(first);

        var other = mainVm.WindowTabs.CreateTab();
        await other.Load.LoadAsync(second);
        await resizeVm.SaveImage();

        AssertSize(second, 2, 3);
        AssertSize(first, 8, 4);
    }

    [Fact]
    public async Task ActiveTab_AnotherBecomesActive_StartsOverFromItsImageAndKeepsTheChoices()
    {
        var (mainVm, resizeVm, _) = await CreateAsync(WriteImage("a.png", 8, 4));
        var second = WriteImage("b.png", 2, 3);
        AskFor(resizeVm, 6, 1);
        // WebP
        resizeVm.SelectedConversionIndex.Value = 3;
        resizeVm.IsRemovingMetadata.Value = true;
        resizeVm.Compression.Value = CompressionMode.Lossy;

        var other = mainVm.WindowTabs.CreateTab();
        await other.Load.LoadAsync(second);

        Assert.Equal((2u, 3u), (resizeVm.OriginalPixelWidth.Value, resizeVm.OriginalPixelHeight.Value));
        Assert.Equal(("2", "3"), (resizeVm.DesiredPixelWidth.Value, resizeVm.DesiredPixelHeight.Value));
        Assert.Equal(("PNG", "WEBP"), (resizeVm.OriginalExtension.Value, resizeVm.OutputExtension.Value));
        Assert.True(resizeVm.IsRemovingMetadata.Value);
        Assert.Equal(CompressionMode.Lossy, resizeVm.Compression.Value);
    }

    [Fact]
    public async Task ActiveTab_ShowsNoImageYet_EmptiesTheFieldsAndCannotSave()
    {
        var (mainVm, resizeVm, tab) = await CreateAsync(WriteImage("a.png", 8, 4));

        // A new tab, as one still loading its image
        mainVm.WindowTabs.CreateTab();

        Assert.Equal((string.Empty, string.Empty), (resizeVm.DesiredPixelWidth.Value, resizeVm.DesiredPixelHeight.Value));
        Assert.Equal((string.Empty, string.Empty), (resizeVm.PercentWidth.Value, resizeVm.PercentHeight.Value));
        Assert.Equal((string.Empty, string.Empty), (resizeVm.OriginalFileSize.Value, resizeVm.OriginalExtension.Value));
        Assert.False(resizeVm.CanSave.Value);

        mainVm.WindowTabs.ActiveTab.Value = tab;

        Assert.Equal(("8", "4"), (resizeVm.DesiredPixelWidth.Value, resizeVm.DesiredPixelHeight.Value));
        Assert.Equal(("100", "100"), (resizeVm.PercentWidth.Value, resizeVm.PercentHeight.Value));
        Assert.True(resizeVm.CanSave.Value);
    }

    [Fact]
    public async Task ShownFile_ChangedOnDisk_ShowsItsNewSize()
    {
        var path = WriteImage("a.png", 8, 4);
        var (_, resizeVm, tab) = await CreateAsync(path);

        tab.UpdateShownFile(path, new FileInfo(path), 6, 5);

        Assert.Equal((6u, 5u), (resizeVm.OriginalPixelWidth.Value, resizeVm.OriginalPixelHeight.Value));
        Assert.Equal(("6", "5"), (resizeVm.DesiredPixelWidth.Value, resizeVm.DesiredPixelHeight.Value));
    }

    [Fact]
    public async Task ShownFile_Renamed_KeepsTheSizeTyped()
    {
        var path = WriteImage("a.png", 8, 4);
        var (_, resizeVm, tab) = await CreateAsync(path);
        AskFor(resizeVm, 6, 1);
        var renamed = Path.ChangeExtension(path, ".jpg");
        File.Move(path, renamed);

        tab.UpdateShownFile(path, new FileInfo(renamed));

        Assert.Equal(("6", "1"), (resizeVm.DesiredPixelWidth.Value, resizeVm.DesiredPixelHeight.Value));
        Assert.Equal("JPG", resizeVm.OriginalExtension.Value);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("0", "0")]
    [InlineData("abc", "0")]
    public async Task SaveImage_NoSize_WritesNothingAndStaysOpen(string width, string height)
    {
        var path = WriteImage("a.png", 4, 2);
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var (_, resizeVm, tab) = await CreateAsync(path);
        tab.Orientation.TurnRight();
        _tool.PickedPath = Path.Combine(_testDirectory, "copy.png");
        resizeVm.IsKeepingAspectRatio.Value = false;
        resizeVm.DesiredPixelWidth.Value = width;
        resizeVm.DesiredPixelHeight.Value = height;

        await resizeVm.SaveImage();
        await resizeVm.SaveImageAs();

        Assert.False(_tool.IsClosed);
        Assert.Equal(0, _tool.TimesAsked);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal(1, tab.Orientation.Current.CurrentValue.QuarterTurns);
    }

    [Fact]
    public async Task SaveImage_Svg_StaysOneWithoutTheOptionsForPixels()
    {
        var path = WriteSvg("a.svg", "width=\"4\" height=\"2\"");
        var (_, resizeVm, tab) = await CreateAsync(path);
        tab.ImageType.Value = ImageType.Svg;
        resizeVm.IsRemovingMetadata.Value = true;
        resizeVm.Compression.Value = CompressionMode.Lossless;
        AskFor(resizeVm, 40, 20);

        await resizeVm.SaveImage();

        Assert.True(_tool.IsClosed);
        Assert.Contains("width=\"40\" height=\"20\"",
            await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EncodeOptions_SvgOutput_AreOffWithTheChoiceKept()
    {
        var (_, resizeVm, _) = await CreateAsync(WriteSvg("a.svg", "width=\"4\" height=\"2\""));
        resizeVm.IsRemovingMetadata.Value = true;

        Assert.False(resizeVm.AreEncodeOptionsEnabled.Value);
        Assert.True(resizeVm.CanSave.Value);

        // To PNG and back
        resizeVm.SelectedConversionIndex.Value = 1;
        Assert.True(resizeVm.AreEncodeOptionsEnabled.Value);
        resizeVm.SelectedConversionIndex.Value = 0;
        Assert.False(resizeVm.AreEncodeOptionsEnabled.Value);
        Assert.True(resizeVm.IsRemovingMetadata.Value);
    }

    [Fact]
    public async Task CanSave_SvgThatStatesNoSize_OnlyInAnotherFormat()
    {
        var (_, resizeVm, _) = await CreateAsync(WriteSvg("a.svg", string.Empty));

        Assert.False(resizeVm.CanSave.Value);

        resizeVm.SelectedConversionIndex.Value = 1;

        Assert.True(resizeVm.CanSave.Value);
    }

    [Fact]
    public async Task SaveImage_SvgThatStatesNoSize_TellsTheUserAndStaysOpen()
    {
        // Enter in a size box saves without the button
        var path = WriteSvg("a.svg", string.Empty);
        var (_, resizeVm, tab) = await CreateAsync(path);
        tab.ImageType.Value = ImageType.Svg;
        AskFor(resizeVm, 40, 20);
        var previous = TranslationManager.Swap(new LanguageModel { SvgWithoutSizeNotSaved = "No size" });
        try
        {
            await resizeVm.SaveImage();
        }
        finally
        {
            TranslationManager.Swap(previous);
        }

        Assert.False(_tool.IsClosed);
        Assert.Equal("No size", Assert.Single(_tool.Messages));
    }

    // A Main Window whose active tab loaded the file at path, or shows nothing when it is null, and its Resize tool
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

    // Asks for exactly width x height, as typed with the aspect unlinked
    private static void AskFor(ResizeImageViewModel resizeVm, uint width, uint height)
    {
        resizeVm.IsKeepingAspectRatio.Value = false;
        resizeVm.DesiredPixelWidth.Value = width.ToString();
        resizeVm.DesiredPixelHeight.Value = height.ToString();
    }

    // An effects view model whose Effects Render of the tab's file is blue, rendered for a non-default sharpen
    private async Task<EffectsViewModel> RenderBlueAsync(TabViewModel tab)
    {
        var effects = new EffectsViewModel(tab.FileInfo, (file, _, _) =>
        {
            using var shown = new MagickImage(file);
            return Task.FromResult<MagickImage?>(new MagickImage(MagickColors.Blue, shown.Width, shown.Height));
        });
        var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = effects.Rendered.Subscribe(_ => published.TrySetResult());

        effects.Sharpen.Value = 5;

        await published.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        return effects;
    }

    private string WriteSvg(string name, string size)
    {
        var path = Path.Combine(_testDirectory, name);
        File.WriteAllText(path,
            $"""<svg xmlns="http://www.w3.org/2000/svg" {size}><rect width="4" height="2" fill="red"/></svg>""");
        return path;
    }

    private string WriteImage(string name, uint width, uint height)
    {
        var path = Path.Combine(_testDirectory, name);
        using var image = new MagickImage(MagickColors.Red, width, height);
        image.Write(path);
        return path;
    }

    private static void AssertSize(string path, uint width, uint height)
    {
        using var image = new MagickImage(path);
        Assert.Equal((width, height), (image.Width, image.Height));
    }

    // The red, green and blue of the top-left pixel
    private static (byte R, byte G, byte B) PixelAt(string path)
    {
        using var image = new MagickImage(path);
        using var pixels = image.GetPixels();
        var color = pixels.GetPixel(0, 0).ToColor()!;
        return (color.R, color.G, color.B);
    }

    private static (byte R, byte G, byte B) Rgb(MagickColor color) => (color.R, color.G, color.B);

    private sealed class FixedPixels(uint width, uint height) : ISingleImagePixels
    {
        public MagickImage? Read(TabViewModel tab) => new(MagickColors.Green, width, height);
    }
}
