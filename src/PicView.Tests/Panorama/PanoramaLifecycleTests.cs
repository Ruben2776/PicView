using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.CustomControls.Zoom;
using PicView.Avalonia.ImageTransformations;
using PicView.Avalonia.Input;
using PicView.Avalonia.Navigation;
using PicView.Avalonia.Panorama;
using PicView.Avalonia.Views.Components;
using PicView.Avalonia.Views.UC;
using PicView.Core.Keybindings;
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

    private static readonly Keybind Right = new(Key.Right);
    private static readonly Keybind Space = new(Key.Space);

    // The arrows and Space as the default Keymap binds them, with Space also bound to an ordinary Action to show it
    // falls through
    private static readonly Keymap ArrowKeymap = Keymap.FromJson(null, """
        {
          "Right": "Next",
          "Space": "ToggleFullscreen",
          "Contextual": { "Right": "Right", "Space": "PlayPause" }
        }
        """);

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

    [AvaloniaFact]
    public async Task ZoomIn_PanoramaOpen_NarrowsFieldOfView()
    {
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            tab.Display(PanoramaModel("a.jpg"));
            await WaitOpenAsync(tab, viewer);
            var sphere = PanoramaOf(viewer).Viewport;
            sphere.SetVerticalFieldOfView(50);

            await ViewerActions.ZoomIn(vm);

            Assert.True(sphere.VerticalFovDegrees < 50);
            // The flat image under the sphere is hidden, and stays as it was
            Assert.Equal(1, viewer.FindControl<ZoomPanControl>("ZoomPanControl")!.Scale);
        });
    }

    [AvaloniaFact]
    public async Task ZoomIn_ScrollingEnabledPanoramaOpen_NarrowsFieldOfView()
    {
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            // As the scrolling toggle sets it: scrolling shows the flat image at its fitted width, which the sphere is not
            vm.WindowSettings.IsScrollingEnabled.Value = true;
            tab.Display(PanoramaModel("a.jpg"));
            await WaitOpenAsync(tab, viewer);
            Assert.True(vm.Availability.Allows(Actions.ZoomIn));
            var sphere = PanoramaOf(viewer).Viewport;
            sphere.SetVerticalFieldOfView(50);

            await ViewerActions.ZoomIn(vm);

            Assert.True(sphere.VerticalFovDegrees < 50);
            Assert.Equal(1, viewer.FindControl<ZoomPanControl>("ZoomPanControl")!.Scale);
        });
    }

    [AvaloniaFact]
    public async Task ZoomOut_PanoramaOpen_WidensFieldOfView()
    {
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            tab.Display(PanoramaModel("a.jpg"));
            await WaitOpenAsync(tab, viewer);
            var sphere = PanoramaOf(viewer).Viewport;
            sphere.SetVerticalFieldOfView(50);

            await ViewerActions.ZoomOut(vm);

            Assert.True(sphere.VerticalFovDegrees > 50);
            Assert.Equal(1, viewer.FindControl<ZoomPanControl>("ZoomPanControl")!.Scale);
        });
    }

    [AvaloniaFact]
    public async Task ResetZoomAndRotations_SphereOpen_ResetsViewWithoutTurning()
    {
        // The window keeps its shape as the image turns, so the sphere's field of view fits the same shape again
        Settings.WindowProperties.AutoFit = false;
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            // Laid out in the window, as the sphere fits its field of view to its shape when it opens and resets
            window.Width = 800;
            window.Height = 600;
            window.Content = TabViewsHarness.ViewOf(tab);
            tab.Display(PanoramaModel("a.jpg"));
            await WaitOpenAsync(tab, viewer);
            TabViewsHarness.Settle(window);
            var sphere = PanoramaOf(viewer).Viewport;
            Assert.True(sphere.Bounds is { Width: > 0, Height: > 0 });
            // Turned directly, since the turn Actions are disallowed while the sphere is open
            tab.Orientation.TurnRight();
            var turned = tab.Orientation.Current.CurrentValue;
            sphere.SetVerticalFieldOfView(30);

            RotationManager.ResetZoomAndRotations(vm, window);
            TabViewsHarness.Settle(window);

            // The field of view it opens with: the GPano default's 90° across, fitted to the sphere's shape
            var fitted = PanoramaGeometry.ClampVerticalFov(PanoramaGeometry.VerticalFovForHorizontal(
                PanoramaGeometry.DefaultHorizontalFov, sphere.Bounds.Width / sphere.Bounds.Height));
            Assert.Equal(fitted, sphere.VerticalFovDegrees, 6);
            Assert.Equal(turned, tab.Orientation.Current.CurrentValue);
            Assert.True(tab.IsPanoramaOpen.Value);
        });
    }

    [AvaloniaFact]
    public async Task EscWhileOpening_CancelsLoadAndNeverShows()
    {
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            var pending = new TaskCompletionSource<PanoramaTexture?>();
            viewer.LoadOverride = (_, _) => pending.Task;
            tab.Display(PanoramaModel("a.jpg"));
            TabViewsHarness.Settle(window);
            Assert.True(viewer.IsPanoramaActive);

            await window.KeybindRouter.KeyDownAsync(InputDispatch.CancelKeybind, null);
            await window.KeybindRouter.KeyUpAsync(InputDispatch.CancelKeybind.Key);
            var stale = new PanoramaTexture(SKImage.Create(new SKImageInfo(2, 1)), GPano);
            pending.SetResult(stale);
            TabViewsHarness.Settle(window);

            Assert.False(viewer.IsPanoramaActive);
            Assert.False(tab.IsPanoramaOpen.Value);
            Assert.False(PanoramaOf(viewer).IsVisible);
            Assert.Equal(IntPtr.Zero, stale.Image.Handle);
        });
    }

    [AvaloniaFact]
    public async Task RightWhileOpening_ResolvesToNextUntilTheSphereIsUp()
    {
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            var pending = new TaskCompletionSource<PanoramaTexture?>();
            viewer.LoadOverride = (_, _) => pending.Task;
            tab.Display(PanoramaModel("a.jpg"));
            TabViewsHarness.Settle(window);
            var handler = new ContextualActionHandler(window, vm);
            Assert.Equal(InputMode.Panorama, InputModes.StateOf(window).Resolve());

            // Only the flat image is up, so the arrow navigates and Space leaves the drift alone
            var opening = await InputDispatch.DispatchAsync(Right, InputModes.StateOf(window), ArrowKeymap, handler);
            var space = await InputDispatch.DispatchAsync(Space, InputModes.StateOf(window), ArrowKeymap, handler);

            Assert.Equal(KeymapResolution.Action(Actions.Next), opening);
            Assert.Equal(KeymapResolution.Action(Actions.ToggleFullscreen), space);
            Assert.False(PanoramaOf(viewer).Viewport.IsAutoRotating);

            pending.SetResult(new PanoramaTexture(SKImage.Create(new SKImageInfo(2, 1)), GPano));
            await WaitOpenAsync(tab, viewer);

            var open = await InputDispatch.DispatchAsync(Right, InputModes.StateOf(window), ArrowKeymap, handler);

            Assert.Equal(KeymapResolution.None, open);
        });
    }

    [AvaloniaFact]
    public async Task TakesPress_OpeningThenOpen_OnlyOnceTheSphereIsUp()
    {
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            var pending = new TaskCompletionSource<PanoramaTexture?>();
            viewer.LoadOverride = (_, _) => pending.Task;
            tab.Display(PanoramaModel("a.jpg"));
            TabViewsHarness.Settle(window);
            INavigableContent content = viewer;

            // A click on the flat image still navigates while the sphere loads
            Assert.False(content.TakesPress(null!));

            pending.SetResult(new PanoramaTexture(SKImage.Create(new SKImageInfo(2, 1)), GPano));
            await WaitOpenAsync(tab, viewer);

            Assert.True(content.TakesPress(null!));
        });
    }

    [AvaloniaFact]
    public async Task ClosePanoramaByUser_ShownAndDrawn_FreesTexture()
    {
        Settings.WindowProperties.AutoFit = false;
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            var texture = await OpenAndDrawAsync(window, tab, viewer);

            viewer.ClosePanoramaByUser();
            TabViewsHarness.Settle(window);

            // The draw operation the last frame kept lets go once the compositor replaces it with an empty one
            await WaitFreedAsync(window, texture);
            Assert.False(tab.IsPanoramaOpen.Value);
        });
    }

    [AvaloniaFact]
    public async Task CloseTab_ShownAndDrawn_FreesTexture()
    {
        Settings.WindowProperties.AutoFit = false;
        await WithViewerAsync(async (window, vm, tab, viewer) =>
        {
            var other = vm.WindowTabs.CreateTab();
            vm.WindowTabs.SelectTab(tab);
            TabViewsHarness.Settle(window);
            var texture = await OpenAndDrawAsync(window, tab, viewer);

            vm.WindowTabs.CloseTab(tab);
            // As the window does, the closed tab's view leaves the window
            window.Content = TabViewsHarness.ViewOf(other);
            TabViewsHarness.Settle(window);

            await WaitFreedAsync(window, texture);
        });
    }

    // Opens the sphere of a texture the test keeps a handle to, and draws a frame of it, so a draw operation holds it
    private static async Task<PanoramaTexture> OpenAndDrawAsync(TestMainWindow window, TabViewModel tab,
        ImageViewer viewer)
    {
        window.Width = 200;
        window.Height = 100;
        window.Content = TabViewsHarness.ViewOf(tab);
        var texture = new PanoramaTexture(SKImage.Create(new SKImageInfo(2, 1)), GPano);
        viewer.LoadOverride = (_, _) => Task.FromResult<PanoramaTexture?>(texture);
        tab.Display(PanoramaModel("a.jpg"));
        await WaitOpenAsync(tab, viewer);
        TabViewsHarness.Settle(window);
        RenderFrame(window);
        Assert.NotEqual(IntPtr.Zero, texture.Image.Handle);
        return texture;
    }

    private static Task WaitFreedAsync(TestMainWindow window, PanoramaTexture texture) =>
        TabViewsHarness.WaitUntilAsync(() =>
        {
            RenderFrame(window);
            return texture.Image.Handle == IntPtr.Zero;
        });

    private static void RenderFrame(TestMainWindow window)
    {
        using var frame = window.CaptureRenderedFrame();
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
