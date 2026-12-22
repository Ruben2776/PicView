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
    private static readonly Thickness TruncatedItemPadding = new(2, 0, 2, 0);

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
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        var titlebar = vm.TopTitlebarViewModel;
        if (!isVisible)
        {
            _mainMenu?.Close();
            titlebar.IsBtnPanelVisible.Value = true;
            titlebar.MaxItemWidth.Value = double.NaN;
            LogoBorder.IsVisible = true;
            return;
        }

        if (_mainMenu is null)
        {
            _mainMenu = new MainMenu();
            _mainMenu.Closed += (_, _) => CloseMenu();
            LeftPanel.Children.Add(_mainMenu);
        }

        // A menu that does not fit beside the logo and the window buttons takes the whole bar, its items shortened,
        // as the standard titlebar's does, so none of them lies under the window buttons
        titlebar.MaxItemWidth.Value = double.NaN;
        _mainMenu.SetTopItemPadding(MenuItemPadding);
        // A menu just added has no laid-out items yet; the row it sits in gives it all the width it asks for
        UpdateLayout();
        var fits = LogoBorder.Bounds.Width + _mainMenu.DesiredSize.Width + WinBtnPanel.Bounds.Width <= Bounds.Width;
        titlebar.IsBtnPanelVisible.Value = fits;
        LogoBorder.IsVisible = fits;
        if (!fits)
        {
            titlebar.MaxItemWidth.Value = Bounds.Width / _mainMenu.TopItemCount;
            _mainMenu.SetTopItemPadding(TruncatedItemPadding);
        }

        _mainMenu.OpenFirst();
    }

    private void CloseMenu()
    {
        _mainMenu?.Close();
        (DataContext as MainWindowViewModel)?.TopTitlebarViewModel.CloseMenu();
    }
}
