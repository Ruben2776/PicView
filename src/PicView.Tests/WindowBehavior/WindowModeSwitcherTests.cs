using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.Config;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;

namespace PicView.Tests.WindowBehavior;

[Collection("Sequential")]
public class WindowModeSwitcherTests
{
    private readonly CoreViewModel _core;

    public WindowModeSwitcherTests()
    {
        SetDefaults();
        TranslationManager.Init();
        _core = new CoreViewModel(null, _ => new ImageModel());
    }

    [AvaloniaFact]
    public void ToggleFullscreen_EntersNativeFullscreenHidesInterface()
    {
        var (switcher, adapter, vm, _) = CreateWindow();

        switcher.ToggleFullscreen();

        Assert.Equal([WindowMode.Fullscreen], adapter.Entered);
        Assert.True(vm.IsFullscreen.Value);
        Assert.False(vm.IsUIShown.Value);
        Assert.False(Settings.WindowProperties.Fullscreen);
    }

    [AvaloniaFact]
    public void ToggleFullscreen_FromMaximized_LeavingGivesBackMaximizedAndTheInterface()
    {
        Settings.WindowProperties.Maximized = true;
        var (switcher, adapter, vm, _) = CreateWindow();
        switcher.Start(isAppStart: true);

        switcher.ToggleFullscreen();
        switcher.ToggleFullscreen();

        Assert.Equal([WindowMode.Maximized, WindowMode.Fullscreen, WindowMode.Maximized], adapter.Entered);
        Assert.True(vm.IsMaximized.Value);
        Assert.True(vm.IsUIShown.Value);
        Assert.True(vm.WindowModeState.CurrentValue.Remembered.Maximized);
        Assert.False(vm.WindowModeState.CurrentValue.Remembered.Fullscreen);
    }

    [AvaloniaFact]
    public void ToggleMaximized_UpdatesTheTitleBarButtons()
    {
        var (switcher, _, vm, _) = CreateWindow();

        switcher.ToggleMaximized();

        Assert.True(vm.ShouldRestoreBeShown.Value);
        Assert.False(vm.ShouldMaximizeBeShown.Value);
    }

    [AvaloniaFact]
    public void Start_RememberedMode_IsAppliedWithoutSaving()
    {
        Settings.WindowProperties.Fullscreen = true;
        var (switcher, adapter, _, _) = CreateWindow();

        switcher.Start(isAppStart: true);

        Assert.Equal([WindowMode.Fullscreen], adapter.Entered);
    }

    [AvaloniaFact]
    public void Start_FullscreenAtAppStart_PlacesTheWindowAtItsScreensOriginOnceShown()
    {
        Settings.WindowProperties.Fullscreen = true;
        var (switcher, _, _, window) = CreateWindow();
        window.Position = new PixelPoint(300, 200);

        switcher.Start(isAppStart: true);
        Dispatcher.UIThread.RunJobs();
        var beforeShowing = window.Position;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // Windows leaves the taskbar over a window that went fullscreen while hidden, so the shown window is placed
        // again once idle, at the origin of its screen, which the headless screen has at 0, 0
        Assert.Equal(new PixelPoint(300, 200), beforeShowing);
        Assert.Equal(new PixelPoint(0, 0), window.Position);
    }

    [AvaloniaFact]
    public void Start_Maximized_LeavesTheNormalBoundsInItsWindowSettings()
    {
        Settings.WindowProperties.Maximized = true;
        Settings.WindowProperties.Left = 123;
        Settings.WindowProperties.Top = 45;
        Settings.WindowProperties.Width = 900;
        Settings.WindowProperties.Height = 700;
        var (switcher, _, vm, _) = CreateWindow();

        switcher.Start(isAppStart: true);

        // The window was never given its Normal size, so it has none to remember
        Assert.Equal(WindowMode.Maximized, vm.WindowModeState.Value.Mode);
        Assert.Equal(new NormalBounds(123, 45, 900, 700), vm.WindowSettings.Bounds);
    }

