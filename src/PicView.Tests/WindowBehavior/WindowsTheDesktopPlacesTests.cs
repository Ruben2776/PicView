using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Services;
using PicView.Avalonia.UI;
using PicView.Avalonia.Views.Config;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.Config;
using PicView.Core.IPlatform;
using PicView.Core.Models;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using PicView.Tests.Navigation;
using R3;

namespace PicView.Tests.WindowBehavior;

/// <summary>
/// On Wayland the desktop places every window and tells none where it is, so what X11 remembered is kept.
/// </summary>
[Collection("Sequential")]
public sealed class WindowsTheDesktopPlacesTests : IDisposable
{
    private readonly object? _previous = Application.Current?.DataContext;
    private readonly Platform _platform = new();
    private readonly CoreViewModel _core;

    public WindowsTheDesktopPlacesTests()
    {
        SetDefaults();
        _core = new CoreViewModel(_platform, _ => new ImageModel(),
            saveSettings: static () => ValueTask.FromResult(true));
    }

    public void Dispose()
    {
        if (Application.Current is { } application)
        {
            application.DataContext = _previous;
        }
    }

    [AvaloniaTheory]
    [InlineData(false, 300, 200)]
    [InlineData(true, 40, 50)]
    public void RememberBounds_KeepsThePositionOnlyWhereTheDesktopPlacesWindows(bool placesWindows, int left, int top)
    {
        UsePlatform(placesWindows);
        var vm = new MainWindowViewModel(_core, _core.Translation, _core.AppSettings, _core.GallerySettings);
        vm.WindowSettings.Bounds = new NormalBounds(300, 200, 10, 10);
        var window = new TestMainWindow(new NoAdapter()) { DataContext = vm, Width = 640, Height = 480 };
        window.Show();
        window.Position = new PixelPoint(40, 50);
        Dispatcher.UIThread.RunJobs();

        WindowFunctions.RememberBounds(window);

        Assert.Equal(new NormalBounds(left, top, 640, 480), vm.WindowSettings.Bounds);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(false, 300, 200)]
    [InlineData(true, 40, 50)]
    public async Task ToolWindow_Closes_KeepsThePositionOnlyWhereTheDesktopPlacesWindows(bool placesWindows, int left,
        int top)
    {
        UsePlatform(placesWindows);
        var properties = new Properties { Left = 300, Top = 200, Width = 10, Height = 10 };
        var owner = new TestMainWindow(new NoAdapter());
        owner.Show();
        var opener = new SecondaryWindowOpener(() => owner, null!, () => owner);
        var spec = new SecondaryWindowSpec(static _ => new Window(), WindowOwner.None)
        {
            Title = "Settings - PicView",
            Placement = new SecondaryWindowPlacement.Remembered(properties, static () => Task.CompletedTask)
        };

        var window = await opener.OpenAsync(SecondaryWindowKind.Settings, spec);
        window!.Position = new PixelPoint(40, 50);
        window.Width = 640;
        window.Height = 480;
        Dispatcher.UIThread.RunJobs();
        window.Close();

        Assert.Equal((left, top), (properties.Left, properties.Top));
        Assert.Equal((640d, 480d), (properties.Width, properties.Height));
        owner.Close();
    }

