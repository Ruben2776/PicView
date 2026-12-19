using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.CustomControls.Zoom;
using PicView.Avalonia.Input;
using PicView.Avalonia.Navigation;
using PicView.Avalonia.Panorama;
using PicView.Avalonia.Views.Components;
using PicView.Avalonia.Views.UC;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Panorama;
using PicView.Core.ViewModels;
using PicView.Tests.UI;
using PicView.Tests.WindowBehavior;
using SkiaSharp;

namespace PicView.Tests.Panorama;

/// <summary>
/// The sphere follows the shown image, the active tab and the tab's view: it closes when any of them leaves it, and a
/// GPano panorama opens by itself again on the way back.
/// </summary>
[Collection("Sequential")]
public class PanoramaLifecycleTests
{
    private static readonly PanoramaInfo GPano = new()
    {
        Source = PanoramaSource.XmpMetadata,
        Width = 2,
        Height = 1,
        FullWidth = 2,
        FullHeight = 1
    };

    public PanoramaLifecycleTests()
    {
        SetDefaults();
        TranslationManager.Init();
        // AutoFit fits against the screen, which a test window has, so each new image gets its NewImage Fit
        Settings.WindowProperties.AutoFit = true;
    }

    [AvaloniaFact]
    public async Task SwitchTab_LeavesOpenPanorama_ClosesIt()
    {
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            var other = OtherTab(window, vm, tab);
            tab.Display(PanoramaModel("a.jpg"));
            await WaitOpenAsync(tab, viewer);

            vm.WindowTabs.SelectTab(other);
            TabViewsHarness.Settle(window);

            Assert.False(tab.IsPanoramaOpen.Value);
            Assert.False(PanoramaOf(viewer).IsVisible);
        });
    }

    [AvaloniaFact]
    public async Task SwitchBack_GPanoTab_ReopensIt()
    {
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            var other = OtherTab(window, vm, tab);
            tab.Display(PanoramaModel("a.jpg"));
            await WaitOpenAsync(tab, viewer);
            vm.WindowTabs.SelectTab(other);
            TabViewsHarness.Settle(window);
            Assert.False(tab.IsPanoramaOpen.Value);

            vm.WindowTabs.SelectTab(tab);
            TabViewsHarness.Settle(window);

            await WaitOpenAsync(tab, viewer);
        });
    }

    [AvaloniaFact]
    public async Task SideBySideOn_OpenPanorama_ClosesIt()
    {
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            tab.Display(PanoramaModel("a.jpg"));
            await WaitOpenAsync(tab, viewer);

            vm.WindowSettings.IsSideBySide.Value = true;
            TabViewsHarness.Settle(window);

            Assert.True(tab.IsShowingPair.CurrentValue);
            Assert.False(tab.IsPanoramaOpen.Value);
            Assert.False(PanoramaOf(viewer).IsVisible);
        });
    }

    [AvaloniaFact]
    public async Task CloseImage_OpenPanorama_ClosesIt()
    {
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            tab.Display(PanoramaModel("a.jpg"));
            await WaitOpenAsync(tab, viewer);

            await tab.CloseImageAsync();
            await TabViewsHarness.WaitUntilAsync(() => !tab.IsPanoramaOpen.Value);
            TabViewsHarness.Settle(window);

            Assert.Equal(TabViewKind.StartUpMenu, tab.ViewKind.Value);
            Assert.False(PanoramaOf(viewer).IsVisible);
        });
    }

    [AvaloniaFact]
    public async Task StartCrop_WhileOpening_NeverShowsSphere()
    {
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            var pending = new TaskCompletionSource<PanoramaTexture?>();
            viewer.LoadOverride = (_, _) => pending.Task;
            tab.Display(PanoramaModel("a.jpg"));
            TabViewsHarness.Settle(window);
            Assert.True(viewer.IsPanoramaActive);
            Assert.True(tab.IsPanoramaOpen.Value);

            tab.Crop = new CropViewModel(tab.Zoom, 2, 2);
            TabViewsHarness.Settle(window);
            var stale = new PanoramaTexture(SKImage.Create(new SKImageInfo(2, 1)), GPano);
            pending.SetResult(stale);
            TabViewsHarness.Settle(window);

            Assert.False(tab.IsPanoramaOpen.Value);
            Assert.False(viewer.IsPanoramaActive);
            Assert.False(PanoramaOf(viewer).IsVisible);
            Assert.Equal(IntPtr.Zero, stale.Image.Handle);

            // The way back loads from the shown bitmap again
            viewer.LoadOverride = null;
            tab.Crop = null;
            TabViewsHarness.Settle(window);

            await WaitOpenAsync(tab, viewer);
        });
    }

    [AvaloniaFact]
    public async Task FollowFit_NewImageWhileSphereOpen_ResetsFlatZoom()
    {
        Settings.UIProperties.AutoRecognizePanorama = false;
        Settings.Zoom.ResetZoomOnChange = false;
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            tab.Display(PanoramaModel("a.jpg"));
            TabViewsHarness.Settle(window);
            ((IZoomScrollTarget)viewer).ZoomAt(zoomIn: true, new Point(1, 1));
            var control = viewer.FindControl<ZoomPanControl>("ZoomPanControl")!;
            Assert.True(control.Scale > 1);
            await viewer.TogglePanoramaAsync();
            await WaitOpenAsync(tab, viewer);
            Assert.False(control.IsEnabled);

            Settings.Zoom.ResetZoomOnChange = true;
            tab.Display(TabViewsHarness.BitmapModel("b.jpg"));
            TabViewsHarness.Settle(window);

            Assert.Equal(1, control.Scale);
            Assert.False(tab.IsPanoramaOpen.Value);
            Assert.True(control.IsEnabled);
        });
    }

    private static Task WithViewerAsync(
        Func<TestMainWindow, MainWindowViewModel, TabViewModel, ImageViewer, Task> test) =>
        TabViewsHarness.WithWindowAsync(async (window, vm, tab) =>
        {
            _ = new NavigationSubscriptions(window, vm);
            using var following = window.WindowFitter.Follow();
            tab.SetLoading();
            var viewer = (ImageViewer)TabViewsHarness.ViewerOf(tab)!;
            TabViewsHarness.Settle(window);
            await test(window, vm, tab, viewer);
        });

    // A second tab showing a flat image, with the first tab active again
    private static TabViewModel OtherTab(TestMainWindow window, MainWindowViewModel vm, TabViewModel tab)
    {
        var other = vm.WindowTabs.CreateTab();
        other.SetLoading();
        other.Display(TabViewsHarness.BitmapModel("b.jpg"));
        vm.WindowTabs.SelectTab(tab);
        TabViewsHarness.Settle(window);
        return other;
    }

    private static ImageModel PanoramaModel(string name)
    {
        var model = TabViewsHarness.BitmapModel(name);
        model.Panorama = GPano;
        return model;
    }

    private static PanoramaView PanoramaOf(ImageViewer viewer) => viewer.FindControl<PanoramaView>("Panorama")!;

    // Open, not only opening: the sphere is up
    private static async Task WaitOpenAsync(TabViewModel tab, ImageViewer viewer)
    {
        await TabViewsHarness.WaitUntilAsync(() => PanoramaOf(viewer).IsVisible);
        Dispatcher.UIThread.RunJobs();
        Assert.True(tab.IsPanoramaOpen.Value);
        Assert.True(viewer.IsPanoramaActive);
    }
}