    [AvaloniaFact]
    public void Start_WindowOpenedWhileRunning_NeverStartsFullscreen()
    {
        Settings.WindowProperties.Fullscreen = true;
        var (switcher, adapter, vm, _) = CreateWindow();

        switcher.Start(isAppStart: false);

        Assert.Empty(adapter.Entered);
        Assert.Equal(WindowMode.Normal, vm.WindowModeState.Value.Mode);
    }

    [AvaloniaFact]
    public void OnNativeState_MinimizedAndRestored_GivesBackTheModeWithoutSaving()
    {
        Settings.WindowProperties.Maximized = true;
        var (switcher, adapter, vm, _) = CreateWindow();
        switcher.Start(isAppStart: true);

        switcher.OnNativeStateAsync(WindowState.Minimized);
        Assert.Equal(WindowMode.Minimized, vm.WindowModeState.Value.Mode);

        switcher.OnNativeStateAsync(WindowState.Normal);

        Assert.Equal([WindowMode.Maximized, WindowMode.Maximized], adapter.Entered);
        Assert.Equal(WindowMode.Maximized, vm.WindowModeState.Value.Mode);
    }

    [AvaloniaFact]
    public void LeaveMinimized_AMinimizedWindow_GivesBackTheModeItHadWithoutSaving()
    {
        Settings.WindowProperties.Maximized = true;
        var (switcher, adapter, vm, _) = CreateWindow();
        switcher.Start(isAppStart: true);
        switcher.OnNativeStateAsync(WindowState.Minimized);

        switcher.LeaveMinimized();

        Assert.Equal([WindowMode.Maximized, WindowMode.Maximized], adapter.Entered);
        Assert.Equal(WindowMode.Maximized, vm.WindowModeState.Value.Mode);
    }

    [AvaloniaFact]
    public void LeaveMinimized_AWindowThatIsNotMinimized_IsLeftAsItIs()
    {
        Settings.WindowProperties.Maximized = true;
        var (switcher, adapter, vm, _) = CreateWindow();
        switcher.Start(isAppStart: true);

        switcher.LeaveMinimized();

        Assert.Equal([WindowMode.Maximized], adapter.Entered);
        Assert.Equal(WindowMode.Maximized, vm.WindowModeState.Value.Mode);
    }

    [AvaloniaFact]
    public void OnNativeState_FullscreenFromTheOperatingSystem_IsRemembered()
    {
        var (switcher, _, vm, _) = CreateWindow();

        switcher.OnNativeStateAsync(WindowState.FullScreen);

        Assert.True(vm.IsFullscreen.Value);
        Assert.True(vm.WindowModeState.CurrentValue.Remembered.Fullscreen);
    }

    [AvaloniaFact]
    public void OnNativeState_MaximizedByTheOperatingSystemWithAutoFit_ReentersItWithoutTheFitsLimits()
    {
        Settings.WindowProperties.AutoFit = true;
        var (switcher, adapter, vm, window) = CreateWindow();
        window.SizeToContent = SizeToContent.WidthAndHeight;
        vm.WindowMaxWidth.Value = 400;
        vm.WindowMaxHeight.Value = 300;

        // As Win+Up does: the native state changes first, while the window is still limited to its Fit
        window.WindowState = WindowState.Maximized;
        switcher.OnNativeStateAsync(WindowState.Maximized);

        Assert.Equal([WindowMode.Maximized], adapter.Reentered);
        Assert.Equal([new Limits(SizeToContent.Manual, double.NaN, double.NaN)], adapter.LimitsWhenReentered);
        Assert.Equal(WindowMode.Maximized, vm.WindowModeState.Value.Mode);
    }

    [AvaloniaFact]
    public void OnNativeState_MaximizedByTheOperatingSystemWithoutAutoFit_IsNotReentered()
    {
        Settings.WindowProperties.AutoFit = false;
        var (switcher, adapter, _, window) = CreateWindow();

        window.WindowState = WindowState.Maximized;
        switcher.OnNativeStateAsync(WindowState.Maximized);

        Assert.Empty(adapter.Reentered);
    }

    [AvaloniaFact]
    public void ToggleMaximized_WithAutoFit_LiftsTheLimitsFirstSoIsNotReentered()
    {
        Settings.WindowProperties.AutoFit = true;
        var (switcher, adapter, _, _) = CreateWindow();

        switcher.ToggleMaximized();

        Assert.Equal([WindowMode.Maximized], adapter.Entered);
        Assert.Empty(adapter.Reentered);
    }

