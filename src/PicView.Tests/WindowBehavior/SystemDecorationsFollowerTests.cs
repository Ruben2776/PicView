using Avalonia.Controls;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.SettingsManagement;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;

namespace PicView.Tests.WindowBehavior;

[Collection("Sequential")]
public class SystemDecorationsFollowerTests
{
    private readonly CoreViewModel _core;

    public SystemDecorationsFollowerTests()
    {
        SetDefaults();
        TranslationManager.Init();
        _core = new CoreViewModel(null, _ => new ImageModel());
    }

    [Theory]
    [InlineData(true, WindowMode.Normal, false)]
    [InlineData(false, WindowMode.Normal, true)]
    [InlineData(false, WindowMode.Maximized, true)]
    [InlineData(false, WindowMode.Fullscreen, false)]
    [InlineData(true, WindowMode.Fullscreen, false)]
    public void AreHidden_FollowsTheInterfaceOutsideFullscreen(bool showInterface, WindowMode shownMode, bool expected) =>
        Assert.Equal(expected, SystemDecorationsFollower.AreHidden(showInterface, shownMode));

    [AvaloniaFact]
    public async Task ToggleInterface_Hiding_TurnsTheDecorationsOff()
    {
        var (window, vm, _) = CreateWindow();
        Assert.Equal(WindowDecorations.Full, window.WindowDecorations);

        await ToggleHelper.ToggleInterface(vm);

        Assert.False(vm.IsUIShown.Value);
        Assert.Equal(WindowDecorations.None, window.WindowDecorations);
    }

    [AvaloniaFact]
    public async Task ToggleInterface_Restoring_GivesTheDecorationsBack()
    {
        var (window, vm, _) = CreateWindow();

        await ToggleHelper.ToggleInterface(vm);
        await ToggleHelper.ToggleInterface(vm);

        Assert.True(vm.IsUIShown.Value);
        Assert.Equal(WindowDecorations.Full, window.WindowDecorations);
    }

    [AvaloniaFact]
    public async Task ToggleInterface_Restoring_GivesBackTheWindowsOwnDecorations()
    {
        var (window, vm, _) = CreateWindow();
        window.WindowDecorations = WindowDecorations.BorderOnly;

        await ToggleHelper.ToggleInterface(vm);
        Assert.Equal(WindowDecorations.None, window.WindowDecorations);
        await ToggleHelper.ToggleInterface(vm);

        Assert.Equal(WindowDecorations.BorderOnly, window.WindowDecorations);
    }

    [AvaloniaFact]
    public void Startup_InterfaceAlreadyHidden_OpensWithoutDecorations()
    {
        Settings.UIProperties.ShowInterface = false;

        var (window, _, _) = CreateWindow();

        Assert.Equal(WindowDecorations.None, window.WindowDecorations);
    }

    [AvaloniaFact]
    public async Task Fullscreen_InterfaceHidden_KeepsTheDecorationsAndHidesThemAgainOnLeaving()
    {
        var (window, vm, switcher) = CreateWindow();
        await ToggleHelper.ToggleInterface(vm);

        switcher.ToggleFullscreen();
        Assert.Equal(WindowDecorations.Full, window.WindowDecorations);

        switcher.ToggleFullscreen();
        Assert.Equal(WindowDecorations.None, window.WindowDecorations);
    }

    [AvaloniaFact]
    public async Task Maximized_InterfaceHidden_TurnsTheDecorationsOff()
    {
        var (window, vm, switcher) = CreateWindow();

        switcher.ToggleMaximized();
        await ToggleHelper.ToggleInterface(vm);

        Assert.Equal(WindowDecorations.None, window.WindowDecorations);
    }

    [AvaloniaFact]
    public async Task DataContextChanged_GivesTheOldWindowsDecorationsBack()
    {
        var (window, vm, _) = CreateWindow();
        await ToggleHelper.ToggleInterface(vm);

        window.DataContext = null;

        Assert.Equal(WindowDecorations.Full, window.WindowDecorations);
    }

    private (MainWindow Window, MainWindowViewModel Vm, WindowModeSwitcher Switcher) CreateWindow()
    {
        var adapter = new NoOpAdapter();
        var window = new TestMainWindow(adapter);
        var vm = new MainWindowViewModel(_core, _core.Translation, _core.GlobalSettings!, _core.GallerySettings);
        window.DataContext = vm;
        return (window, vm, new WindowModeSwitcher(window, adapter));
    }

    private sealed class NoOpAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
        }
    }
}
