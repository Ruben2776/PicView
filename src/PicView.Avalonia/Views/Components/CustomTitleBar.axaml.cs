using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Menu;
using PicView.Core.DebugTools;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Views.Components;

public partial class CustomTitleBar : MainTitleBar
{
    private static readonly Thickness TruncatedItemPadding = new(2, 0, 2, 0);
    private static readonly Thickness RegularItemPadding = new(8);

    /// <summary>
    /// The main menu, created the first time it is opened.
    /// </summary>
    private MainMenu? _mainMenu;

    /// <summary>
    /// Follows the main menu's visibility while this titlebar is shown; a titlebar the window swaps out stops.
    /// </summary>
    private IDisposable? _menuSubscription;

    public CustomTitleBar()
    {
        InitializeComponent();
        SharedDropDownMenuButton = DropDownMenuButton;
        SharedSearchButton = SearchButton;
        SharedEditableTitlebar = EditableTitlebar;

        // Click is raised before the button's command opens the menu, so the menu exists by then
        MenuButton.Click += (_, _) => EnsureMainMenu();

        Loaded += (_, _) =>
        {
            InitializeEventHandlers();
        };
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

    private void InitializeEventHandlers()
    {
        if (_menuSubscription is not null || DataContext is not MainWindowViewModel vm ||
            TopLevel.GetTopLevel(this) is not MainWindow mainWindow)
        {
            return;
        }

        _menuSubscription = Observable.EveryValueChanged(vm.TopTitlebarViewModel.IsMainMenuVisible, x => x.Value,
                mainWindow.FrameProvider)
            .Skip(1)
            .Subscribe((Self: this, ViewModel: vm), static (isVisible, state) =>
            {
                var (self, vm) = state;
                if (isVisible)
                {
                    // Overflow buttons if the window is too small
                    if (self.Bounds.Width - self.SearchButton.Bounds.Width - self.CreateTabButton.Bounds.Width <
                        SizeDefaults.MainTitleDropDownBtnBp)
                    {
                        self.OpenTruncatedMenu(vm);
                    }
                    else
                    {
                        self.OpenRegularSizedMenu(vm);
                    }
                }
                else
                {
                    self.ClosedMenu(vm);
                }
            }, DebugHelper.LogError<(CustomTitleBar Self, MainWindowViewModel ViewModel)>(
                nameof(CustomTitleBar), nameof(InitializeEventHandlers)));
    }

    /// <summary>
    /// Creates the main menu in its place beside the menu button, unless it exists already.
    /// </summary>
    private MainMenu EnsureMainMenu()
    {
        if (_mainMenu is not null)
        {
            return _mainMenu;
        }

        _mainMenu = new MainMenu();
        _mainMenu.Closed += (_, _) => CloseMenu();
        TitleBarPanel.Children.Insert(TitleBarPanel.Children.IndexOf(MenuButton), _mainMenu);
        return _mainMenu;
    }

    private void OpenTruncatedMenu(MainWindowViewModel vm)
    {
        // The menu is also opened without the menu button, as from the zoom button
        var mainMenu = EnsureMainMenu();
        mainMenu.OpenFirst();
        vm.TopTitlebarViewModel.IsBtnPanelVisible.Value = false;
        LogoBorder.IsVisible = false;
        CreateTabButton.IsVisible = false;

        vm.TopTitlebarViewModel.MaxItemWidth.Value = Bounds.Width / mainMenu.TopItemCount;
        mainMenu.SetTopItemPadding(TruncatedItemPadding);
    }

    private void OpenRegularSizedMenu(MainWindowViewModel vm)
    {
        var mainMenu = EnsureMainMenu();
        mainMenu.OpenFirst();
        vm.TopTitlebarViewModel.IsBtnPanelVisible.Value = true;
        LogoBorder.IsVisible = true;
        vm.TopTitlebarViewModel.MaxItemWidth.Value = double.NaN;
        CreateTabButton.IsVisible = false;

        mainMenu.SetTopItemPadding(RegularItemPadding);
    }

    private void ClosedMenu(MainWindowViewModel vm)
    {
        _mainMenu?.Close();
        vm.TopTitlebarViewModel.IsBtnPanelVisible.Value = true;
        LogoBorder.IsVisible = true;
        vm.TopTitlebarViewModel.MaxItemWidth.Value = double.NaN;
        DropDownMenuButton.IsVisible = Bounds.Width > SizeDefaults.MainTitleDropDownBtnBp;
        CreateTabButton.IsVisible = true;
    }

    private void CloseMenu()
    {
        _mainMenu?.Close();

        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.TopTitlebarViewModel.CloseMenu();
    }
}
