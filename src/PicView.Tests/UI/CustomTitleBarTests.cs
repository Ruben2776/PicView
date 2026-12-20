using System.Collections.Concurrent;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Views.Components;
using PicView.Avalonia.Views.Menu;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using PicView.Tests.Navigation;
using PicView.Tests.WindowBehavior;

namespace PicView.Tests.UI;

[Collection("Sequential")]
public class CustomTitleBarTests
{
    private readonly CoreViewModel _core;

    public CustomTitleBarTests()
    {
        SetDefaults();
        TranslationManager.Init();
        Settings.WindowProperties.AutoFit = false;
        _core = new CoreViewModel(null, _ => new ImageModel());
    }

    [AvaloniaFact]
    public void TitleBar_BeforeTheMenuButtonIsClicked_HasNoMainMenu()
    {
        var (window, titleBar, _) = CreateShownWindow();

        Assert.Empty(titleBar.TitleBarPanel.Children.OfType<MainMenu>());
        window.Close();
    }

    [AvaloniaFact]
    public void MenuButton_Clicked_CreatesTheMainMenuAndOpensItsFileItem()
    {
        var errors = new ConcurrentQueue<Exception>();
        using var recording = TabFixture.RecordUnhandled(errors);
        var (window, titleBar, vm) = CreateShownWindow();

        ClickMenuButton(window, titleBar);

        var mainMenu = Assert.Single(titleBar.TitleBarPanel.Children.OfType<MainMenu>());
        Assert.True(vm.TopTitlebarViewModel.IsMainMenuVisible.CurrentValue);
        Assert.True(mainMenu.IsVisible);
        AssertFileMenuOpen(mainMenu, errors);
        Assert.Equal(titleBar.TitleBarPanel.Children.IndexOf(titleBar.MenuButton) - 1,
            titleBar.TitleBarPanel.Children.IndexOf(mainMenu));
        window.Close();
    }

    [AvaloniaFact]
    public void MenuButton_ClickedAgainAfterClosing_ReusesTheMainMenu()
    {
        var errors = new ConcurrentQueue<Exception>();
        using var recording = TabFixture.RecordUnhandled(errors);
        var (window, titleBar, vm) = CreateShownWindow();
        ClickMenuButton(window, titleBar);
        var first = Assert.Single(titleBar.TitleBarPanel.Children.OfType<MainMenu>());

        AssertFileMenuOpen(first, errors);
        vm.TopTitlebarViewModel.CloseMenu();
        NextFrame();
        Assert.False(first.IsEffectivelyVisible);
        ClickMenuButton(window, titleBar);

        Assert.Same(first, Assert.Single(titleBar.TitleBarPanel.Children.OfType<MainMenu>()));
        AssertFileMenuOpen(first, errors);
        window.Close();
    }

    [AvaloniaFact]
    public void OpenMenu_WithoutTheMenuButton_CreatesTheMainMenu()
    {
        var errors = new ConcurrentQueue<Exception>();
        using var recording = TabFixture.RecordUnhandled(errors);
        var (window, titleBar, vm) = CreateShownWindow();

        // As the zoom button and the keys open it
        vm.TopTitlebarViewModel.OpenMenu();
        NextFrame();

        var mainMenu = Assert.Single(titleBar.TitleBarPanel.Children.OfType<MainMenu>());
        AssertFileMenuOpen(mainMenu, errors);
        window.Close();
    }

    private static void ClickMenuButton(MainWindow window, CustomTitleBar titleBar)
    {
        var button = titleBar.MenuButton;
        Assert.True(button.IsEffectivelyEnabled);
        var center = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        NextFrame();
    }

    private static void AssertFileMenuOpen(MainMenu menu, ConcurrentQueue<Exception> errors)
    {
        Assert.Empty(errors);
        Assert.True(menu.FileMenuItem.IsSubMenuOpen);
        var open = Assert.IsAssignableFrom<MenuItem>(menu.FileMenuItem.Items[0]);
        Assert.True(open.IsLoaded);
        Assert.True(open.IsEffectivelyVisible);
        Assert.True(open.Bounds.Width > 0);
    }

    private static void NextFrame()
    {
        Dispatcher.UIThread.RunJobs();
        // The title bar follows the menu's visibility on each frame, and headless frames otherwise come on a timer
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private (MainWindow Window, CustomTitleBar TitleBar, MainWindowViewModel Vm) CreateShownWindow()
    {
        var window = new TestMainWindow(new NativeStateAdapter());
        var vm = new MainWindowViewModel(_core, _core.Translation, _core.AppSettings, _core.GallerySettings);
        window.DataContext = vm;
        var titleBar = new CustomTitleBar();
        window.SharedTitleBar = titleBar;
        // Headless has no native popup host. Give the File submenu a real overlay to open in.
        var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = titleBar };
        typeof(VisualLayerManager)
            .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(layers, true);
        window.Content = layers;
        window.Width = 800;
        window.Height = 600;
        window.Show();
        NextFrame();
        return (window, titleBar, vm);
    }

    private sealed class NativeStateAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state) =>
            WindowModeSwitcher.SetNativeState(window, state.Mode);
    }
}
