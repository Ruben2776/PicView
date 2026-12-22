using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Input;
using PicView.Avalonia.Panorama;
using PicView.Avalonia.Views.Gallery;
using PicView.Avalonia.Views.UC;
using PicView.Avalonia.Views.UC.Buttons;
using PicView.Core.Localization;
using PicView.Core.Panorama;
using PicView.Core.ViewModels;
using PicView.Tests.WindowBehavior;
using static PicView.Tests.UI.TabViewsHarness;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;
using HoverBar = PicView.Avalonia.Views.Components.HoverBar;
using ImageViewer = PicView.Avalonia.Views.Components.ImageViewer;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;
using ZoomPreviewer = PicView.Avalonia.Views.Components.ZoomPreviewer;

namespace PicView.Tests.UI;

[Collection("Sequential")]
public class NavigableViewTests
{
    public NavigableViewTests()
    {
        SetDefaults();
        TranslationManager.Init();
    }

    [AvaloniaFact]
    public void SetLoading_ShowsANavigableViewHoldingTheImageViewer()
        => WithWindow((_, _, tab) =>
        {
            tab.SetLoading();

            var nav = Assert.IsType<NavigableView>(ViewOf(tab));
            var viewer = Assert.IsType<ImageViewer>(ViewerOf(tab));
            Assert.Same(viewer, nav.Viewer);
            Assert.Same(tab, nav.DataContext);
        });

    [AvaloniaFact]
    public void ImageViewer_HasNoGalleryArrowsOrHoverBar()
        => WithWindow((_, _, tab) =>
        {
            tab.SetLoading();

            var viewer = Assert.IsType<ImageViewer>(ViewerOf(tab));
            Assert.Null(viewer.FindControl<GalleryView>("GalleryView"));
            Assert.Null(viewer.FindControl<ClickArrowLeft>("ClickArrowLeft"));
            Assert.Null(viewer.FindControl<ClickArrowRight>("ClickArrowRight"));
            Assert.Null(viewer.FindControl<HoverBar>("HoverBar"));
            Assert.Null(viewer.FindControl<GalleryShortcut>("GalleryShortcut"));
        });

    [AvaloniaFact]
    public void ImageViewer_HasNoComparisonControls()
        => WithWindow((window, _, tab) =>
        {
            tab.Display(BitmapModel("a.jpg"));
            Settle(window);

            var viewer = Assert.IsType<ImageViewer>(ViewerOf(tab));
            foreach (var name in new[] { "CompareImage", "CompareBar", "SplitOverlay", "SyncedSideBySideGrid", "AlignMarkersCanvas" })
            {
                Assert.Null(viewer.FindControl<Control>(name));
            }
        });

    [AvaloniaFact]
    public void ImageViewer_HasNoDockedBar()
        => WithWindow((window, _, tab) =>
        {
            var (nav, viewer) = ShowIn(window, tab);

            Assert.Empty(nav.BarHost.Children);
            Assert.Null(((INavigableContent)viewer).DockedBar);
        });

    [AvaloniaFact]
    public void Crop_SetAndCleared_ReplacesThenShowsTheSameNavigableView()
        => WithWindow((_, _, tab) =>
        {
            tab.Display(BitmapModel("a.jpg"));
            var nav = Assert.IsType<NavigableView>(ViewOf(tab));
            var gallery = nav.GalleryView;

            tab.Crop = new CropViewModel(tab.Zoom, 2, 2);
            Assert.IsType<CropControl>(ViewOf(tab));

            tab.Crop = null;
            Assert.Same(nav, ViewOf(tab));
            Assert.Same(gallery, nav.GalleryView);
        });

    [AvaloniaFact]
    public void ZoomIn_ThroughTheNavigableView_ZoomsTheViewer()
        => WithWindow((window, _, tab) =>
        {
            tab.Display(BitmapModel("a.jpg"));
            var nav = Assert.IsType<NavigableView>(ViewOf(tab));
            var viewer = Assert.IsType<ImageViewer>(ViewerOf(tab));
            Settle(window);

            ((IZoomScrollTarget)nav).ZoomIn();

            Assert.True(viewer.ZoomPanControl.Scale > 1);
        });

