using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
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
        var (window, titleBar, vm) = CreateShownWindow();

        ClickMenuButton(titleBar);

        var mainMenu = Assert.Single(titleBar.TitleBarPanel.Children.OfType<MainMenu>());
        Assert.True(vm.TopTitlebarViewModel.IsMainMenuVisible.CurrentValue);
        Assert.True(mainMenu.IsVisible);
        Assert.True(mainMenu.FileMenuItem.IsSubMenuOpen);
        Assert.Equal(titleBar.TitleBarPanel.Children.IndexOf(titleBar.MenuButton) - 1,
            titleBar.TitleBarPanel.Children.IndexOf(mainMenu));
        window.Close();
    }

    [AvaloniaFact]
    public void MenuButton_ClickedAgainAfterClosing_ReusesTheMainMenu()
    {
        var (window, titleBar, vm) = CreateShownWindow();
        ClickMenuButton(titleBar);
        var first = Assert.Single(titleBar.TitleBarPanel.Children.OfType<MainMenu>());

        vm.TopTitlebarViewModel.CloseMenu();
        NextFrame();
        ClickMenuButton(titleBar);

        Assert.Same(first, Assert.Single(titleBar.TitleBarPanel.Children.OfType<MainMenu>()));
        Assert.True(first.FileMenuItem.IsSubMenuOpen);
        window.Close();
    }

    [AvaloniaFact]
    public void OpenMenu_WithoutTheMenuButton_CreatesTheMainMenu()
    {
        var (window, titleBar, vm) = CreateShownWindow();

        // As the zoom button and the keys open it
        vm.TopTitlebarViewModel.OpenMenu();
        NextFrame();

        var mainMenu = Assert.Single(titleBar.TitleBarPanel.Children.OfType<MainMenu>());
        Assert.True(mainMenu.FileMenuItem.IsSubMenuOpen);
        window.Close();
    }

    /// <summary>
    /// Clicks the menu button as <see cref="Button"/> does: raises Click, then runs the command it is bound to. A
    /// headless pointer press cannot open the menu's popups.
    /// </summary>
    private static void ClickMenuButton(CustomTitleBar titleBar)
    {
        var button = titleBar.MenuButton;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.NotNull(button.Command);
        button.Command.Execute(button.CommandParameter);
        NextFrame();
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
        var vm = new MainWindowViewModel(_core, _core.Translation, _core.GlobalSettings!, _core.GallerySettings);
        window.DataContext = vm;
        var titleBar = new CustomTitleBar();
        window.SharedTitleBar = titleBar;
        window.Content = titleBar;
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