    [AvaloniaTheory]
    [InlineData(false, 2560, 1400, true)]
    [InlineData(true, 1280, 700, false)]
    public async Task Fitter_WindowIsOnAnotherScreenWithoutAnEvent_FitsThereUnlessItSizesItself(bool autoFit,
        double width, double height, bool isFitted)
    {
        // Wayland changes the scaling and the size first and names the new screen after that, which Avalonia tells no
        // one. It also names a screen that an AutoFit window only reached onto as it grew
        UsePlatform(placesWindows: false);
        var vm = new MainWindowViewModel(_core, _core.Translation, _core.AppSettings, _core.GallerySettings);
        var window = new TestMainWindow(new NoAdapter()) 
        {
            DataContext = vm, Width = 640, Height = 480, Content = new Border { Width = 640, Height = 480 }
        };
        vm.WindowTabs.SetViewFactory(new TabViews(window));
        vm.WindowModeState.Value = vm.WindowModeState.Value.SetAutoFit(autoFit);
        var screen = Screen(1920, 1040);
        var fitter = new WindowFitter(window, static () => new Size(640, 480), () => screen);
        window.Show();
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(new ImageModel
        {
            FileInfo = new FileInfo("a.jpg"), PixelWidth = 4000, PixelHeight = 3000
        });
        Dispatcher.UIThread.RunJobs();
        Assert.False(fitter.IsOnAnotherScreen());

        screen = Screen(width, height);
        await DrawFramesUntil(() => !fitter.IsOnAnotherScreen(), TimeSpan.FromSeconds(isFitted ? 3 : 0.3));

        Assert.Equal(isFitted, !fitter.IsOnAnotherScreen());
        fitter.Dispose();
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(1280, 700, true)]
    [InlineData(2560, 1400, false)]
    public void Fitter_AutoFitWindowIsOnAnotherScreen_OnlyShrinksForIt(double width, double height, bool isFitted)
    {
        // One that grew for the larger screen would reach onto the smaller one beside it, shrink for that, let go of it
        // and grow again, without end
        UsePlatform(placesWindows: false);
        var vm = new MainWindowViewModel(_core, _core.Translation, _core.AppSettings, _core.GallerySettings);
        var window = new TestMainWindow(new NoAdapter()) { DataContext = vm };
        vm.WindowTabs.SetViewFactory(new TabViews(window));
        vm.WindowModeState.Value = vm.WindowModeState.Value.SetAutoFit(true);
        var screen = Screen(1920, 1040);
        using var changes = new Subject<Unit>();
        using var fitter = new WindowFitter(window, static () => new Size(640, 480), () => screen,
            screenChanges: changes);
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(new ImageModel
        {
            FileInfo = new FileInfo("a.jpg"), PixelWidth = 4000, PixelHeight = 3000
        });
        Dispatcher.UIThread.RunJobs();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        screen = Screen(width, height);
        changes.OnNext(Unit.Default);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(isFitted ? 1 : 0, fits.Count);
        window.Close();
    }

    // Frames follow each other in real time, and only while the test waits
    private static async Task DrawFramesUntil(Func<bool> isDone, TimeSpan atMost)
    {
        var deadline = DateTime.UtcNow + atMost;
        while (!isDone() && DateTime.UtcNow < deadline)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            await Task.Delay(10);
        }
    }

    private static ScreenSize Screen(double width, double height) => new()
    {
        Width = width, Height = height + 40, WorkingAreaWidth = width, WorkingAreaHeight = height, Scaling = 1
    };

    [AvaloniaTheory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void WindowSettings_ShowOnlyWhatTheWindowSystemOffers(bool placesWindows, bool offersWindowSystem)
    {
        UsePlatform(placesWindows);
        _platform.OffersWindowSystem = offersWindowSystem;
        _core.AppSettings.Activate().InitializeExtraSettings();
        var view = new WindowSettingsView { DataContext = _core };
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(placesWindows, view.StayCenteredRow.IsVisible);
        Assert.Equal(offersWindowSystem, view.WindowSystemRow.IsVisible);
        window.Close();
    }

    private void UsePlatform(bool placesWindows)
    {
        _platform.PlacesWindows = placesWindows;
        Application.Current!.DataContext = _core;
    }

    private sealed class Platform : TestTabServices.OrdinalPlatform, IPlatformSpecificService
    {
        public bool PlacesWindows { get; set; }
        public bool OffersWindowSystem { get; set; }
    }

    private sealed class Properties : IWindowProperties
    {
        public int? Top { get; set; }
        public int? Left { get; set; }
        public double? Width { get; set; }
        public double? Height { get; set; }
        public bool Maximized { get; set; }
    }

    private sealed class NoAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
        }
    }
}