    [AvaloniaFact]
    public void Wheel_OverTheHoverBar_ZoomsTheViewer()
        => WithWheelZoom((nav, viewer) =>
        {
            Assert.True(WheelUpOver(nav.HoverBar));

            Assert.True(viewer.ZoomPanControl.Scale > 1);
        });

    [AvaloniaFact]
    public void Wheel_OverAClickArrow_ZoomsTheViewer()
        => WithWheelZoom((nav, viewer) =>
        {
            Assert.True(WheelUpOver(nav.ClickArrowRight));

            Assert.True(viewer.ZoomPanControl.Scale > 1);
        });

    [AvaloniaFact]
    public void Wheel_OverTheGallery_LeavesTheViewer()
        => WithWheelZoom((nav, viewer) =>
        {
            WheelUpOver(nav.GalleryView);

            Assert.Equal(1, viewer.ZoomPanControl.Scale);
        });

    [AvaloniaFact]
    public void Magnify_OverTheHoverBar_ZoomsTheViewer()
        => WithWindow((window, _, tab) =>
        {
            var (nav, viewer) = ShowIn(window, tab);

            nav.HoverBar.RaiseEvent(new PointerDeltaEventArgs(InputElement.PointerTouchPadGestureMagnifyEvent,
                nav.HoverBar, new Pointer(0, PointerType.Touch, true), window, default,
                (ulong)Environment.TickCount64, new PointerPointProperties(), KeyModifiers.None, new Vector(0, 1)));
            Dispatcher.UIThread.RunJobs();

            Assert.True(viewer.ZoomPanControl.Scale > 1);
        });

    [AvaloniaFact]
    public void ZoomPreview_WhereTheHoverBarIs_TakesThePress()
        => WithWindow((window, _, tab) =>
        {
            var (nav, viewer) = ShowIn(window, tab);
            var preview = viewer.FindControl<ZoomPreviewer>("ZoomPreview")!;
            preview.IsVisible = true;
            Settle(window);

            var shared = BoundsIn(nav, preview).Intersect(BoundsIn(nav, nav.HoverBar));
            Assert.True(shared is { Width: > 0, Height: > 0 });
            // Hit testing reads the rendered scene, so the shown preview is rendered first
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var hit = nav.InputHitTest(shared.Center) as Visual;
            Assert.NotNull(hit?.FindAncestorOfType<ZoomPreviewer>(includeSelf: true));
        });

    [AvaloniaFact]
    public void HoverBar_FollowsWhetherTheGalleryShortcutShows()
        => WithWindow((window, _, tab) =>
        {
            var (nav, _) = ShowIn(window, tab);
            Assert.True(nav.GalleryShortcut.IsVisible);
            Assert.Equal(nav.GalleryShortcut.InnerButton.Height, nav.HoverBar.ShortcutBelow);

            tab.ParentWindowContext.WindowSettings.ShowBottomBar.Value = true;
            Settle(window);
            Assert.False(nav.GalleryShortcut.IsVisible);
            Assert.Equal(0, nav.HoverBar.ShortcutBelow);
        });

    [AvaloniaFact]
    public void HoverBar_WhereTheGalleryShortcutOverlapsIt_TakesThePress()
        => WithWindow((window, _, tab) =>
        {
            var (nav, _) = ShowIn(window, tab);
            nav.HoverBar.SetShortcutBelow(nav.GalleryShortcut.InnerButton.Height);
            nav.HoverBar.ApplyDetectionArea(isDockedGalleryShown: true);
            Settle(window);

            var shared = BoundsIn(nav, nav.GalleryShortcut).Intersect(BoundsIn(nav, nav.HoverBar.BottomBorder));
            Assert.True(shared is { Width: > 0, Height: > 0 });
            // Hit testing reads the rendered scene, so the moved bar is rendered first
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var hit = nav.InputHitTest(shared.Center) as Visual;
            Assert.NotNull(hit?.FindAncestorOfType<HoverBar>(includeSelf: true));

            // The bar's room around it has no background, so the shortcut's button below it still takes the press
            var button = BoundsIn(nav, nav.GalleryShortcut.InnerButton);
            Assert.True(button.Intersects(BoundsIn(nav, nav.HoverBar)));
            var buttonHit = nav.InputHitTest(button.Center) as Visual;
            Assert.NotNull(buttonHit?.FindAncestorOfType<GalleryShortcut>(includeSelf: true));
        });