    [AvaloniaFact]
    public void OnNativeState_RestoredFromMinimizedToMaximized_IsNotReentered()
    {
        Settings.WindowProperties.AutoFit = true;
        Settings.WindowProperties.Maximized = true;
        var (switcher, adapter, _, window) = CreateWindow();
        switcher.Start(isAppStart: true);
        switcher.OnNativeStateAsync(WindowState.Minimized);

        window.WindowState = WindowState.Maximized;
        switcher.OnNativeStateAsync(WindowState.Maximized);

        Assert.Empty(adapter.Reentered);
    }

    [AvaloniaFact]
    public void SetAutoFit_NormalWindow_FollowsItsContentAndWritesNothing()
    {
        var (switcher, _, vm, window) = CreateWindow();

        switcher.SetAutoFit(true);

        Assert.True(vm.IsAutoFit.Value);
        Assert.Equal(SizeToContent.WidthAndHeight, window.SizeToContent);
        Assert.False(Settings.WindowProperties.AutoFit);
    }

    [AvaloniaFact]
    public void SetAutoFit_WhileMaximized_AppliesOnceTheWindowIsNormalAgain()
    {
        Settings.WindowProperties.Maximized = true;
        var (switcher, _, _, window) = CreateWindow();
        switcher.Start(isAppStart: true);

        switcher.SetAutoFit(true);
        Assert.Equal(SizeToContent.Manual, window.SizeToContent);

        switcher.LeaveTopMode();

        Assert.Equal(SizeToContent.WidthAndHeight, window.SizeToContent);
    }

    [AvaloniaFact]
    public void ResizedByHand_TurnsAutoFitOffForOnlyThatWindow()
    {
        Settings.WindowProperties.AutoFit = true;
        var (resized, _, resizedVm, resizedWindow) = CreateWindow();
        var (_, _, otherVm, _) = CreateWindow();

        resized.ResizedByHand();

        Assert.False(resizedVm.IsAutoFit.Value);
        Assert.Equal(SizeToContent.Manual, resizedWindow.SizeToContent);
        Assert.True(otherVm.IsAutoFit.Value);
        Assert.True(Settings.WindowProperties.AutoFit);
    }

    [AvaloniaFact]
    public void ResizedByHand_AutoFitWindow_LiftsTheFitsLimitsAtOnce()
    {
        Settings.WindowProperties.AutoFit = true;
        var (switcher, _, vm, window) = CreateWindow();
        window.SizeToContent = SizeToContent.WidthAndHeight;
        vm.WindowMaxWidth.Value = 400;
        vm.WindowMaxHeight.Value = 300;

        // As Windows arranges the window, as Win+Left does, before it reads the window's limits
        switcher.ResizedByHand();

        Assert.False(vm.WindowModeState.Value.AutoFit);
        Assert.Equal(SizeToContent.Manual, window.SizeToContent);
        Assert.Equal(double.NaN, vm.WindowMaxWidth.Value);
        Assert.Equal(double.NaN, vm.WindowMaxHeight.Value);
    }

    [AvaloniaFact]
    public void Remembered_StaysInItsWindow()
    {
        var (first, _, _, _) = CreateWindow();
        var (_, _, secondVm, _) = CreateWindow();
        var secondBefore = secondVm.WindowModeState.CurrentValue;

        first.ToggleMaximized();

        Assert.Equal(secondBefore, secondVm.WindowModeState.CurrentValue);
        Assert.False(Settings.WindowProperties.Maximized);
        Assert.False(Settings.WindowProperties.Fullscreen);
    }

