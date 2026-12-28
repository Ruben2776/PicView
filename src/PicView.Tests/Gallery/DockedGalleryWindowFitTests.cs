using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Views.Gallery;
using PicView.Avalonia.Views.Components;
using PicView.Core.Gallery;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using PicView.Tests.WindowBehavior;
using R3;
using BottomBar = PicView.Avalonia.Views.Components.BottomBar;

namespace PicView.Tests.Gallery;

/// <summary>
/// How an AutoFit window fits a Docked Gallery that moves to another edge.
/// </summary>
[Collection("Sequential")]
public class DockedGalleryWindowFitTests
{
    private const uint ImageWidth = 800;
    private const uint ImageHeight = 600;

    // Static, as the helpers are, and set again for each test; the tests run one at a time
    private static ManualFrameProvider _frameProvider = new();

    public DockedGalleryWindowFitTests()
    {
        // The app's frames, which RenderFrame ticks
        _frameProvider = new ManualFrameProvider();
        ObservableSystem.DefaultFrameProvider = _frameProvider;
        SetDefaults();
        TranslationManager.Init();
        Settings.WindowProperties.AutoFit = true;
        Settings.ImageScaling.ZoomToFit = false;
        Settings.Zoom.ScrollEnabled = false;
    }

    [AvaloniaTheory]
    [InlineData(GalleryDockPosition.Top, GalleryDockPosition.Left)]
    [InlineData(GalleryDockPosition.Bottom, GalleryDockPosition.Right)]
    [InlineData(GalleryDockPosition.Left, GalleryDockPosition.Top)]
    public void DockPositionChanged_AutoFitWindow_FitsTheGalleryAtItsNewEdge(GalleryDockPosition from,
        GalleryDockPosition to)
    {
        Settings.Gallery.DockPosition = from;
        WithDockedGallery((window, vm) =>
        {
            var before = WindowMaxSize(vm);

            // What docking at another edge in this window does to a tab of it that is docked
            vm.WindowSettings.Gallery.DockPosition.Value = to;
            RenderFrame(window);

            Assert.Equal(ExpectedWindowSize(vm, from), before);
            Assert.Equal(ExpectedWindowSize(vm, to), WindowMaxSize(vm));
        });
    }

    [AvaloniaTheory]
    [InlineData(GalleryDockPosition.Bottom, 0, 22)]
    [InlineData(GalleryDockPosition.Left, 30, 0)]
    public void DragToScroll_AutoFitWindow_TakesNoRoomForTheBar(GalleryDockPosition dock, double narrower,
        double lower)
    {
        Settings.Gallery.DockPosition = dock;
        WithDockedGallery((window, vm) =>
        {
            var before = WindowMaxSize(vm);

            vm.GallerySettings.GalleryMouseBehaviorIndex.Value = (int)GalleryMouseBehavior.DragToScroll;
            RenderFrame(window);

            Assert.Equal(new Size(before.Width - narrower, before.Height - lower), WindowMaxSize(vm));
        });
    }

    // The gallery view loads its XAML only when the application's DataContext is a CoreViewModel
    private static void WithDockedGallery(Action<MainWindow, MainWindowViewModel> test)
    {
        var core = new CoreViewModel(null, _ => new ImageModel());
        var window = new TestMainWindow(new NoOpModeAdapter());
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        window.DataContext = vm;
        // The window follows the gallery's appearance itself, as the application starts it doing
        using var following = window.WindowFitter.Follow();
        // Resizing the window lays out its bars
        window.SharedTitleBar = new CustomTitleBar();
        window.SharedBottomBar = new BottomBar();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(new ImageModel
        {
            FileInfo = new FileInfo("a.jpg"), PixelWidth = ImageWidth, PixelHeight = ImageHeight
        });
        tab.Gallery.Initialize(core.GallerySettings);
        tab.Gallery.Switcher.Start(docked: true);

        var application = Application.Current!;
        var previous = application.DataContext;
        application.DataContext = core;
        try
        {
            var view = new GalleryView { DataContext = tab };
            view.Initialize(tab);
            window.Content = new DockPanel { Children = { view } };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            RenderFrame(window);

            test(window, vm);
        }
        finally
        {
            window.Close();
            application.DataContext = previous;
        }
    }

    // An app frame, then a render frame: headless ones come on a timer, and a tick renders one only when something on
    // screen changed
    private static void RenderFrame(Window window)
    {
        _frameProvider.Tick();
        Dispatcher.UIThread.RunJobs();
        window.InvalidateVisual();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static Size WindowMaxSize(MainWindowViewModel vm) => new(vm.WindowMaxWidth.Value, vm.WindowMaxHeight.Value);

    private static Size ExpectedWindowSize(MainWindowViewModel vm, GalleryDockPosition dock)
    {
        var isSide = dock is GalleryDockPosition.Left or GalleryDockPosition.Right;
        var reserved = ReservedSpace.For(1, vm.Interface.Value,
            isSide ? GalleryDefaults.GetDockedGalleryWidth(Settings.Gallery.DockedGalleryItemSize) : 0,
            isSide ? 0 : GalleryDefaults.GetDockedGalleryHeight(Settings.Gallery.DockedGalleryItemSize));
        return new Size(ImageWidth + reserved.GalleryWidth,
            ImageHeight + reserved.Top + reserved.Bottom + reserved.GalleryHeight);
    }

    private sealed class NoOpModeAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
        }
    }

    private sealed class ManualFrameProvider : FrameProvider
    {
        private readonly List<IFrameRunnerWorkItem> _items = [];

        public override long GetFrameCount() => 0;

        public override void Register(IFrameRunnerWorkItem callback) => _items.Add(callback);

        public void Tick()
        {
            for (var i = _items.Count - 1; i >= 0; i--)
            {
                if (!_items[i].MoveNext(0))
                {
                    _items.RemoveAt(i);
                }
            }
        }
    }
}