    [AvaloniaFact]
    public async Task Wheel_GalleryExpandedOverPanorama_DoesNotZoomSphere()
    {
        await WithSphereAsync((window, vm, tab, nav, viewer, sphere) =>
        {
            var fieldOfView = sphere.VerticalFovDegrees;
            tab.Gallery.IsGalleryExpanded.Value = true;
            Settle(window);
            Assert.True(tab.IsPanoramaOpen.Value);
            Assert.Equal(InputMode.Gallery, InputModes.StateOf(window).Resolve());

            // Handled by the Keybinds in the gallery's mode, which leaves zooming out
            Assert.True(WheelUpOver(nav.ContentPanel));

            Assert.Equal(fieldOfView, sphere.VerticalFovDegrees);
            Assert.Equal(1, viewer.ZoomPanControl.Scale);
        });
    }

    [AvaloniaFact]
    public async Task Wheel_DialogOverPanorama_DoesNotZoomSphere()
    {
        await WithSphereAsync((window, vm, tab, nav, viewer, sphere) =>
        {
            var fieldOfView = sphere.VerticalFovDegrees;
            vm.TopTitlebarViewModel.OpenMenu();
            Settle(window);
            Assert.True(tab.IsPanoramaOpen.Value);
            Assert.Equal(InputMode.Dialog, InputModes.StateOf(window).Resolve());

            Assert.False(WheelUpOver(sphere));

            Assert.Equal(fieldOfView, sphere.VerticalFovDegrees);
        });
    }

    [AvaloniaFact]
    public async Task Wheel_OverOpenPanorama_ZoomsSphere()
    {
        await WithSphereAsync((window, vm, tab, nav, viewer, sphere) =>
        {
            var fieldOfView = sphere.VerticalFovDegrees;
            Assert.Equal(InputMode.Panorama, InputModes.StateOf(window).Resolve());

            Assert.True(WheelUpOver(sphere));

            Assert.True(sphere.VerticalFovDegrees < fieldOfView);
            // ZoomPanControl ignores IsEnabled, so the hidden flat image must not zoom with it
            Assert.Equal(1, viewer.ZoomPanControl.Scale);
        });
    }

    [AvaloniaTheory]
    // A precision touchpad or a high-resolution wheel sends a fraction of a notch at a time, and a mouse notch is one
    [InlineData(0.1)]
    [InlineData(1.0)]
    [InlineData(-1.0)]
    [InlineData(-0.25)]
    public async Task Wheel_OverOpenPanorama_ZoomsByTheWheelDelta(double delta)
    {
        await WithSphereAsync((window, vm, tab, nav, viewer, sphere) =>
        {
            Assert.True(WheelOver(sphere, delta));

            // 50° is where WithSphereAsync leaves the sphere; one notch multiplies it by 0.85
            Assert.Equal(50 * Math.Pow(0.85, delta), sphere.VerticalFovDegrees, 9);
            Assert.Equal(1, viewer.ZoomPanControl.Scale);
        });
    }

    [AvaloniaTheory]
    [InlineData(0.1)]
    [InlineData(-0.1)]
    public async Task Magnify_OverOpenPanorama_ZoomsByTheMagnification(double magnification)
    {
        await WithSphereAsync((window, vm, tab, nav, viewer, sphere) =>
        {
            nav.HoverBar.RaiseEvent(new PointerDeltaEventArgs(InputElement.PointerTouchPadGestureMagnifyEvent,
                nav.HoverBar, new Pointer(0, PointerType.Touch, true), window, default,
                (ulong)Environment.TickCount64, new PointerPointProperties(), KeyModifiers.None,
                new Vector(magnification, magnification)));
            Dispatcher.UIThread.RunJobs();

            // Fingers spread a tenth further apart show a tenth more: the view is that much narrower
            Assert.Equal(50 / (1 + magnification), sphere.VerticalFovDegrees, 9);
            Assert.Equal(1, viewer.ZoomPanControl.Scale);
        });
    }

