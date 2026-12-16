using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.CustomControls.Zoom;
using PicView.Avalonia.Input;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Navigation;
using PicView.Avalonia.UI;
using PicView.Core.ImageDecoding;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using PicView.Tests.WindowBehavior;
using R3;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;
using ImageViewer = PicView.Avalonia.Views.Components.ImageViewer;
using MotionPhotoView = PicView.Avalonia.Views.Components.MotionPhotoView;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;

namespace PicView.Tests.Navigation;

[Collection("Sequential")]
public class NavigationSubscriptionsTests
{
    public NavigationSubscriptionsTests()
    {
        SetDefaults();
        TranslationManager.Init();
    }

    [AvaloniaFact]
    public async Task Attach_FromABackgroundThread_AttachesTheTab()
    {
        var core = new CoreViewModel(null, _ => new ImageModel());
        var window = new TestMainWindow(new NoOpModeAdapter());
        var vm = new MainWindowViewModel(core, core.Translation, core.GlobalSettings!, core.GallerySettings);
        window.DataContext = vm;
        var hookups = new NavigationSubscriptions(window, vm);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;

        // Opening the first source sets up a tab off the UI thread, as QuickLoad does
        using var attached = await Task.Run(() => hookups.Attach(tab), TestContext.Current.CancellationToken);

        Assert.NotNull(attached);
    }

    [AvaloniaFact]
    public void NewImageFitted_ResetsTheViewerAfterTheFit()
    {
        // AutoFit fits against the screen, which a test window has; a fixed window would read no content size
        Settings.WindowProperties.AutoFit = true;
        Settings.Zoom.ResetZoomOnChange = true;
        WithWindow((window, vm, hookups, tab) =>
        {
            // Not attached: the viewer follows the window's Fits, not the tab
            var viewer = ViewerOf(tab);
            tab.Display(BitmapModel("a.jpg"));
            Dispatcher.UIThread.RunJobs();
            ((IZoomScrollTarget)viewer).ZoomAt(zoomIn: true, new Point(1, 1));
            var control = viewer.FindControl<ZoomPanControl>("ZoomPanControl")!;
            var zoomedScale = control.Scale;
            var widthWhenTheControlReset = double.NaN;
            control.ScaleChanged += _ => widthWhenTheControlReset = vm.ImageWidth.Value;

            // Larger than the screen, so its Fit gives another width than the first image's
            tab.Display(BitmapModel("b.jpg", 4000, 4000));
            Dispatcher.UIThread.RunJobs();

            Assert.NotEqual(1, zoomedScale);
            Assert.Equal(1, control.Scale);
            Assert.InRange(tab.Zoom.FitScale, 0.01, 0.99);
            // The Fit came first: the control reset after the new image's width was written
            Assert.Equal(4000 * tab.Zoom.FitScale, widthWhenTheControlReset, 6);
            Assert.Equal(Convert.ToInt32(tab.Zoom.FitScale * 100), tab.Zoom.Level.CurrentValue);
        });
    }

    [AvaloniaFact]
    public void NewImageFitted_WhileZoomKeeps_KeepsTheViewersZoom()
    {
        Settings.WindowProperties.AutoFit = true;
        Settings.Zoom.ResetZoomOnChange = false;
        WithWindow((window, vm, hookups, tab) =>
        {
            var viewer = ViewerOf(tab);
            tab.Display(BitmapModel("a.jpg"));
            Dispatcher.UIThread.RunJobs();
            ((IZoomScrollTarget)viewer).ZoomAt(zoomIn: true, new Point(1, 1));
            var control = viewer.FindControl<ZoomPanControl>("ZoomPanControl")!;
            var zoomedScale = control.Scale;
            var causes = new List<FitCause>();
            using var listening = window.WindowFitter.Fits.Subscribe(fitted => causes.Add(fitted.Cause));

            tab.Display(BitmapModel("b.jpg", 4000, 4000));
            Dispatcher.UIThread.RunJobs();

            Assert.Contains(FitCause.NewImage, causes);
            Assert.NotEqual(1, zoomedScale);
            Assert.Equal(zoomedScale, control.Scale);
        });
    }