    [AvaloniaFact]
    public void AdapterThatWaits_ToggleFullscreen_KeepsTheModeAndSizeUntilTheDesktopReportsIt()
    {
        var (switcher, adapter, vm, window) = CreateWaitingWindow();
        var size = window.ClientSize;
        vm.WindowMaxWidth.Value = vm.WindowMaxHeight.Value = 5000;

        switcher.ToggleFullscreen();

        Assert.Equal([WindowMode.Fullscreen], adapter.Asked);
        Assert.Equal(WindowMode.Normal, vm.WindowModeState.CurrentValue.Mode);
        Assert.True(window.IsChangingWindowState);
        Assert.Equal(SizeToContent.Manual, window.SizeToContent);
        Assert.Equal(double.NaN, vm.WindowMaxWidth.Value);
        Assert.Equal(double.NaN, vm.WindowMaxHeight.Value);
        Assert.Equal(size, window.ClientSize);

        window.WindowState = WindowState.FullScreen;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowMode.Fullscreen, vm.WindowModeState.CurrentValue.Mode);
        Assert.False(window.IsChangingWindowState);
        Assert.Equal([WindowMode.Fullscreen], adapter.Asked);
        window.Close();
    }

    [AvaloniaFact]
    public void AdapterThatWaits_LeavingFullscreenWithAutoFit_FollowsTheContentOnlyOnceTheDesktopReportsIt()
    {
        Settings.WindowProperties.AutoFit = true;
        var (switcher, _, vm, window) = CreateWaitingWindow();
        switcher.ToggleFullscreen();
        window.WindowState = WindowState.FullScreen;
        Dispatcher.UIThread.RunJobs();

        switcher.ToggleFullscreen();

        Assert.Equal(WindowMode.Fullscreen, vm.WindowModeState.CurrentValue.Mode);
        Assert.Equal(SizeToContent.Manual, window.SizeToContent);

        window.WindowState = WindowState.Normal;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowMode.Normal, vm.WindowModeState.CurrentValue.Mode);
        Assert.Equal(SizeToContent.WidthAndHeight, window.SizeToContent);
        window.Close();
    }

    [AvaloniaFact]
    public async Task AdapterThatWaits_TheDesktopNeverReportsIt_KeepsTheModeTheWindowReallyHas()
    {
        Settings.WindowProperties.AutoFit = true;
        var (switcher, _, vm, window) = CreateWaitingWindow(TimeSpan.FromMilliseconds(20));

        switcher.ToggleFullscreen();
        await Task.Delay(60, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowMode.Normal, vm.WindowModeState.CurrentValue.Mode);
        Assert.False(window.IsChangingWindowState);
        Assert.Equal(SizeToContent.WidthAndHeight, window.SizeToContent);
        window.Close();
    }

    [AvaloniaFact]
    public async Task AdapterThatWaits_TheDesktopReportsItLate_StillFollowsIt()
    {
        var (switcher, _, vm, window) = CreateWaitingWindow(TimeSpan.FromMilliseconds(20));
        switcher.ToggleFullscreen();
        await Task.Delay(60, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();

        window.WindowState = WindowState.FullScreen;
        switcher.OnNativeStateAsync(WindowState.FullScreen);

        Assert.Equal(WindowMode.Fullscreen, vm.WindowModeState.CurrentValue.Mode);
        window.Close();
    }

    [AvaloniaFact]
    public void AdapterThatWaits_ToggledTwiceBeforeTheReport_EndsInTheModeAskedForLast()
    {
        var (switcher, adapter, vm, window) = CreateWaitingWindow();

        switcher.ToggleFullscreen();
        switcher.ToggleFullscreen();
        // The desktop is still busy with the first one, so it is not asked again before it answers
        Assert.Equal([WindowMode.Fullscreen], adapter.Asked);
        window.WindowState = WindowState.FullScreen;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([WindowMode.Fullscreen, WindowMode.Normal], adapter.Asked);
        window.WindowState = WindowState.Normal;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowMode.Normal, vm.WindowModeState.CurrentValue.Mode);
        Assert.False(window.IsChangingWindowState);
        window.Close();
    }

    [AvaloniaFact]
    public void AdapterThatWaits_TheDesktopPassesThroughAnotherState_StillEndsInTheModeAskedFor()
    {
        var (switcher, adapter, vm, window) = CreateWaitingWindow();
        switcher.ToggleMaximized();
        window.WindowState = WindowState.Maximized;
        Dispatcher.UIThread.RunJobs();

        switcher.ToggleFullscreen();
        window.WindowState = WindowState.Normal;
        switcher.OnNativeStateAsync(WindowState.Normal);
        Assert.Equal(WindowMode.Maximized, vm.WindowModeState.CurrentValue.Mode);
        window.WindowState = WindowState.FullScreen;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowMode.Fullscreen, vm.WindowModeState.CurrentValue.Mode);
        Assert.Equal([WindowMode.Maximized, WindowMode.Fullscreen], adapter.Asked);
        window.Close();
    }

    [AvaloniaFact]
    public void AdapterThatWaits_MaximizedByTheDesktop_FollowsAtOnceAndAsksForNothing()
    {
        var (switcher, adapter, vm, window) = CreateWaitingWindow();

        window.WindowState = WindowState.Maximized;
        switcher.OnNativeStateAsync(WindowState.Maximized);

        Assert.Equal(WindowMode.Maximized, vm.WindowModeState.CurrentValue.Mode);
        Assert.Empty(adapter.Asked);
        window.Close();
    }

    [AvaloniaFact]
    public void AdapterThatWaits_ANormalWindow_RemembersTheBoundsItHadBeforeItAsked()
    {
        var (switcher, _, vm, window) = CreateWaitingWindow();
        window.Position = new PixelPoint(70, 60);
        var size = window.Bounds.Size;

        switcher.ToggleFullscreen();
        window.WindowState = WindowState.FullScreen;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new NormalBounds(70, 60, size.Width, size.Height), vm.WindowSettings.Bounds);
        window.Close();
    }

    private (WindowModeSwitcher Switcher, WaitingAdapter Adapter, MainWindowViewModel Vm, MainWindow Window)
        CreateWaitingWindow(TimeSpan? timeout = null)
    {
        var adapter = new WaitingAdapter();
        var window = new TestMainWindow(adapter) { Width = 640, Height = 480 };
        var vm = new MainWindowViewModel(_core, _core.Translation, _core.AppSettings, _core.GallerySettings);
        window.DataContext = vm;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (new WindowModeSwitcher(window, adapter, timeout), adapter, vm, window);
    }

    /// <summary>
    /// A desktop that only takes note of what it is asked; the test reports the state it gives the window.
    /// </summary>
    private sealed class WaitingAdapter : IWindowModeAdapter
    {
        public List<WindowMode> Asked { get; } = [];

        public bool SkipsInitialNativeState => false;

        public bool WaitsForNativeState => true;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
            // As WindowModeSwitcher.SetNativeState, which asks for nothing the window already has
            if (window.WindowState != state.Mode switch
                {
                    WindowMode.Fullscreen => WindowState.FullScreen,
                    WindowMode.Maximized => WindowState.Maximized,
                    _ => WindowState.Normal
                })
            {
                Asked.Add(state.Mode);
            }
        }
    }

    private (WindowModeSwitcher Switcher, RecordingAdapter Adapter, MainWindowViewModel Vm, MainWindow Window)
        CreateWindow()
    {
        var adapter = new RecordingAdapter();
        var window = new TestMainWindow(adapter);
        var vm = new MainWindowViewModel(_core, _core.Translation, _core.AppSettings,
            _core.GallerySettings);
        window.DataContext = vm;
        var switcher = new WindowModeSwitcher(window, adapter);
        return (switcher, adapter, vm, window);
    }

    private readonly record struct Limits(SizeToContent SizeToContent, double MaxWidth, double MaxHeight);

    private sealed class RecordingAdapter : IWindowModeAdapter
    {
        public List<WindowMode> Entered { get; } = [];

        public List<WindowMode> Reentered { get; } = [];

        public List<Limits> LimitsWhenReentered { get; } = [];

        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
            Entered.Add(state.Mode);
            WindowModeSwitcher.SetNativeState(window, state.Mode);
        }

        public void ReenterNativeState(MainWindow window, WindowModeState state)
        {
            Reentered.Add(state.Mode);
            var vm = (MainWindowViewModel)window.DataContext!;
            LimitsWhenReentered.Add(new Limits(window.SizeToContent, vm.WindowMaxWidth.Value,
                vm.WindowMaxHeight.Value));
        }
    }
}
