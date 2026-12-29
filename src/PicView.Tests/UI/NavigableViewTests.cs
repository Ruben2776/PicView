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
using PicView.Core.Gallery;
using PicView.Core.Localization;
using PicView.Core.Panorama;
using PicView.Core.ViewModels;
using PicView.Tests.WindowBehavior;
using static PicView.Tests.UI.TabViewsHarness;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;
using HoverBar = PicView.Avalonia.Views.Components.HoverBar;
using ImageViewer = PicView.Avalonia.Views.Components.ImageViewer;
using MainView = PicView.Avalonia.Views.Main.MainView;
using MouseButton = PicView.Avalonia.Input.MouseButton;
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

    [AvaloniaTheory]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(0.25)]
    public void Wheel_HorizontalDelta_PansWithoutZooming(double deltaX)
        => WithWheelZoom((nav, viewer) =>
        {
            var zoom = viewer.ZoomPanControl;
            zoom.SetScaleImmediate(2);
            var x = zoom.TranslateX;
            var y = zoom.TranslateY;

            Assert.True(WheelOver(nav.ContentPanel, 0, deltaX));

            Assert.Equal(2, zoom.Scale);
            Assert.Equal(x + deltaX * 50, zoom.TranslateX);
            Assert.Equal(y, zoom.TranslateY);
        });

    [AvaloniaFact]
    public void Wheel_HorizontalDelta_LeavesAnUnzoomedImageToTheScrollViewer()
        => WithWheelZoom((nav, viewer) =>
        {
            Assert.False(WheelOver(nav.ContentPanel, 0, 1));
            Assert.Equal(1, viewer.ZoomPanControl.Scale);
        });

    [AvaloniaFact]
    public void Wheel_HorizontalDelta_DoesNotPanThroughAMenu()
        => WithWindow((window, vm, tab) =>
        {
            var (nav, viewer) = ShowIn(window, tab);
            vm.TopTitlebarViewModel.OpenMenu();
            Settle(window);
            Assert.Equal(InputMode.Dialog, InputModes.StateOf(window).Resolve());
            viewer.ZoomPanControl.SetScaleImmediate(2);
            var x = viewer.ZoomPanControl.TranslateX;

            Assert.False(WheelOver(nav.ContentPanel, 0, 1));
            Assert.Equal(x, viewer.ZoomPanControl.TranslateX);
        });

    [AvaloniaFact]
    public void Wheel_DiagonalDelta_StillUsesTheVerticalBinding()
        => WithWheelZoom((nav, viewer) =>
        {
            Assert.True(WheelOver(nav.ContentPanel, 1, 0.25));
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
    public void AutoHideDockedGallery_LargeThumbnails_LeaveTheDesiredSizeOfASmallImageAlone()
        => WithWindow((window, vm, tab) =>
        {
            tab.Gallery.Initialize(vm.GallerySettings);
            vm.GallerySettings.AutoHideDockedGallery.Value = true;
            vm.WindowSettings.Gallery.DockedGalleryItemSize.Value = GalleryDefaults.MaxDockedGalleryItemHeight;
            vm.ImageWidth.Value = vm.ScrollViewerWidth.Value = 480;
            vm.ImageHeight.Value = vm.ScrollViewerHeight.Value = 210;
            var (nav, _) = ShowIn(window, tab);
            nav.Measure(Size.Infinity);
            var before = nav.DesiredSize;
            Assert.Equal(210, before.Height);

            tab.Gallery.Switcher.Start(docked: true);
            Settle(window);

            nav.Measure(Size.Infinity);
            Assert.Equal(before, nav.DesiredSize);
            Assert.Equal(nav.Bounds.Size, nav.Slot.Bounds.Size);
        });

    [AvaloniaFact]
    public void AutoHideDockedGallery_HiddenInterface_TopStripCanBeReachedPastTheTitleButtons()
        => WithWindow((window, vm, tab) =>
        {
            Settings.Animation!.DisableFadeAnimation = true;
            vm.WindowSettings.ShowInterface.Value = false;
            vm.WindowSettings.Gallery.DockPosition.Value = GalleryDockPosition.Top;
            vm.GallerySettings.AutoHideDockedGallery.Value = true;
            tab.Gallery.Initialize(vm.GallerySettings);
            tab.Gallery.Switcher.Start(docked: true);
            tab.Display(BitmapModel("a.jpg"));
            window.Width = 800;
            window.Height = 600;
            var main = new MainView();
            window.Content = main;
            Settle(window);
            var nav = Assert.IsType<NavigableView>(ViewOf(tab));
            var strip = BoundsIn(window, nav.GalleryView);
            Assert.True(strip.Height > 0);

            window.MouseMove(strip.Center);
            Settle(window);
            Assert.Equal(1, nav.GalleryView.Opacity);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var hit = window.InputHitTest(strip.Center) as Visual;
            Assert.Same(nav.GalleryView, hit?.FindAncestorOfType<GalleryView>(includeSelf: true));
            Assert.True(BoundsIn(window, main.AltButtonsPanel).Top >= strip.Bottom);
        });

    [AvaloniaFact]
    public void AutoHideDockedGallery_Bottom_KeepsTheHoverBarAndShortcutAboveTheStrip()
        => WithWindow((window, vm, tab) =>
        {
            // The hover bar starts tracking the pointer when the main window has its view model.
            window.ViewModel = vm;
            Settings.Animation!.DisableFadeAnimation = true;
            tab.Gallery.Initialize(vm.GallerySettings);
            vm.GallerySettings.AutoHideDockedGallery.Value = true;
            tab.Gallery.Switcher.Start(docked: true);
            var (nav, _) = ShowIn(window, tab);
            nav.HoverBar.ApplyDetectionArea(isDockedGalleryShown: true);
            Settle(window);
            var strip = BoundsIn(nav, nav.GalleryView);
            var shortcut = BoundsIn(nav, nav.GalleryShortcut.InnerButton);
            var bar = BoundsIn(nav, nav.HoverBar.BottomBorder);

            Assert.Equal(nav.Bounds.Height, nav.Slot.Bounds.Height);
            Assert.Equal(strip.Top, shortcut.Bottom, precision: 1);
            Assert.True(bar.Bottom < shortcut.Top);
            Assert.Equal(0, nav.GalleryView.Opacity);
            Assert.False(nav.GalleryView.IsHitTestVisible);

            window.MouseMove(strip.Center);
            Settle(window);
            Assert.Equal(1, nav.GalleryView.Opacity);
            Assert.True(nav.GalleryView.IsHitTestVisible);
            window.MouseMove(shortcut.Center);
            Settle(window);
            Assert.Equal(1, nav.GalleryShortcut.Opacity);
            window.MouseMove(bar.Center);
            Settle(window);
            Assert.Equal(1, nav.GalleryView.Opacity);
            Assert.Equal(1, nav.HoverBar.Opacity);
            window.MouseMove(new Point(200, 30));
            Settle(window);
            Assert.Equal(0, nav.GalleryView.Opacity);
            Assert.False(nav.GalleryView.IsHitTestVisible);
            Assert.Equal(GalleryMode.Docked, tab.Gallery.ShownMode.Value);
        });

    [AvaloniaFact]
    public void AutoHideDockedGallery_DraggedOutOfTheStrip_FadesOnceLetGo()
        => WithDraggableAutoHiddenStrip((window, nav, inStrip) =>
        {
            var outside = new Point(inStrip.X - 30, window.Height + 50);

            window.MouseDown(inStrip, global::Avalonia.Input.MouseButton.Left);
            window.MouseMove(inStrip + new Vector(-30, 0), RawInputModifiers.LeftMouseButton);
            window.MouseMove(outside, RawInputModifiers.LeftMouseButton);
            Settle(window);
            Assert.False(nav.GalleryLayout.IsPointerOver);
            Assert.Equal(1, nav.GalleryView.Opacity);
            Assert.True(nav.GalleryView.IsHitTestVisible);

            window.MouseUp(outside, global::Avalonia.Input.MouseButton.Left);
            Settle(window);
            Assert.Equal(0, nav.GalleryView.Opacity);
            Assert.False(nav.GalleryView.IsHitTestVisible);

            window.MouseMove(inStrip);
            Settle(window);
            Assert.Equal(1, nav.GalleryView.Opacity);
            Assert.True(nav.GalleryView.IsHitTestVisible);
        });

    // The pointer has left the strip by the move that starts the drag
    [AvaloniaFact]
    public void AutoHideDockedGallery_FlickedOutOfTheStrip_StaysShown()
        => WithDraggableAutoHiddenStrip((window, nav, inStrip) =>
        {
            var outside = new Point(inStrip.X - 30, window.Height + 50);

            window.MouseDown(inStrip, global::Avalonia.Input.MouseButton.Left);
            window.MouseMove(outside, RawInputModifiers.LeftMouseButton);
            Settle(window);

            Assert.Equal(1, nav.GalleryView.Opacity);
            Assert.True(nav.GalleryView.IsHitTestVisible);
        });

    [AvaloniaFact]
    public void AutoHideDockedGallery_LetGoOverTheStrip_StaysShown()
        => WithDraggableAutoHiddenStrip((window, nav, inStrip) =>
        {
            var letGo = inStrip + new Vector(-30, 0);

            window.MouseDown(inStrip, global::Avalonia.Input.MouseButton.Left);
            window.MouseMove(letGo, RawInputModifiers.LeftMouseButton);
            window.MouseUp(letGo, global::Avalonia.Input.MouseButton.Left);
            Settle(window);
            Assert.Equal(1, nav.GalleryView.Opacity);
            Assert.True(nav.GalleryView.IsHitTestVisible);

            window.MouseMove(new Point(200, 30));
            Settle(window);
            Assert.Equal(0, nav.GalleryView.Opacity);
            Assert.False(nav.GalleryView.IsHitTestVisible);
        });

    // The keyboard can close the tab while the mouse still holds its strip
    [AvaloniaFact]
    public void AutoHideDockedGallery_LetGoAfterTheTabWasClosed_DoesNotThrow()
        => WithDraggableAutoHiddenStrip((window, nav, inStrip) =>
        {
            var letGo = inStrip + new Vector(-30, 0);
            var tab = Assert.IsType<TabViewModel>(nav.DataContext);
            var tabs = tab.ParentWindowContext.WindowTabs;
            window.MouseDown(inStrip, global::Avalonia.Input.MouseButton.Left);
            window.MouseMove(letGo, RawInputModifiers.LeftMouseButton);

            // The last tab can't be closed
            tabs.CreateTab();
            tabs.CloseTab(tab);
            window.Content = null;
            Settle(window);
            Assert.DoesNotContain(tab, tabs.Tabs.Value);

            Assert.Null(Record.Exception(() => window.MouseUp(letGo, global::Avalonia.Input.MouseButton.Left)));
        });

    [AvaloniaTheory]
    [InlineData(GalleryDockPosition.Bottom)]
    [InlineData(GalleryDockPosition.Top)]
    [InlineData(GalleryDockPosition.Left)]
    [InlineData(GalleryDockPosition.Right)]
    public void AutoHideDockedGallery_WithoutFadeButtons_UsesTheDockEdgeAndGivesBackTheViewer(GalleryDockPosition edge)
        => WithWindow((window, vm, tab) =>
        {
            Settings.Animation!.DisableFadeAnimation = true;
            tab.Gallery.Initialize(vm.GallerySettings);
            vm.WindowSettings.Gallery.DockPosition.Value = edge;
            var (nav, _) = ShowIn(window, tab);
            vm.WindowSettings.ShowBottomBar.Value = true;
            vm.AppSettings.Activate().ShowFadeButtons.Value = false;
            tab.Gallery.Switcher.Start(docked: true);
            Settle(window);
            var docked = nav.Slot.Bounds.Size;
            var strip = BoundsIn(nav, nav.GalleryView);
            Assert.NotEqual(nav.Bounds.Size, docked);
            Assert.Equal(1, nav.GalleryView.Opacity);

            vm.GallerySettings.AutoHideDockedGallery.Value = true;
            Settle(window);
            Assert.Equal(nav.Bounds.Size, nav.Slot.Bounds.Size);
            Assert.Equal(strip, BoundsIn(nav, nav.GalleryView));
            Assert.Equal(0, nav.GalleryView.Opacity);
            Assert.False(nav.GalleryView.IsHitTestVisible);
            Point AtDepth(double depth) => edge switch
            {
                GalleryDockPosition.Top => new Point(250, depth),
                GalleryDockPosition.Bottom => new Point(250, nav.Bounds.Height - depth),
                GalleryDockPosition.Left => new Point(depth, 150),
                _ => new Point(nav.Bounds.Width - depth, 150)
            };
            window.MouseMove(AtDepth(159));
            Settle(window);
            Assert.Equal(1, nav.GalleryView.Opacity);
            Assert.True(nav.GalleryView.IsHitTestVisible);
            window.MouseMove(AtDepth(161));
            Settle(window);
            Assert.Equal(0, nav.GalleryView.Opacity);
            Assert.False(nav.GalleryView.IsHitTestVisible);
            Assert.Equal(nav.Bounds.Size, nav.Slot.Bounds.Size);

            vm.WindowSettings.Gallery.DockedGalleryItemSize.Value = GalleryDefaults.MaxDockedGalleryItemHeight;
            Settle(window);
            window.MouseMove(AtDepth(170));
            Settle(window);
            Assert.Equal(1, nav.GalleryView.Opacity);

            vm.GallerySettings.AutoHideDockedGallery.Value = false;
            vm.WindowSettings.Gallery.DockedGalleryItemSize.Value = GalleryDefaults.DefaultDockedGalleryHeight;
            Settle(window);
            window.MouseMove(AtDepth(240));
            Settle(window);
            Assert.Equal(docked, nav.Slot.Bounds.Size);
            Assert.Equal(1, nav.GalleryView.Opacity);
            Assert.True(nav.GalleryView.IsHitTestVisible);
        });

    [AvaloniaFact]
    public void AutoHideDockedGallery_ExpandAndContract_RestoresAnInteractiveGalleryThenTheHiddenOverlay()
        => WithWindow((window, vm, tab) =>
        {
            Settings.Animation!.DisableGalleryAnimation = true;
            tab.Gallery.Initialize(vm.GallerySettings);
            vm.GallerySettings.AutoHideDockedGallery.Value = true;
            var (nav, _) = ShowIn(window, tab);
            tab.Gallery.Switcher.Start(docked: true);
            Settle(window);
            window.MouseMove(BoundsIn(nav, nav.GalleryView).Center);
            Settle(window);
            Assert.True(nav.GalleryView.IsHitTestVisible);
            Assert.True(nav.GalleryView.Opacity < 1);

            tab.Gallery.Switcher.ToggleExpanded();
            Settle(window);
            window.MouseMove(new Point(150, 100));
            Settle(window);
            Assert.Equal(1, nav.GalleryView.Opacity);
            Assert.True(nav.GalleryView.IsHitTestVisible);
            Assert.Equal(nav.Bounds.Size, nav.GalleryView.Bounds.Size);

            tab.Gallery.Switcher.ToggleExpanded();
            Settle(window);
            Assert.Equal(0, nav.GalleryView.Opacity);
            Assert.False(nav.GalleryView.IsHitTestVisible);
            Assert.Equal(nav.Bounds.Size, nav.Slot.Bounds.Size);
        });

    // A gallery docked at the bottom or top takes the view's height, and one at the left or right its width
    [AvaloniaTheory]
    [InlineData(GalleryDockPosition.Bottom)]
    [InlineData(GalleryDockPosition.Left)]
    public void ExpandedGallery_WindowResized_FillsTheView(GalleryDockPosition edge)
        => WithExpandedGallery(edge, (window, _, _, nav) =>
        {
            Resize(window, 1100, 750);

            Assert.Equal(1100, nav.Bounds.Width);
            Assert.Equal(nav.Bounds.Size, nav.GalleryView.Bounds.Size);
        });

    [AvaloniaTheory]
    [InlineData(GalleryDockPosition.Bottom)]
    [InlineData(GalleryDockPosition.Left)]
    public void ExpandedGallery_WindowResizedAfterItsTabIsSelectedAgain_FillsTheView(GalleryDockPosition edge)
        => WithExpandedGallery(edge, (window, main, tab, nav) =>
        {
            ShowAnotherTab(window, tab, nav);
            SelectAgain(window, main, tab, nav);
            // The tab strip came with the second tab, so the view is less high than it was
            Assert.Equal(nav.Bounds.Size, nav.GalleryView.Bounds.Size);

            Resize(window, 1100, 750);

            Assert.Equal(1100, nav.Bounds.Width);
            Assert.Equal(nav.Bounds.Size, nav.GalleryView.Bounds.Size);
        });

    [AvaloniaTheory]
    [InlineData(GalleryDockPosition.Bottom)]
    [InlineData(GalleryDockPosition.Left)]
    public void ExpandedGallery_WindowResizedWhileAnotherTabIsShown_FillsTheView(GalleryDockPosition edge)
        => WithExpandedGallery(edge, (window, main, tab, nav) =>
        {
            ShowAnotherTab(window, tab, nav);
            Resize(window, 1100, 750);

            SelectAgain(window, main, tab, nav);

            Assert.Equal(1100, nav.Bounds.Width);
            Assert.Equal(nav.Bounds.Size, nav.GalleryView.Bounds.Size);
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
            Keymaps.Replace(Keymap.Empty.Assign(new Keybind(MouseButton.WheelUp), "ZoomIn"));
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

    // A docked strip that hides itself and scrolls by dragging, shown by the pointer at the point given
    private static void WithDraggableAutoHiddenStrip(Action<TestMainWindow, NavigableView, Point> test)
        => WithWindow((window, vm, tab) =>
        {
            Settings.Animation!.DisableFadeAnimation = true;
            Settings.Gallery.GalleryMouseBehavior = GalleryMouseBehavior.DragToScroll;
            tab.Gallery.Initialize(vm.GallerySettings);
            vm.GallerySettings.AutoHideDockedGallery.Value = true;
            tab.Gallery.Switcher.Start(docked: true);
            var (nav, _) = ShowIn(window, tab);
            var inStrip = BoundsIn(nav, nav.GalleryView).Center;
            window.MouseMove(inStrip);
            Settle(window);
            Assert.Equal(1, nav.GalleryView.Opacity);
            // Hit testing reads the rendered scene, so the shown strip is rendered before it is pressed
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();

            test(window, nav, inStrip);
        });

    private static Rect BoundsIn(Visual root, Control control) =>
        new(control.TranslatePoint(default, root)!.Value, control.Bounds.Size);

    // Both wheel directions zoom, as Ctrl+wheel does by default
    private static void WithWheelZoom(Action<NavigableView, ImageViewer> test)
        => WithWindow((window, vm, tab) =>
        {
            vm.ImageWidth.Value = vm.ScrollViewerWidth.Value = vm.ViewportWidth.Value = 480;
            vm.ImageHeight.Value = vm.ScrollViewerHeight.Value = vm.ViewportHeight.Value = 320;
            var previous = Keymaps.Current;
            Keymaps.Replace(Keymap.Empty.Assign(new Keybind(MouseButton.WheelUp), "ZoomIn")
                .Assign(new Keybind(MouseButton.WheelDown), "ZoomOut"));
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

    // The tab's Expanded Gallery in a real Main View, whose tab control can show another tab
    private static void WithExpandedGallery(GalleryDockPosition edge,
        Action<TestMainWindow, MainView, TabViewModel, NavigableView> test)
        => WithWindow((window, vm, tab) =>
        {
            Settings.Animation!.DisableGalleryAnimation = true;
            window.ViewModel = vm;
            vm.WindowSettings.Gallery.DockPosition.Value = edge;
            var main = new MainView();
            window.Content = main;
            tab.Display(BitmapModel("a.jpg"));
            tab.Gallery.Initialize(vm.GallerySettings);
            tab.Gallery.Switcher.Start(docked: true);
            Resize(window, 800, 600);
            tab.Gallery.Switcher.ToggleExpanded();
            Settle(window);
            var nav = Assert.IsType<NavigableView>(ViewOf(tab));
            Assert.Equal(GalleryMode.Expanded, tab.Gallery.ShownMode.Value);
            Assert.Equal(nav.Bounds.Size, nav.GalleryView.Bounds.Size);

            test(window, main, tab, nav);
        });

    private static void ShowAnotherTab(TestMainWindow window, TabViewModel tab, NavigableView nav)
    {
        tab.ParentWindowContext.WindowTabs.CreateTab().Display(BitmapModel("b.jpg"));
        Settle(window);
        Assert.False(nav.IsAttachedToVisualTree());
    }

    private static void SelectAgain(TestMainWindow window, MainView main, TabViewModel tab, NavigableView nav)
    {
        main.MainTabControl.SelectedItem = tab;
        Settle(window);
        Assert.Same(nav, ViewOf(tab));
        Assert.True(nav.IsAttachedToVisualTree());
    }

    private static void Resize(TestMainWindow window, double width, double height)
    {
        window.Width = width;
        window.Height = height;
        Settle(window);
    }

    // Raised on the control, so it routes through its ancestors as a wheel over it does. Returns whether it was used
    private static bool WheelUpOver(Control control) => WheelOver(control, 1);

    private static bool WheelOver(Control control, double deltaY, double deltaX = 0)
    {
        var e = new PointerWheelEventArgs(control, new Pointer(0, PointerType.Mouse, true),
            (Visual)TopLevel.GetTopLevel(control)!, default, (ulong)Environment.TickCount64,
            new PointerPointProperties(), KeyModifiers.None, new Vector(deltaX, deltaY));
        control.RaiseEvent(e);
        Dispatcher.UIThread.RunJobs();
        return e.Handled;
    }
}