    [AvaloniaFact]
    public void NewImageWhileMinimized_ResetsTheViewerOnRestore()
    {
        Settings.WindowProperties.AutoFit = true;
        Settings.Zoom.ResetZoomOnChange = true;
        WithWindow((window, vm, hookups, tab) =>
        {
            var viewer = ViewerOf(tab);
            tab.Display(BitmapModel("a.jpg"));
            Dispatcher.UIThread.RunJobs();
            ((IZoomScrollTarget)viewer).ZoomAt(zoomIn: true, new Point(1, 1));
            var control = viewer.FindControl<ZoomPanControl>("ZoomPanControl")!;
            var zoomedScale = control.Scale;
            vm.WindowModeState.Value = vm.WindowModeState.Value.OnNativeState(WindowMode.Minimized);
            Dispatcher.UIThread.RunJobs();
            tab.Display(BitmapModel("b.jpg", 4000, 4000));
            Dispatcher.UIThread.RunJobs();
            var scaleWhileMinimized = control.Scale;

            vm.WindowModeState.Value = vm.WindowModeState.Value.OnNativeState(WindowMode.Normal);
            Dispatcher.UIThread.RunJobs();

            Assert.NotEqual(1, zoomedScale);
            Assert.Equal(zoomedScale, scaleWhileMinimized);
            Assert.Equal(1, control.Scale);
        });
    }

    [AvaloniaFact]
    public void NewImageInABackgroundTab_ResetsItsViewerAndOverlayOnTheSwitchToIt()
    {
        Settings.WindowProperties.AutoFit = true;
        Settings.Zoom.ResetZoomOnChange = true;
        WithWindow((window, vm, hookups, tab) =>
        {
            var viewer = ViewerOf(tab);
            tab.Display(BitmapModel("a.jpg"));
            Dispatcher.UIThread.RunJobs();
            ((IZoomScrollTarget)viewer).ZoomAt(zoomIn: true, new Point(1, 1));
            var control = viewer.FindControl<ZoomPanControl>("ZoomPanControl")!;
            var zoomedScale = control.Scale;
            // Stands for the previous image's badge; the update hides it for an image that is no motion photo
            var overlay = viewer.FindControl<MotionPhotoView>("MotionPhotoView")!;
            overlay.IsVisible = true;
            var other = vm.WindowTabs.CreateTab();
            ViewerOf(other);
            other.Display(BitmapModel("b.jpg"));
            Dispatcher.UIThread.RunJobs();

            // As the folder watcher replaces the shown file of the tab in the background
            tab.Display(BitmapModel("c.jpg", 4000, 4000));
            Dispatcher.UIThread.RunJobs();
            var scaleInTheBackground = control.Scale;
            var causes = new List<FitCause>();
            using var listening = window.WindowFitter.Fits.Subscribe(fitted => causes.Add(fitted.Cause));
            vm.WindowTabs.SelectTab(tab);
            Dispatcher.UIThread.RunJobs();

            Assert.NotEqual(1, zoomedScale);
            Assert.Equal(zoomedScale, scaleInTheBackground);
            Assert.Equal(FitCause.NewImage, causes[0]);
            Assert.Equal(1, control.Scale);
            Assert.False(overlay.IsVisible);
            Assert.Equal(Convert.ToInt32(tab.Zoom.FitScale * 100), tab.Zoom.Level.CurrentValue);
        });
    }

