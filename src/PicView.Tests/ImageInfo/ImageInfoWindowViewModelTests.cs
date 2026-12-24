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

    [Theory]
    [InlineData(0, 0)]
    [InlineData(72, 0)]
    [InlineData(0, 72)]
    public void UpdatePrintSizes_UnknownDpi_LeavesPrintSizesBlank(double dpiX, double dpiY)
    {
        var vm = new MainWindowViewModel(new CoreViewModel(null, file => new ImageModel { FileInfo = file }),
            new TranslationViewModel(), GlobalSettingsAccess.Active(StartedSettings.New()), new GallerySharedSettingsViewModel(TestSave.None()));
        using var exif = new ExifViewModel();
        vm.Exif = exif;
        using var infoWindow = new ImageInfoWindowViewModel(vm);
        vm.WindowTabs.ActiveTab.Value.Model = new ImageModel { PixelWidth = 4000, PixelHeight = 3000 };
        exif.DpiX.Value = dpiX;
        exif.DpiY.Value = dpiY;
        // What UpdateExifValues leaves on screen for an image without density
        exif.PrintSizeInch.Value = string.Empty;
        exif.PrintSizeCm.Value = string.Empty;
        exif.SizeMp.Value = string.Empty;

        infoWindow.UpdatePrintSizes(800, 600);

        Assert.Equal(string.Empty, exif.PrintSizeInch.Value);
        Assert.Equal(string.Empty, exif.PrintSizeCm.Value);
        Assert.Equal(string.Empty, exif.SizeMp.Value);
        Assert.StartsWith("4:3 ", exif.AspectRatio.Value);
    }

    [Fact]
    public void UpdatePrintSizes_WithDpi_UpdatesPrintSizesFromTheTypedSize()
    {
        var vm = new MainWindowViewModel(new CoreViewModel(null, file => new ImageModel { FileInfo = file }),
            new TranslationViewModel(), GlobalSettingsAccess.Active(StartedSettings.New()), new GallerySharedSettingsViewModel(TestSave.None()));
        using var exif = new ExifViewModel();
        vm.Exif = exif;
        using var infoWindow = new ImageInfoWindowViewModel(vm);
        vm.WindowTabs.ActiveTab.Value.Model = new ImageModel { PixelWidth = 4000, PixelHeight = 3000 };
        exif.DpiX.Value = 72;
        exif.DpiY.Value = 72;

        infoWindow.UpdatePrintSizes(720, 360);

        Assert.Equal("10 x 5 inches", exif.PrintSizeInch.Value);
        Assert.Equal("25.4 x 12.7 centimeters", exif.PrintSizeCm.Value);
        Assert.Equal("0.26 megapixels", exif.SizeMp.Value);
        Assert.StartsWith("2:1 ", exif.AspectRatio.Value);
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
