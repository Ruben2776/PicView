using ImageMagick;
using PicView.Avalonia.FileSystem;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using static PicView.Tests.UI.TabViewsHarness;

namespace PicView.Tests.FileTests;

[Collection("Sequential")]
public class MapActionsTests
{
    private const string GoogleLink = "https://www.google.com/maps/search/?api=1&query=55.5,12.25";

    // The links openMap was called with, so no test opens a browser
    private readonly List<string?> _opened = [];

    public MapActionsTests()
    {
        SetDefaults();
        TranslationManager.LoadLanguage("en");
    }

    private static MainWindowViewModel CreateViewModel()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), saveSettings: () => ValueTask.FromResult(true));
        return new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings)
            { ToolTip = new ToolTipViewModel() };
    }

    private static TabViewModel Tab(MainWindowViewModel vm) => vm.WindowTabs.ActiveTab.CurrentValue;

    // 55°30' N, 12°15' E
    private static ExifProfile Location()
    {
        var profile = new ExifProfile();
        profile.SetValue(ExifTag.GPSLatitude, [new Rational(55), new Rational(30), new Rational(0)]);
        profile.SetValue(ExifTag.GPSLatitudeRef, "N");
        profile.SetValue(ExifTag.GPSLongitude, [new Rational(12), new Rational(15), new Rational(0)]);
        profile.SetValue(ExifTag.GPSLongitudeRef, "E");
        return profile;
    }

    private ValueTask Open(MainWindowViewModel vm, Func<FileInfo, ExifProfile?> readProfile) =>
        MapActions.OpenAsync(vm, readProfile, exif => _opened.Add(exif.GoogleLink.Value));

    [AvaloniaFact]
    public async Task OpenAsync_PhotoWithLocation_OpensIt_AndMakesTheExifViewModel()
    {
        using var vm = CreateViewModel();
        Tab(vm).Display(BitmapModel("a.jpg"));
        Assert.Null(vm.Exif);

        await Open(vm, _ => Location());

        Assert.Equal([GoogleLink], _opened);
        Assert.NotNull(vm.Exif);
    }

    [AvaloniaFact]
    public async Task OpenAsync_ExifViewModelExists_UsesIt()
    {
        using var vm = CreateViewModel();
        Tab(vm).Display(BitmapModel("a.jpg"));
        var exif = new ExifViewModel();
        vm.Exif = exif;
        ExifViewModel? given = null;

        await MapActions.OpenAsync(vm, _ => Location(), x => given = x);

        Assert.Same(exif, vm.Exif);
        Assert.Same(exif, given);
    }

    [AvaloniaFact]
    public async Task OpenAsync_NoLocation_SaysSo()
    {
        using var vm = CreateViewModel();
        Tab(vm).Display(BitmapModel("a.jpg"));

        await Open(vm, _ => null);

        Assert.Empty(_opened);
        Assert.Equal("This image has no location", vm.ToolTip.ToolTipMessageSource.Value);
    }

    [AvaloniaFact]
    public async Task OpenAsync_AnotherFileShownMeanwhile_DoesNothing()
    {
        using var vm = CreateViewModel();
        Tab(vm).Display(BitmapModel("a.jpg"));
        using var gate = new ManualResetEventSlim();

        var opening = Open(vm, _ =>
        {
            gate.Wait(TimeSpan.FromSeconds(5));
            return Location();
        }).AsTask();
        Tab(vm).Display(BitmapModel("b.jpg"));
        gate.Set();
        await opening;

        AssertNothingDone(vm);
    }

    [AvaloniaFact]
    public async Task OpenAsync_WindowClosedMeanwhile_DoesNothing()
    {
        using var vm = CreateViewModel();
        Tab(vm).Display(BitmapModel("a.jpg"));
        using var gate = new ManualResetEventSlim();

        var opening = Open(vm, _ =>
        {
            gate.Wait(TimeSpan.FromSeconds(5));
            return Location();
        }).AsTask();
        vm.WindowSettings.Dispose();
        gate.Set();
        await opening;

        AssertNothingDone(vm);
    }

    [AvaloniaFact]
    public async Task OpenAsync_NoFile_DoesNothing()
    {
        using var vm = CreateViewModel();
        var reads = 0;

        await Open(vm, _ =>
        {
            reads++;
            return Location();
        });

        Assert.Equal(0, reads);
        AssertNothingDone(vm);
    }

    private void AssertNothingDone(MainWindowViewModel vm)
    {
        Assert.Empty(_opened);
        Assert.Null(vm.ToolTip.ToolTipMessageSource.Value);
        Assert.Null(vm.Exif);
    }
}
