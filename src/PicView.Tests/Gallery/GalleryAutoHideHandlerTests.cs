using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Gallery;
using PicView.Avalonia.Views.Gallery;
using PicView.Core.Gallery;
using PicView.Core.Models;
using PicView.Core.ViewModels;

namespace PicView.Tests.Gallery;

[Collection("Sequential")]
public class GalleryAutoHideHandlerTests
{
    private const double WindowWidth = 800;
    private const double WindowHeight = 600;

    public GalleryAutoHideHandlerTests()
    {
        SetDefaults();
        Settings.Animation!.DisableGalleryAnimation = true;
    }

    private sealed class AutoHideHarness : IDisposable
    {
        private readonly object? _previousAppDataContext;
        public required Window Window { get; init; }
        public required GalleryOverlayDockPanel Panel { get; init; }
        public required GalleryView GalleryView { get; init; }
        public required Border ContentPanel { get; init; }
        public required TabViewModel Tab { get; init; }
        public required MainWindowViewModel WindowVm { get; init; }
        public required GalleryAutoHideHandler Handler { get; init; }
        public bool PopupOpen { get; set; }

        public AutoHideHarness(object? previousAppDataContext)
        {
            _previousAppDataContext = previousAppDataContext;
        }

        public void Dispose()
        {
            Handler.Dispose();
            GalleryView.Dispose();
            Window.Close();
            if (Application.Current is { } app)
            {
                app.DataContext = _previousAppDataContext;
            }
        }
    }

    private static AutoHideHarness CreateHarness(
        GalleryThumbDockMode mode = GalleryThumbDockMode.AutoHide,
        GalleryDockPosition dock = GalleryDockPosition.Bottom,
        TimeSpan? hideDelay = null)
    {
        var core = new CoreViewModel(null, _ => new ImageModel());
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        vm.WindowSettings.Gallery.DockPosition.Value = dock;
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Gallery.Initialize(core.GallerySettings);
        tab.Gallery.Switcher.Start(mode);

        var application = Application.Current!;
        var previous = application.DataContext;
        application.DataContext = core;

        var galleryView = new GalleryView { DataContext = tab, ZIndex = 1 };
        galleryView.Initialize(tab);

        var contentPanel = new Border { Background = Brushes.Transparent };
        var panel = new GalleryOverlayDockPanel { Background = Brushes.Transparent, LastChildFill = true, ClipToBounds = true };
        panel.Children.Add(galleryView);
        panel.Children.Add(contentPanel);

        var window = new Window
        {
            Width = WindowWidth,
            Height = WindowHeight,
            Content = panel
        };

        var popupOpen = false;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var handler = new GalleryAutoHideHandler(
            panel,
            galleryView,
            () => popupOpen,
            hideDelay ?? TimeSpan.Zero);

        return new AutoHideHarness(previous)
        {
            Window = window,
            Panel = panel,
            GalleryView = galleryView,
            ContentPanel = contentPanel,
            Tab = tab,
            WindowVm = vm,
            Handler = handler
        };
    }

    [Theory]
    [InlineData(GalleryDockPosition.Bottom, 400, 590, true)]
    [InlineData(GalleryDockPosition.Bottom, 400, 300, false)]
    [InlineData(GalleryDockPosition.Top, 400, 10, true)]
    [InlineData(GalleryDockPosition.Top, 400, 300, false)]
    [InlineData(GalleryDockPosition.Left, 10, 300, true)]
    [InlineData(GalleryDockPosition.Left, 400, 300, false)]
    [InlineData(GalleryDockPosition.Right, 790, 300, true)]
    [InlineData(GalleryDockPosition.Right, 400, 300, false)]
    [InlineData(GalleryDockPosition.Bottom, -5, 590, false)]
    public void IsInEdgeTriggerZone_MatchesActiveDockEdge(
        GalleryDockPosition dock, double x, double y, bool expected)
    {
        var bounds = new Rect(0, 0, WindowWidth, WindowHeight);
        Assert.Equal(expected, GalleryAutoHideHandler.IsInEdgeTriggerZone(new Point(x, y), bounds, dock));
    }

    [AvaloniaTheory]
    [InlineData(GalleryDockPosition.Bottom, 400, 590)]
    [InlineData(GalleryDockPosition.Top, 400, 10)]
    [InlineData(GalleryDockPosition.Left, 10, 300)]
    [InlineData(GalleryDockPosition.Right, 790, 300)]
    public void PointerHoveringDockEdge_RevealsOverlayWithoutResizingContent(
        GalleryDockPosition dock, double triggerX, double triggerY)
    {
        using var harness = CreateHarness(GalleryThumbDockMode.AutoHide, dock);

        Assert.True(harness.GalleryView.IsOverlayActive);
        Assert.False(harness.GalleryView.IsOverlayRevealed);
        Assert.False(harness.GalleryView.IsVisible);
        Assert.False(harness.GalleryView.IsHitTestVisible);
        var contentBoundsBefore = harness.ContentPanel.Bounds;
        Assert.Equal(new Rect(0, 0, WindowWidth, WindowHeight), contentBoundsBefore);

        harness.Window.MouseMove(new Point(triggerX, triggerY));
        Dispatcher.UIThread.RunJobs();

        Assert.True(harness.GalleryView.IsOverlayRevealed);
        Assert.True(harness.GalleryView.IsVisible);
        Assert.True(harness.GalleryView.IsHitTestVisible);
        Assert.Equal(contentBoundsBefore, harness.ContentPanel.Bounds);

        // Moving away hides it again without resizing content
        harness.Window.MouseMove(new Point(400, 300));
        Dispatcher.UIThread.RunJobs();

        Assert.False(harness.GalleryView.IsOverlayRevealed);
        Assert.False(harness.GalleryView.IsVisible);
        Assert.False(harness.GalleryView.IsHitTestVisible);
        Assert.Equal(contentBoundsBefore, harness.ContentPanel.Bounds);
    }

