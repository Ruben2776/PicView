using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using PicView.Tests.Config;

namespace PicView.Tests.ImageInfo;

[Collection("Sequential")]
public class ImageInfoWindowViewModelTests
{
    public ImageInfoWindowViewModelTests()
    {
        SetDefaults();
        TranslationManager.LoadLanguage("en");
    }

    [Fact]
    public void UpdatePrintSizes_TypedSizeSmallerThanTheImage_ShowsTheTypedSizesRatio()
    {
        var vm = new MainWindowViewModel(new CoreViewModel(null, file => new ImageModel { FileInfo = file }),
            new TranslationViewModel(), GlobalSettingsAccess.Active(StartedSettings.New()), new GallerySharedSettingsViewModel(TestSave.None()));
        using var exif = new ExifViewModel();
        vm.Exif = exif;
        using var infoWindow = new ImageInfoWindowViewModel(vm);
        vm.WindowTabs.ActiveTab.Value.Model = new ImageModel { PixelWidth = 4000, PixelHeight = 3000 };

        // 800 typed as the width keeps the aspect, so the height becomes 600
        infoWindow.UpdatePrintSizes(800, 600);

        Assert.StartsWith("4:3 ", exif.AspectRatio.Value);
    }

    [Fact]
    public void Dispose_DisposesEveryWidth()
    {
        var vm = new MainWindowViewModel(new CoreViewModel(null, file => new ImageModel { FileInfo = file }),
            new TranslationViewModel(), GlobalSettingsAccess.Active(StartedSettings.New()), new GallerySharedSettingsViewModel(TestSave.None()));
        var infoWindow = new ImageInfoWindowViewModel(vm);

        infoWindow.Dispose();

        Assert.True(infoWindow.TextBoxMaxWidth.IsDisposed);
        Assert.True(infoWindow.ExtraTextBoxMaxWidth.IsDisposed);
    }
}