    [AvaloniaFact]
    public void NewImageInABackgroundTabThatCloses_ResetsNothingAndDoesNotThrow()
    {
        Settings.WindowProperties.AutoFit = true;
        Settings.Zoom.ResetZoomOnChange = true;
        WithWindow((window, vm, hookups, tab) =>
        {
            ViewerOf(tab);
            tab.Display(BitmapModel("a.jpg"));
            Dispatcher.UIThread.RunJobs();
            var other = vm.WindowTabs.CreateTab();
            var otherViewer = ViewerOf(other);
            other.Display(BitmapModel("b.jpg"));
            Dispatcher.UIThread.RunJobs();
            ((IZoomScrollTarget)otherViewer).ZoomAt(zoomIn: true, new Point(1, 1));
            var otherControl = otherViewer.FindControl<ZoomPanControl>("ZoomPanControl")!;
            var zoomedScale = otherControl.Scale;
            tab.Display(BitmapModel("c.jpg", 4000, 4000));
            Dispatcher.UIThread.RunJobs();
            var causes = new List<FitCause>();
            using var listening = window.WindowFitter.Fits.Subscribe(fitted => causes.Add(fitted.Cause));

            vm.WindowTabs.CloseTab(tab);
            var thrown = Record.Exception(() => Dispatcher.UIThread.RunJobs());

            Assert.Null(thrown);
            Assert.DoesNotContain(FitCause.NewImage, causes);
            Assert.Equal(zoomedScale, otherControl.Scale);
        });
    }

    [AvaloniaFact]
    public void InputFit_LeavesTheViewerAlone()
    {
        Settings.WindowProperties.AutoFit = true;
        WithWindow((window, vm, hookups, tab) =>
        {
            var viewer = ViewerOf(tab);
            tab.Display(BitmapModel("a.jpg"));
            Dispatcher.UIThread.RunJobs();
            ((IZoomScrollTarget)viewer).ZoomAt(zoomIn: true, new Point(1, 1));
            var control = viewer.FindControl<ZoomPanControl>("ZoomPanControl")!;
            var zoomedScale = control.Scale;
            var causes = new List<FitCause>();
            using var listening = window.WindowFitter.Fits.Subscribe(fitted => causes.Add(fitted.Cause));

            vm.WindowSettings.IsZoomedToFit.Value = !vm.WindowSettings.IsZoomedToFit.Value;
            Dispatcher.UIThread.RunJobs();

            Assert.Contains(FitCause.Input, causes);
            Assert.NotEqual(1, zoomedScale);
            Assert.Equal(zoomedScale, control.Scale);
        });
    }

    [AvaloniaFact]
    public void Attach_ToTabThatAlreadyShows_RunsNoReaction()
    {
        WithWindow((window, vm, hookups, tab) =>
        {
            tab.Display(BitmapModel("a.jpg"));
            ViewerOf(tab);
            tab.Orientation.TurnRight();

            using var attached = hookups.Attach(tab);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(1, tab.Orientation.Current.CurrentValue.QuarterTurns);
        });
    }

    [AvaloniaFact]
    public void ShowStandIn_AfterAttach_RunsNoReaction()
    {
        WithWindow((window, vm, hookups, tab) =>
        {
            ViewerOf(tab);
            using var attached = hookups.Attach(tab);
            tab.Display(BitmapModel("a.jpg"));
            Dispatcher.UIThread.RunJobs();
            tab.Orientation.TurnRight();

            tab.ShowStandIn(new object());
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(1, tab.Orientation.Current.CurrentValue.QuarterTurns);
        });
    }

    [AvaloniaFact]
    public void NewImageFitted_WhileViewIsNotAnImageViewer_KeepsTheView()
    {
        Settings.WindowProperties.AutoFit = true;
        WithWindow((window, vm, hookups, tab) =>
        {
            // A tab that shows an image derives the viewer unless it crops
            tab.Crop = new CropViewModel(tab.Zoom, 2, 2);
            // Opening the crop fits, as an input
            Dispatcher.UIThread.RunJobs();
            using var attached = hookups.Attach(tab);
            var causes = new List<FitCause>();
            using var listening = window.WindowFitter.Fits.Subscribe(fitted => causes.Add(fitted.Cause));

            tab.Display(BitmapModel("a.jpg"));
            Dispatcher.UIThread.RunJobs();

            Assert.Equal([FitCause.NewImage], causes);
            Assert.IsType<CropControl>(tab.CurrentView.Value);
        });
    }

    [AvaloniaFact]
    public void Display_Fit_RunsBeforeWorkPostedAfterIt()
    {
        Settings.WindowProperties.AutoFit = true;
        WithWindow((window, vm, hookups, tab) =>
        {
            ViewerOf(tab);
            using var attached = hookups.Attach(tab);
            var widthWhenLaterWorkRan = double.NaN;

            // As QuickLoad posts the Center after the first image, at the highest priority
            tab.Display(BitmapModel("a.jpg", 400, 300));
            Dispatcher.UIThread.Post(() => widthWhenLaterWorkRan = vm.ImageWidth.Value, DispatcherPriority.Send);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(400, widthWhenLaterWorkRan);
        });
    }

