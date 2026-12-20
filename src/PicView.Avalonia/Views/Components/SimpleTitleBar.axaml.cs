using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Menu;
using PicView.Core.DebugTools;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Views.Components;

/// <summary>
/// The simple titlebar of Windows and Linux: the logo, the title centered across the whole bar and the window
/// buttons, with no menu, search, new-tab or drop-down button. The main menu still opens here from its shortcut.
/// </summary>
public partial class SimpleTitleBar : MainTitleBar
{
    private static readonly Thickness MenuItemPadding = new(8);

    /// <summary>
    /// The main menu, created the first time it is opened.
    /// </summary>
    private MainMenu? _mainMenu;

    private IDisposable? _menuSubscription;

    public SimpleTitleBar()
    {
        InitializeComponent();
        IsSimple = true;
        SharedEditableTitlebar = EditableTitlebar;

        Loaded += (_, _) => FollowMainMenu();
        Unloaded += (_, _) =>
        {
            _menuSubscription?.Dispose();
            _menuSubscription = null;
        };

        if (OperatingSystem.IsWindows() && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            // Setting this allows hovering over the buttons on Win11 to show the window resize options
            WindowDecorationProperties.SetElementRole(FullscreenButton, WindowDecorationsElementRole.MaximizeButton);
        }
    }

    private void FollowMainMenu()
    {
        if (_menuSubscription is not null || DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        _menuSubscription = vm.TopTitlebarViewModel.IsMainMenuVisible
            .Skip(1)
            .Subscribe(this, static (isVisible, self) => Dispatcher.UIThread.Post(() => self.ShowMainMenu(isVisible)),
                static (result, _) =>
                {
                    if (result is { IsFailure: true, Exception: not null })
                    {
                        DebugHelper.LogDebug(nameof(SimpleTitleBar), nameof(FollowMainMenu), result.Exception);
                    }
                });
    }

    private void ShowMainMenu(bool isVisible)
    {
        if (!isVisible)
        {
            _mainMenu?.Close();
            return;
        }

        if (_mainMenu is null)
        {
            _mainMenu = new MainMenu();
            _mainMenu.Closed += (_, _) => CloseMenu();
            LeftPanel.Children.Add(_mainMenu);
        }

        _mainMenu.SetTopItemPadding(MenuItemPadding);
        _mainMenu.OpenFirst();
    }

    private void CloseMenu()
    {
        _mainMenu?.Close();
        (DataContext as MainWindowViewModel)?.TopTitlebarViewModel.CloseMenu();
    }
}