    // An image shaped like a panorama, opened as a sphere by the user, with wheel up bound to zoom in as in
    // WithWheelZoom
    private static Task WithSphereAsync(
        Action<TestMainWindow, MainWindowViewModel, TabViewModel, NavigableView, ImageViewer, PanoramaControl> test)
        => WithWindowAsync(async (window, vm, tab) =>
        {
            var previous = Keymaps.Current;
            Keymaps.Replace(Keymap.Empty.Assign(new Keybind(PicView.Avalonia.Input.MouseButton.WheelUp), "ZoomIn"));
            try
            {
                var (nav, viewer) = ShowIn(window, tab);
                tab.Model.Panorama = new PanoramaInfo
                {
                    Source = PanoramaSource.AspectRatio, Width = 2, Height = 1, FullWidth = 2, FullHeight = 1
                };
                var view = viewer.FindControl<PanoramaView>("Panorama")!;
                await viewer.TogglePanoramaAsync();
                await WaitUntilAsync(() => view.IsVisible);
                Settle(window);
                Assert.True(tab.IsPanoramaOpen.Value);
                // Not at a limit, so a zoom either way would show
                view.Viewport.SetVerticalFieldOfView(50);

                test(window, vm, tab, nav, viewer, view.Viewport);
            }
            finally
            {
                Keymaps.Replace(previous);
            }
        });

    // The window hosts the tab's view, so the view is in a Main Window that shows the active tab
    private static (NavigableView Nav, ImageViewer Viewer) ShowIn(TestMainWindow window, TabViewModel tab)
    {
        // The hover bar shows, which it does while the bottom bar is hidden, and takes the pointer, as with its fade
        // buttons on
        tab.ParentWindowContext.WindowSettings.ShowBottomBar.Value = false;
        tab.ParentWindowContext.WindowSettings.ShowHoverBar.Value = true;
        tab.ParentWindowContext.AppSettings.Activate().ShowFadeButtons.Value = true;
        tab.Display(BitmapModel("a.jpg"));
        var nav = Assert.IsType<NavigableView>(ViewOf(tab));
        window.Width = 800;
        window.Height = 600;
        window.Content = nav;
        Settle(window);
        return (nav, Assert.IsType<ImageViewer>(ViewerOf(tab)));
    }

    private static Rect BoundsIn(Visual root, Control control) =>
        new(control.TranslatePoint(default, root)!.Value, control.Bounds.Size);

    // Wheel up zooms in, as Ctrl+wheel does by default
    private static void WithWheelZoom(Action<NavigableView, ImageViewer> test)
        => WithWindow((window, _, tab) =>
        {
            var previous = Keymaps.Current;
            Keymaps.Replace(Keymap.Empty.Assign(new Keybind(PicView.Avalonia.Input.MouseButton.WheelUp), "ZoomIn"));
            try
            {
                var (nav, viewer) = ShowIn(window, tab);

                test(nav, viewer);
            }
            finally
            {
                Keymaps.Replace(previous);
            }
        });

    // Raised on the control, so it routes through its ancestors as a wheel over it does. Returns whether it was used
    private static bool WheelUpOver(Control control) => WheelOver(control, 1);

    private static bool WheelOver(Control control, double deltaY)
    {
        var e = new PointerWheelEventArgs(control, new Pointer(0, PointerType.Mouse, true),
            (Visual)TopLevel.GetTopLevel(control)!, default, (ulong)Environment.TickCount64,
            new PointerPointProperties(), KeyModifiers.None, new Vector(0, deltaY));
        control.RaiseEvent(e);
        Dispatcher.UIThread.RunJobs();
        return e.Handled;
    }
}