    [AvaloniaFact]
    public void WheelZoom_OnTheTabsViewer_ChangesTheLevelByTheZoomSpeed()
    {
        Settings.Zoom.ZoomSpeed = 0.3;
        WithWindow((window, vm, hookups, tab) =>
        {
            var viewer = ViewerOf(tab);
            using var attached = hookups.Attach(tab);
            tab.Display(BitmapModel("a.jpg"));
            Dispatcher.UIThread.RunJobs();
            tab.Zoom.SetFitScale(0.5);

            ((IZoomScrollTarget)viewer).ZoomAt(zoomIn: true, new Point(1, 1));

            Assert.Equal(1.3, tab.Zoom.Factor);
            Assert.Equal(65, tab.Zoom.Level.CurrentValue);
        });
    }

    [AvaloniaFact]
    public void Display_WhileZoomed_ControlResetReportsAfterTheFitWroteTheNewFitScale()
    {
        // AutoFit fits against the screen, which a test window has; a fixed window would read no content size
        Settings.WindowProperties.AutoFit = true;
        Settings.Zoom.ResetZoomOnChange = true;
        WithWindow((window, vm, hookups, tab) =>
        {
            var viewer = ViewerOf(tab);
            using var attached = hookups.Attach(tab);
            tab.Display(BitmapModel("a.jpg"));
            Dispatcher.UIThread.RunJobs();
            // Zoomed, so the next image makes the reaction reset the control, which reports its scale
            ((IZoomScrollTarget)viewer).ZoomAt(zoomIn: true, new Point(1, 1));
            var control = viewer.FindControl<ZoomPanControl>("ZoomPanControl")!;
            var fitScaleWhenTheControlReset = double.NaN;
            control.ScaleChanged += _ => fitScaleWhenTheControlReset = tab.Zoom.FitScale;

            // Larger than the screen, so its Fit Scale differs from the first image's
            tab.Display(BitmapModel("b.jpg", 4000, 4000));
            Dispatcher.UIThread.RunJobs();

            Assert.InRange(tab.Zoom.FitScale, 0.01, 0.99);
            // The zoom percentage popup reads the level when the control reports, so the fit must already be the new one
            Assert.Equal(tab.Zoom.FitScale, fitScaleWhenTheControlReset);
        });
    }

    private static void WithWindow(Action<TestMainWindow, MainWindowViewModel, NavigationSubscriptions, TabViewModel> test)
    {
        var core = new CoreViewModel(null, _ => new ImageModel());
        var window = new TestMainWindow(new NoOpModeAdapter());
        var vm = new MainWindowViewModel(core, core.Translation, core.GlobalSettings!, core.GallerySettings);
        window.DataContext = vm;
        vm.WindowTabs.SetViewFactory(new TabViews(window));
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        tab.IsSelected = true;
        var application = Application.Current!;
        var previous = application.DataContext;
        application.DataContext = core;
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var hookups = new NavigationSubscriptions(window, vm);
            using var following = window.WindowFitter.Follow();
            test(window, vm, hookups, tab);
        }
        finally
        {
            window.Close();
            application.DataContext = previous;
        }
    }

    private static ImageViewer ViewerOf(TabViewModel tab)
    {
        tab.SetLoading();
        return (ImageViewer)((NavigableView)tab.CurrentView.Value!).Viewer!;
    }

    private static ImageModel BitmapModel(string name, uint pixelWidth = 2, uint pixelHeight = 2) => new()
    {
        FileInfo = new FileInfo(name),
        Image = new WriteableBitmap(new PixelSize(2, 2), new Vector(96, 96)),
        PixelWidth = pixelWidth,
        PixelHeight = pixelHeight,
        ImageType = ImageType.Bitmap
    };

    private sealed class NoOpModeAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
        }
    }
}
