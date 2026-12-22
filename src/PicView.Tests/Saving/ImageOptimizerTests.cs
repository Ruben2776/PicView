using ImageMagick;
using ImageOptimizer = PicView.Avalonia.ImageHandling.ImageOptimizer;
using PicView.Core.ImageDecoding;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using PicView.Tests.Config;
using R3;

namespace PicView.Tests.Saving;

/// <summary>
/// Optimize runs only where its availability rule allows it (ADR-0054).
/// </summary>
[Collection("Sequential")]
public class ImageOptimizerTests : IDisposable
{
    private readonly string _testDirectory = Path.Combine(Path.GetTempPath(), "PicViewTests_" + Guid.NewGuid());
    private readonly CoreViewModel _core;

    public ImageOptimizerTests()
    {
        SetDefaults();
        TranslationManager.Init();
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        _core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        Directory.CreateDirectory(_testDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDirectory))
        {
            Directory.Delete(_testDirectory, true);
        }
    }

    [Fact]
    public async Task OptimizeImageAsync_Webp_WritesNothing()
    {
        var path = Path.Combine(_testDirectory, "a.webp");
        using (var image = new MagickImage(MagickColors.Red, 4, 2))
        {
            image.Write(path, MagickFormat.WebP);
        }

        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var writtenAt = File.GetLastWriteTimeUtc(path);
        using var vm = new MainWindowViewModel(_core, _core.Translation, _core.AppSettings, _core.GallerySettings);
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(new ImageModel { FileInfo = new FileInfo(path), Image = new object(), ImageType = ImageType.Bitmap });
        Assert.False(vm.Availability.CanOptimize.Value);
        var claims = 0;
        using var busy = tab.IsBusy.AsObservable().Where(static isBusy => isBusy).Subscribe(_ => claims++);

        await ImageOptimizer.OptimizeImageAsync(vm);

        // The writer claims the tab Busy before it reads or writes anything, so no claim means it never ran
        Assert.Equal(0, claims);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal(writtenAt, File.GetLastWriteTimeUtc(path));
    }

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }
}