    [AvaloniaFact]
    public void PointerMovingOverRevealedGallery_KeepsOverlayOpen()
    {
        using var harness = CreateHarness(GalleryThumbDockMode.AutoHide, GalleryDockPosition.Bottom);

        // Reveal via bottom edge
        harness.Window.MouseMove(new Point(400, 590));
        Dispatcher.UIThread.RunJobs();
        Assert.True(harness.GalleryView.IsOverlayRevealed);

        // Move inside the gallery bounds (above the 24px trigger strip, still inside the gallery height)
        var galleryCenterY = harness.GalleryView.Bounds.Top + harness.GalleryView.Bounds.Height / 2;
        harness.Window.MouseMove(new Point(400, galleryCenterY));
        Dispatcher.UIThread.RunJobs();

        Assert.True(harness.GalleryView.IsOverlayRevealed);
        Assert.True(harness.GalleryView.IsVisible);
    }

    [AvaloniaFact]
    public void PopupOpen_PreventsAutoHideWhenPointerLeavesGallery()
    {
        var popupOpen = false;
        var core = new CoreViewModel(null, _ => new ImageModel());
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Gallery.Initialize(core.GallerySettings);
        tab.Gallery.Switcher.Start(GalleryThumbDockMode.AutoHide);

        var app = Application.Current!;
        var previous = app.DataContext;
        app.DataContext = core;

        var galleryView = new GalleryView { DataContext = tab, ZIndex = 1 };
        galleryView.Initialize(tab);
        var contentPanel = new Border { Background = Brushes.Transparent };
        var panel = new GalleryOverlayDockPanel { Background = Brushes.Transparent, LastChildFill = true };
        panel.Children.Add(galleryView);
        panel.Children.Add(contentPanel);
        var window = new Window { Width = WindowWidth, Height = WindowHeight, Content = panel };
        using var handler = new GalleryAutoHideHandler(panel, galleryView, () => popupOpen, TimeSpan.Zero);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            window.MouseMove(new Point(400, 590));
            Dispatcher.UIThread.RunJobs();
            Assert.True(galleryView.IsOverlayRevealed);

            popupOpen = true;
            window.MouseMove(new Point(400, 200));
            Dispatcher.UIThread.RunJobs();
            Assert.True(galleryView.IsOverlayRevealed);

            popupOpen = false;
            window.MouseMove(new Point(400, 150));
            Dispatcher.UIThread.RunJobs();
            Assert.False(galleryView.IsOverlayRevealed);
        }
        finally
        {
            galleryView.Dispose();
            window.Close();
            app.DataContext = previous;
        }
    }

    [AvaloniaFact]
    public async Task GraceDelay_CancelsHideWhenPointerReturnsBeforeDelayExpires()
    {
        using var harness = CreateHarness(
            GalleryThumbDockMode.AutoHide,
            GalleryDockPosition.Bottom,
            hideDelay: TimeSpan.FromMilliseconds(120));

        harness.Window.MouseMove(new Point(400, 590));
        Dispatcher.UIThread.RunJobs();
        Assert.True(harness.GalleryView.IsOverlayRevealed);

        // Leave gallery to schedule hide
        harness.Window.MouseMove(new Point(400, 200));
        Dispatcher.UIThread.RunJobs();
        Assert.True(harness.GalleryView.IsOverlayRevealed);

        // Return to edge before 120ms expires
        await Task.Delay(40);
        harness.Window.MouseMove(new Point(400, 590));
        Dispatcher.UIThread.RunJobs();

        // Wait past the original delay: gallery must still be open
        await Task.Delay(140);
        Dispatcher.UIThread.RunJobs();
        Assert.True(harness.GalleryView.IsOverlayRevealed);

        // Leave again and let delay expire: gallery must now hide
        harness.Window.MouseMove(new Point(400, 200));
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(180);
        Dispatcher.UIThread.RunJobs();
        Assert.False(harness.GalleryView.IsOverlayRevealed);
    }

    [AvaloniaFact]
    public void AlwaysHiddenMode_HoveringEdgeDoesNotRevealGallery()
    {
        using var harness = CreateHarness(GalleryThumbDockMode.AlwaysHidden, GalleryDockPosition.Bottom);

        Assert.False(harness.GalleryView.IsOverlayActive);
        harness.Window.MouseMove(new Point(400, 590));
        Dispatcher.UIThread.RunJobs();

        Assert.False(harness.GalleryView.IsOverlayRevealed);
        Assert.False(harness.GalleryView.IsVisible);
    }
}
