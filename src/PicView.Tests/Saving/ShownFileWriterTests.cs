using ImageMagick;
using PicView.Core.BatchResize;
using PicView.Core.FileHandling;
using PicView.Core.ImageDecoding;
using PicView.Core.ImageTransformations;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Saving;
using PicView.Core.ViewModels;
using PicView.Tests.Navigation;
using R3;
using Orientation = PicView.Core.ImageTransformations.Orientation;

namespace PicView.Tests.Saving;

[Collection("Sequential")]
public class ShownFileWriterTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly string _testDirectory = Path.Combine(Path.GetTempPath(), "PicViewTests_" + Guid.NewGuid());
    private readonly SharedImageCache _cache;
    private readonly List<IDisposable> _disposables = [];
    private readonly RecordingPlatform _platform = new();

    // How many times the cache decoded a model
    private int _decodes;

    public ShownFileWriterTests()
    {
        _cache = new SharedImageCache(file =>
        {
            Interlocked.Increment(ref _decodes);
            return new ImageModel { FileInfo = file };
        });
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
    public async Task Copy_TurnedFile_WritesItTurned()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = CreateTab(source);
        tab.Orientation.TurnRight();
        var destination = Path.Combine(_testDirectory, "other.png");

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, CopyTo(destination));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.Equal(destination, result.WrittenPath);
        Assert.True(result.TurnApplied);
        AssertSize(destination, 1, 2);
        AssertSize(source, 2, 1);
        Assert.Equal(1, tab.Orientation.Current.CurrentValue.QuarterTurns);
    }

    [Fact]
    public async Task Copy_KeepsTurnAndEffects()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = CreateTab(source);
        tab.Orientation.TurnRight();
        var effects = await RenderBlueAsync(tab);
        var destination = Path.Combine(_testDirectory, "other.png");

        var result = await new ShownFileWriter(() => effects).WriteAsync(tab, CopyTo(destination));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.True(result.EffectsApplied);
        Assert.Equal(5, effects.Sharpen.Value);
        Assert.Equal(1, tab.Orientation.Current.CurrentValue.QuarterTurns);
        AssertSize(destination, 1, 2);
        Assert.Equal(Rgb(MagickColors.Blue), PixelAt(destination));
    }

    [Fact]
    public async Task Unedited_IgnoresEffects()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = CreateTab(source);
        var effects = await RenderBlueAsync(tab);
        var destination = Path.Combine(_testDirectory, "other.png");

        var result = await new ShownFileWriter(() => effects).WriteAsync(tab,
            new ShownFileWrite(WriteSource.Unedited, default, new WriteDestination.Copy(destination)));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.False(result.EffectsApplied);
        Assert.Equal(Rgb(MagickColors.Red), PixelAt(destination));
    }

    [Fact]
    public async Task SingleImage_ReadsThroughTheSeam()
    {
        var tab = CreateTab(null);
        var writer = new ShownFileWriter(() => null) { SingleImagePixels = new FixedPixels(3, 2) };
        var destination = Path.Combine(_testDirectory, "single.png");

        var result = await writer.WriteAsync(tab, CopyTo(destination));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        AssertSize(destination, 3, 2);
    }

    [Fact]
    public async Task SingleImage_WithoutSeam_NothingToWrite()
    {
        var tab = CreateTab(null);
        var destination = Path.Combine(_testDirectory, "single.png");

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, CopyTo(destination));

        Assert.Equal(WriteOutcome.NothingToWrite, result.Outcome);
        Assert.False(File.Exists(destination));
    }

    [Fact]
    public async Task Resize_WidthOnly_KeepsAspect()
    {
        var source = WriteImage("source.png", MagickColors.Red, 4, 2);
        var tab = CreateTab(source);
        var destination = Path.Combine(_testDirectory, "other.png");

        var result = await new ShownFileWriter(() => null).WriteAsync(tab,
            new ShownFileWrite(WriteSource.SaveSource, new WriteEdits(Width: 2), new WriteDestination.Copy(destination)));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        AssertSize(destination, 2, 1);
    }

    [Fact]
    public async Task Cut_UsesCropRender()
    {
        var source = WriteImage("source.png", MagickColors.Red, 4, 4);
        var tab = CreateTab(source);
        var destination = Path.Combine(_testDirectory, "other.png");

        var result = await new ShownFileWriter(() => null).WriteAsync(tab,
            new ShownFileWrite(WriteSource.SaveSource, new WriteEdits(Cut: new PixelArea(0, 0, 2, 1)),
                new WriteDestination.Copy(destination)));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        AssertSize(destination, 2, 1);
    }

    [Fact]
    public async Task OverItself_RecyclesACopyBeforeWriting()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        tab.Orientation.TurnRight();

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, OverItself());

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.Equal(source, result.WrittenPath);
        var recycled = Assert.Single(_platform.Deleted);
        Assert.NotEqual(source, recycled.Path);
        using (var old = new MagickImage(recycled.Bytes))
        {
            Assert.Equal((2u, 1u), (old.Width, old.Height));
        }

        AssertSize(source, 1, 2);
        Assert.Equal(Orientation.Upright, tab.Orientation.Current.CurrentValue);
    }

    [Fact]
    public async Task OverItself_TwoAtOnce_TurnsTheFileOnce()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        tab.Orientation.TurnRight();

        // Two writers, as the Main Window's and the file saver's are
        var first = new ShownFileWriter(() => null).WriteAsync(tab, OverItself()).AsTask();
        var second = new ShownFileWriter(() => null).WriteAsync(tab, OverItself()).AsTask();
        var results = await Task.WhenAll(first, second);

        Assert.All(results, result => Assert.Equal(WriteOutcome.Written, result.Outcome));
        AssertSize(source, 1, 2);
        Assert.Equal(Orientation.Upright, tab.Orientation.Current.CurrentValue);
    }

    [Fact]
    public async Task OverItself_NoRecycleBin_StillWrites()
    {
        _platform.HasRecycleBin = false;
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        tab.Orientation.TurnRight();

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, OverItself());

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.Empty(_platform.Deleted);
        AssertSize(source, 1, 2);
    }

    [Fact]
    public async Task OverItself_EffectsApplied_ResetsEffects()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        var effects = await RenderBlueAsync(tab);

        var result = await new ShownFileWriter(() => effects).WriteAsync(tab, OverItself());

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.True(result.EffectsApplied);
        Assert.Equal(0, effects.Sharpen.Value);
        Assert.Equal(Rgb(MagickColors.Blue), PixelAt(source));
    }

    [Fact]
    public async Task OverItself_Unchanged_KeepsTheShownModel()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        var before = tab.Model;
        var decodes = _decodes;

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, OverItself());

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.Same(before, tab.Model);
        Assert.Equal(decodes, _decodes);
    }

    [Fact]
    public async Task OverItself_Unchanged_WritesAndRecyclesNothing()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        var old = await File.ReadAllBytesAsync(source, TestContext.Current.CancellationToken);
        var written = File.GetLastWriteTimeUtc(source);

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, OverItself());

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.Equal(source, result.WrittenPath);
        Assert.Empty(_platform.Deleted);
        Assert.Equal(old, await File.ReadAllBytesAsync(source, TestContext.Current.CancellationToken));
        Assert.Equal(written, File.GetLastWriteTimeUtc(source));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task OverItself_TurnedOrFlippedSvg_KeepsTheVectorFile(bool turn, bool flip)
    {
        var source = WriteSvg("drawing.svg");
        var tab = SvgTab(source, turn, flip);
        var old = await File.ReadAllBytesAsync(source, TestContext.Current.CancellationToken);

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, OverItself());

        Assert.Equal(WriteOutcome.SvgNotRasterized, result.Outcome);
        Assert.Null(result.WrittenPath);
        Assert.Equal(old, await File.ReadAllBytesAsync(source, TestContext.Current.CancellationToken));
        Assert.StartsWith("<svg", await File.ReadAllTextAsync(source, TestContext.Current.CancellationToken),
            StringComparison.Ordinal);
        Assert.Empty(_platform.Deleted);
        Assert.NotEqual(Orientation.Upright, tab.Orientation.Current.CurrentValue);
    }

    [Fact]
    public async Task Replace_TurnedSvgWithAnotherSvg_KeepsTheVectorFile()
    {
        var source = WriteSvg("drawing.svg");
        var tab = SvgTab(source, turn: true, flip: false);
        var destination = Path.Combine(_testDirectory, "other.svg");

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, ReplaceWith(destination));

        Assert.Equal(WriteOutcome.SvgNotRasterized, result.Outcome);
        Assert.False(File.Exists(destination));
        Assert.True(File.Exists(source));
        Assert.Empty(_platform.Deleted);
    }

    [Fact]
    public async Task Copy_TurnedSvgToPng_WritesItTurned()
    {
        var source = WriteSvg("drawing.svg");
        var tab = SvgTab(source, turn: true, flip: false);
        var destination = Path.Combine(_testDirectory, "drawing.png");

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, CopyTo(destination));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        AssertSize(destination, 1, 2);
        Assert.StartsWith("<svg", await File.ReadAllTextAsync(source, TestContext.Current.CancellationToken),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task OverItself_UnchangedButEffects_WritesTheRender()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        var effects = await RenderBlueAsync(tab);

        var result = await new ShownFileWriter(() => effects).WriteAsync(tab, OverItself());

        Assert.True(result.EffectsApplied);
        Assert.Single(_platform.Deleted);
        Assert.Equal(Rgb(MagickColors.Blue), PixelAt(source));
    }

    [Fact]
    public async Task OverItself_ArchivePage_ShowsItAgain()
    {
        var page = TempFileManager.GetNewTempFilePath("page.png");
        try
        {
            using (var image = new MagickImage(MagickColors.Red, 4, 2))
            {
                image.Write(page);
            }

            var tab = await LoadTabAsync(page);
            var before = tab.Model;

            var result = await new ShownFileWriter(() => null).WriteAsync(tab,
                new ShownFileWrite(WriteSource.SaveSource, new WriteEdits(Width: 2),
                    new WriteDestination.OverItself()));

            Assert.Equal(WriteOutcome.Written, result.Outcome);
            Assert.NotSame(before, tab.Model);
            Assert.Equal(page, tab.Model.FileInfo?.FullName);
            AssertSize(page, 2, 1);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(page)!, true);
        }
    }

    [Fact]
    public async Task OverItself_LosslessOptimize_KeepsThePixelsAndRecyclesACopy()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        tab.Orientation.TurnRight();

        var result = await new ShownFileWriter(() => null).WriteAsync(tab,
            new ShownFileWrite(WriteSource.Unedited, new WriteEdits(LosslessOptimize: true),
                new WriteDestination.OverItself()));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.False(result.TurnApplied);
        Assert.Single(_platform.Deleted);
        AssertSize(source, 2, 1);
        Assert.Equal(Rgb(MagickColors.Red), PixelAt(source));
    }

    [Fact]
    public async Task Optimize_KeepsTheTurnAndForgetsTheThumbnail()
    {
        var wasReset = Settings.Zoom.ResetZoomOnChange;
        Settings.Zoom.ResetZoomOnChange = false;
        try
        {
            var source = WriteImage("source.png", MagickColors.Red, 2, 1);
            var services = TestTabServices.For(_cache, platform: _platform);
            var tab = new TabViewModel(new MainWindowViewModel(null!, null!, null!, null!), services);
            _disposables.Add(tab);
            await tab.Load.LoadAsync(source);
            tab.Orientation.TurnRight();
            services.Thumbnails.Keep(tab.Id, source, new object(), 100);

            var result = await new ShownFileWriter(() => null).WriteAsync(tab,
                new ShownFileWrite(WriteSource.Unedited, new WriteEdits(LosslessOptimize: true),
                    new WriteDestination.OverItself()));

            Assert.Equal(WriteOutcome.Written, result.Outcome);
            // The file was not turned, so the tab still shows it turned
            Assert.Equal(1, tab.Orientation.Current.CurrentValue.QuarterTurns);
            Assert.False(services.Thumbnails.TryGetKept(new FileInfo(source), out _, out _));
            AssertSize(source, 2, 1);
        }
        finally
        {
            Settings.Zoom.ResetZoomOnChange = wasReset;
        }
    }

    [Fact]
    public async Task OverItself_EffectsApplied_ResetsThemOnTheUiThread()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        var effects = await RenderBlueAsync(tab);
        var sharpenOnUiThread = -1.0;
        var writer = new ShownFileWriter(() => effects)
        {
            UiThread = action =>
            {
                action();
                sharpenOnUiThread = effects.Sharpen.Value;
                return Task.CompletedTask;
            }
        };

        await writer.WriteAsync(tab, OverItself());

        Assert.Equal(0, sharpenOnUiThread);
    }

    [Fact]
    public async Task OverItself_LosslessOptimizeUnsupported_NothingToWrite()
    {
        var source = WriteImage("source.bmp", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        var before = tab.Model;

        var result = await new ShownFileWriter(() => null).WriteAsync(tab,
            new ShownFileWrite(WriteSource.Unedited, new WriteEdits(LosslessOptimize: true),
                new WriteDestination.OverItself()));

        Assert.Equal(WriteOutcome.NothingToWrite, result.Outcome);
        Assert.Empty(_platform.Deleted);
        Assert.Same(before, tab.Model);
    }

    [Fact]
    public async Task Copy_OntoTheShownFile_ShowsItAgain()
    {
        var source = WriteImage("source.png", MagickColors.Red, 4, 2);
        var tab = await LoadTabAsync(source);
        var before = tab.Model;

        var result = await new ShownFileWriter(() => null).WriteAsync(tab,
            new ShownFileWrite(WriteSource.SaveSource, new WriteEdits(Width: 2),
                new WriteDestination.Copy(source.ToUpperInvariant())));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.NotSame(before, tab.Model);
        Assert.Single(_platform.Deleted);
        AssertSize(source, 2, 1);
    }

    [Fact]
    public async Task OverItself_NoFile_NothingToWrite()
    {
        var tab = CreateTab(null);

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, OverItself());

        Assert.Equal(WriteOutcome.NothingToWrite, result.Outcome);
    }

    [Fact]
    public async Task Copy_OntoExistingFile_RecyclesItFirst()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var destination = WriteImage("other.png", MagickColors.Green, 3, 3);
        var old = await File.ReadAllBytesAsync(destination, TestContext.Current.CancellationToken);
        var tab = CreateTab(source);

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, CopyTo(destination));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        var recycled = Assert.Single(_platform.Deleted);
        Assert.Equal(old, recycled.Bytes);
        AssertSize(destination, 2, 1);
    }

    [Fact]
    public async Task Copy_ToNewPath_RecyclesNothing()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = CreateTab(source);

        await new ShownFileWriter(() => null).WriteAsync(tab, CopyTo(Path.Combine(_testDirectory, "other.png")));

        Assert.Empty(_platform.Deleted);
    }

    [Fact]
    public async Task Replace_NameTaken_WritesAndDeletesNothing()
    {
        var source = WriteImage("a.png", MagickColors.Red, 2, 1);
        var taken = WriteImage("a.jpg", MagickColors.Green, 3, 3);
        var old = await File.ReadAllBytesAsync(taken, TestContext.Current.CancellationToken);
        var tab = await LoadTabAsync(source);

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, ReplaceWith(taken));

        Assert.Equal(WriteOutcome.NameTaken, result.Outcome);
        Assert.Equal(old, await File.ReadAllBytesAsync(taken, TestContext.Current.CancellationToken));
        Assert.True(File.Exists(source));
        Assert.Empty(_platform.Deleted);
    }

    [Fact]
    public async Task Replace_ShowsTheNewFileAndRecyclesTheOriginal()
    {
        var wasReset = Settings.Zoom.ResetZoomOnChange;
        Settings.Zoom.ResetZoomOnChange = false;
        try
        {
            var source = WriteImage("a.png", MagickColors.Red, 2, 1);
            var tab = await LoadTabAsync(source);
            tab.Orientation.TurnRight();
            var newPath = Path.Combine(_testDirectory, "a.jpg");

            var result = await new ShownFileWriter(() => null).WriteAsync(tab, ReplaceWith(newPath));

            Assert.Equal(WriteOutcome.Written, result.Outcome);
            Assert.Equal(newPath, tab.Model.FileInfo?.FullName);
            Assert.Equal(Orientation.Upright, tab.Orientation.Current.CurrentValue);
            Assert.False(File.Exists(source));
            Assert.Contains(_platform.Deleted, d => d.Path.EndsWith("a.png", StringComparison.Ordinal));
            AssertSize(newPath, 1, 2);
        }
        finally
        {
            Settings.Zoom.ResetZoomOnChange = wasReset;
        }
    }

    [Fact]
    public async Task Replace_SamePathOtherCase_DoesNotDeleteTheNewFile()
    {
        var source = WriteImage("a.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        var newPath = Path.Combine(_testDirectory, "a.PNG");

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, ReplaceWith(newPath));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.True(File.Exists(newPath));
        Assert.Single(_platform.Deleted);
    }

    [Fact]
    public async Task Replace_RecycleRefused_KeepsTheOriginal()
    {
        // As when the user answers No to the shell's "delete permanently?" for a file too large for the Recycle Bin
        _platform.RecycleSucceeds = false;
        var source = WriteImage("a.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        var newPath = Path.Combine(_testDirectory, "a.jpg");

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, ReplaceWith(newPath));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.True(File.Exists(source));
        Assert.True(File.Exists(newPath));
        Assert.Equal(newPath, tab.Model.FileInfo?.FullName);
    }

    [Fact]
    public async Task Replace_NoRecycleBin_DeletesTheOriginal()
    {
        _platform.HasRecycleBin = false;
        var source = WriteImage("a.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        var newPath = Path.Combine(_testDirectory, "a.jpg");

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, ReplaceWith(newPath));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.False(File.Exists(source));
        Assert.Empty(_platform.Deleted);
        Assert.Equal(newPath, tab.Model.FileInfo?.FullName);
    }

    [Fact]
    public async Task OverItself_RecycleOnSaveOff_WritesWithNoBackup()
    {
        Settings.UIProperties.RecycleOnSave = false;
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        tab.Orientation.TurnRight();

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, OverItself());

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.Empty(_platform.Deleted);
        AssertSize(source, 1, 2);
    }

    [Fact]
    public async Task Copy_OntoExistingFile_RecycleOnSaveOff_RecyclesNothing()
    {
        Settings.UIProperties.RecycleOnSave = false;
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var existing = WriteImage("existing.png", MagickColors.Blue, 4, 4);
        var tab = CreateTab(source);

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, CopyTo(existing));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.Empty(_platform.Deleted);
        AssertSize(existing, 2, 1);
    }

    [Fact]
    public async Task Replace_RecycleOnSaveOff_DeletesTheOriginalPermanently()
    {
        Settings.UIProperties.RecycleOnSave = false;
        var source = WriteImage("a.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        var newPath = Path.Combine(_testDirectory, "a.jpg");

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, ReplaceWith(newPath));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.False(File.Exists(source));
        Assert.Empty(_platform.Deleted);
        Assert.Equal(newPath, tab.Model.FileInfo?.FullName);
    }

    [Fact]
    public async Task OverItself_RecyclesTheBackupQuietly()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        tab.Orientation.TurnRight();

        await new ShownFileWriter(() => null).WriteAsync(tab, OverItself());

        var recycled = Assert.Single(_platform.RecycledQuietly);
        Assert.True(TempFileManager.IsInTempFolder(recycled));
    }

    [Fact]
    public async Task OverItself_BackupAsksTheBinOfTheTempCopy()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        // The original's drive has no Recycle Bin; the temp folder's drive has one
        _platform.HasRecycleBinAt = path => !string.Equals(path, source, StringComparison.OrdinalIgnoreCase);
        var tab = await LoadTabAsync(source);
        tab.Orientation.TurnRight();

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, OverItself());

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.Single(_platform.RecycledQuietly);
    }

    [Fact]
    public async Task OverItself_BackupNotRecycled_StillWrites()
    {
        _platform.RecycleSucceeds = false;
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = await LoadTabAsync(source);
        tab.Orientation.TurnRight();

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, OverItself());

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        AssertSize(source, 1, 2);
    }

    [Fact]
    public async Task Copy_MalformedPath_Fails()
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = CreateTab(source);

        var result = await new ShownFileWriter(() => null).WriteAsync(tab,
            CopyTo(Path.Combine(_testDirectory, "bad\0name.png")));

        Assert.Equal(WriteOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task Copy_ToNewPathEncodeFails_LeavesNoFile()
    {
        // JPEG takes no side over 65500 pixels, so the encode fails
        var source = WriteImage("source.png", MagickColors.Red, 70000, 1);
        var tab = CreateTab(source);
        var destination = Path.Combine(_testDirectory, "other.jpg");

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, CopyTo(destination));

        Assert.Equal(WriteOutcome.Failed, result.Outcome);
        Assert.False(File.Exists(destination));
    }

    [Theory]
    [InlineData("other.ico", new byte[] { 0, 0, 1, 0 })]
    [InlineData("other.qoi", new byte[] { (byte)'q', (byte)'o', (byte)'i', (byte)'f' })]
    public async Task Copy_ExtensionWithNoListedFormat_WritesThatFormat(string name, byte[] header)
    {
        var source = WriteImage("source.png", MagickColors.Red, 2, 1);
        var tab = CreateTab(source);
        var destination = Path.Combine(_testDirectory, name);

        var result = await new ShownFileWriter(() => null).WriteAsync(tab, CopyTo(destination));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        var bytes = await File.ReadAllBytesAsync(destination, TestContext.Current.CancellationToken);
        Assert.Equal(header, bytes[..header.Length]);
    }

    [Theory]
    [InlineData("other.jpg", true)]
    [InlineData("other.png", false)]
    [InlineData("other.webp", true)]
    public async Task Copy_StripMetadata_WritesNoMetadataAndKeepsTheColorProfile(string name, bool embedsProfile)
    {
        var source = WriteJpegWithMetadata("source.jpg");
        var tab = CreateTab(source);
        var destination = Path.Combine(_testDirectory, name);

        var result = await new ShownFileWriter(() => null).WriteAsync(tab,
            new ShownFileWrite(WriteSource.SaveSource, new WriteEdits(StripMetadata: true),
                new WriteDestination.Copy(destination)));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        using var written = new MagickImage(destination);
        Assert.Null(written.GetExifProfile());
        // The PNG encoder writes an sRGB profile as an sRGB chunk, with or without the metadata
        if (embedsProfile)
        {
            Assert.NotNull(written.GetColorProfile());
        }
    }

    [Fact]
    public async Task Copy_WithoutStripMetadata_KeepsTheMetadata()
    {
        var source = WriteJpegWithMetadata("source.jpg");
        var tab = CreateTab(source);
        var destination = Path.Combine(_testDirectory, "other.jpg");

        await new ShownFileWriter(() => null).WriteAsync(tab, CopyTo(destination));

        using var written = new MagickImage(destination);
        Assert.Equal("Someone", written.GetExifProfile()?.GetValue(ExifTag.Artist)?.Value);
    }

    [Fact]
    public async Task OverItself_StripMetadata_WritesOnceAndShowsTheFileAgain()
    {
        var source = WriteJpegWithMetadata("source.jpg");
        var tab = CreateTab(source);

        var result = await new ShownFileWriter(() => null).WriteAsync(tab,
            new ShownFileWrite(WriteSource.SaveSource, new WriteEdits(StripMetadata: true),
                new WriteDestination.OverItself()));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        using var written = new MagickImage(source);
        Assert.Null(written.GetExifProfile());
    }

    [Fact]
    public async Task Copy_Compression_CompressesTheWrittenFile()
    {
        var source = WriteImage("source.png", MagickColors.Red, 64, 64);
        var tab = CreateTab(source);
        var plain = Path.Combine(_testDirectory, "plain.png");
        var compressed = Path.Combine(_testDirectory, "compressed.png");
        var writer = new ShownFileWriter(() => null);

        await writer.WriteAsync(tab, CopyTo(plain));
        var result = await writer.WriteAsync(tab,
            new ShownFileWrite(WriteSource.SaveSource, new WriteEdits(Compression: CompressionMode.Lossless),
                new WriteDestination.Copy(compressed)));

        Assert.Equal(WriteOutcome.Written, result.Outcome);
        Assert.True(new FileInfo(compressed).Length < new FileInfo(plain).Length);
        Assert.Equal(Rgb(MagickColors.Red), PixelAt(compressed));
    }

    // A JPEG with an Exif artist and an sRGB colour profile
    private string WriteJpegWithMetadata(string name)
    {
        var path = Path.Combine(_testDirectory, name);
        using var image = new MagickImage(MagickColors.Red, 8, 8);
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Artist, "Someone");
        image.SetProfile(exif);
        image.SetProfile(ColorProfiles.SRGB);
        image.Write(path, MagickFormat.Jpeg);
        return path;
    }

    private static ShownFileWrite ReplaceWith(string newPath) =>
        new(WriteSource.SaveSource, default, new WriteDestination.Replace(newPath));

    private static ShownFileWrite OverItself() =>
        new(WriteSource.SaveSource, default, new WriteDestination.OverItself());

    // A tab that loaded the file at path, so it shows it with an iterator over its folder
    private async Task<TabViewModel> LoadTabAsync(string path)
    {
        var tab = CreateTab(null);
        await tab.Load.LoadAsync(path);
        return tab;
    }

    private static ShownFileWrite CopyTo(string destination) =>
        new(WriteSource.SaveSource, default, new WriteDestination.Copy(destination));

    // A tab showing the file at path, or no file when it is null
    private TabViewModel CreateTab(string? path)
    {
        var services = TestTabServices.For(_cache, platform: _platform);
        var tab = new TabViewModel(new MainWindowViewModel(null!, null!, null!, null!), services);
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
        var effects = new EffectsViewModel(tab.FileInfo, (file, _, _) =>
        {
            using var shown = new MagickImage(file);
            return Task.FromResult<MagickImage?>(new MagickImage(MagickColors.Blue, shown.Width, shown.Height));
        });
        _disposables.Add(effects);
        var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = effects.Rendered.Subscribe(_ => published.TrySetResult());

        effects.Sharpen.Value = 5;

        await published.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
        return effects;
    }

    private string WriteImage(string name, MagickColor color, uint width, uint height)
    {
        var path = Path.Combine(_testDirectory, name);
        using var image = new MagickImage(color, width, height);
        image.Write(path);
        return path;
    }

    // A 2x1 SVG: a red rectangle
    private string WriteSvg(string name)
    {
        var path = Path.Combine(_testDirectory, name);
        File.WriteAllText(path,
            """<svg xmlns="http://www.w3.org/2000/svg" width="2" height="1"><rect width="2" height="1" fill="red"/></svg>""");
        return path;
    }

    // A tab showing the SVG at path, turned right and flipped as asked
    private TabViewModel SvgTab(string path, bool turn, bool flip)
    {
        var tab = CreateTab(path);
        tab.ImageType.Value = ImageType.Svg;
        if (turn)
        {
            tab.Orientation.TurnRight();
        }

        if (flip)
        {
            tab.Orientation.Flip();
        }

        return tab;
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
