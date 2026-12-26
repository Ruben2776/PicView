using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Views.Components;
using PicView.Avalonia.Views.Menu;
using PicView.Avalonia.Views.UC.Interactable;
using PicView.Core.Models;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using PicView.Tests.Config;
using PicView.Tests.WindowBehavior;

namespace PicView.Tests.Views;

/// <summary>
/// The simple titlebar of Windows and Linux: the logo, the centered title and the window buttons, and nothing else.
/// </summary>
[Collection("Sequential")]
public class SimpleTitleBarTests
{
    public SimpleTitleBarTests()
    {
        SetDefaults();
    }

    private static MainWindowViewModel NewViewModel()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        return new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
    }

    [AvaloniaFact]
    public void SimpleTitleBar_IsSimple_AndHasNoMenuOrSearchButtons()
    {
        var titleBar = new SimpleTitleBar { DataContext = NewViewModel() };

        Assert.True(titleBar.IsSimple);
        Assert.Null(titleBar.SharedDropDownMenuButton);
        Assert.Null(titleBar.SharedSearchButton);
        Assert.NotNull(titleBar.SharedEditableTitlebar);
        Assert.Same(titleBar.FindControl<EditableTitlebar>("EditableTitlebar"), titleBar.SharedEditableTitlebar);
        Assert.Null(titleBar.FindControl<Control>("MenuButton"));
        Assert.Null(titleBar.FindControl<Control>("SearchButton"));
        Assert.Null(titleBar.FindControl<Control>("CreateTabButton"));
        Assert.Null(titleBar.FindControl<Control>("DropDownMenuButton"));
        Assert.NotNull(titleBar.FindControl<Control>("MinimizeButton"));
        Assert.NotNull(titleBar.FindControl<Control>("FullscreenButton"));
        Assert.NotNull(titleBar.FindControl<Control>("CloseButton"));
    }

    [AvaloniaFact]
    public void CustomTitleBar_IsNotSimple()
    {
        Assert.False(new CustomTitleBar().IsSimple);
    }

    // Review Focus 5
    [AvaloniaFact]
    public void SimpleTitleBar_HidesWithTheInterface()
    {
        var vm = NewViewModel();
        var titleBar = new SimpleTitleBar { DataContext = vm };
        var window = new Window { Width = 600, Height = 200, Content = titleBar };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.True(titleBar.IsVisible);

            vm.WindowSettings.ShowInterface.Value = false;
            Dispatcher.UIThread.RunJobs();

            Assert.False(titleBar.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    // Review Focus 2
    [AvaloniaFact]
    public void SimpleTitleBar_ShowsTheMainMenu_WhenOpenedByShortcut()
    {
        var vm = NewViewModel();
        var titleBar = new SimpleTitleBar();
        var window = ShowInMainWindow(vm, titleBar);
        try
        {
            vm.TopTitlebarViewModel.ToggleMenu();
            Dispatcher.UIThread.RunJobs();

            var menu = titleBar.GetVisualDescendants().OfType<MainMenu>().SingleOrDefault();
            Assert.NotNull(menu);
            Assert.True(menu.IsVisible);

            vm.TopTitlebarViewModel.ToggleMenu();
            Dispatcher.UIThread.RunJobs();

            Assert.False(menu.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    // Review Focus 1
    [AvaloniaFact]
    public void PointerPress_WithNoDropDownMenu_DoesNotThrow()
    {
        var vm = NewViewModel();
        var titleBar = new SimpleTitleBar();
        var window = ShowInMainWindow(vm, titleBar);
        try
        {
            Assert.Null(window.UIHelper.GetDropDownMenu);
            var presses = 0;
            titleBar.PointerPressed += (_, _) => presses++;

            var pointer = new global::Avalonia.Input.Pointer(global::Avalonia.Input.Pointer.GetNextFreeId(), PointerType.Mouse, true);
            titleBar.RaiseEvent(new PointerPressedEventArgs(titleBar, pointer, window, new Point(120, 10), 0,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                KeyModifiers.None));
            Dispatcher.UIThread.RunJobs();

            // The press reached the titlebar, so its drag handler ran with no drop-down menu
            Assert.Equal(1, presses);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void LongTitle_IsShortened_AndKeepsTheWindowButtonsInside()
    {
        var vm = NewViewModel();
        var titleBar = new SimpleTitleBar();
        var window = ShowInMainWindow(vm, titleBar);
        try
        {
            var title = titleBar.SharedEditableTitlebar!.FindControl<TextBlock>("TextBlock")!;
            title.Text = new string('W', 200);
            Dispatcher.UIThread.RunJobs();

            var buttons = titleBar.FindControl<Control>("WinBtnPanel")!;
            var close = titleBar.FindControl<Control>("CloseButton")!;
            var buttonsLeft = buttons.TranslatePoint(new Point(0, 0), window)!.Value.X;
            var closeRight = close.TranslatePoint(new Point(close.Bounds.Width, 0), window)!.Value.X;
            var titleRight = title.TranslatePoint(new Point(title.Bounds.Width, 0), window)!.Value.X;
            Assert.True(closeRight <= window.Bounds.Width + 0.5, $"Close ends at {closeRight}");
            Assert.True(titleRight <= buttonsLeft + 0.5, $"The title ends at {titleRight}, the buttons start at {buttonsLeft}");
        }
        finally
        {
            window.Close();
        }
    }

    // A narrow window opens the main menu shortened, with the window buttons hidden, so no item lies under Close
    [AvaloniaFact]
    public void NarrowWindow_MainMenu_HidesTheWindowButtons_AndShrinksItsItems()
    {
        var vm = NewViewModel();
        var titleBar = new SimpleTitleBar();
        // The menu's text comes from the language, which tests leave empty, so the bar is narrower than the bare menu
        var window = ShowInMainWindow(vm, titleBar, width: 200);
        try
        {
            var buttons = titleBar.FindControl<Control>("WinBtnPanel")!;
            vm.TopTitlebarViewModel.ToggleMenu();
            Dispatcher.UIThread.RunJobs();

            var menu = titleBar.GetVisualDescendants().OfType<MainMenu>().Single();
            Assert.False(buttons.IsVisible);
            Assert.Equal(titleBar.Bounds.Width / menu.TopItemCount, vm.TopTitlebarViewModel.MaxItemWidth.Value, 3);

            vm.TopTitlebarViewModel.ToggleMenu();
            Dispatcher.UIThread.RunJobs();

            Assert.True(buttons.IsVisible);
            Assert.True(double.IsNaN(vm.TopTitlebarViewModel.MaxItemWidth.Value));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// Shows <paramref name="titleBar"/> in a main window, on a layer that gives the main menu's popups an overlay
    /// to open in, as headless has no native popup host.
    /// </summary>
    private static TestMainWindow ShowInMainWindow(MainWindowViewModel vm, MainTitleBar titleBar, double width = 600)
    {
        var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = titleBar };
        typeof(VisualLayerManager)
            .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(layers, true);
        var window = new TestMainWindow(new NoOpModeAdapter())
        {
            Width = width, Height = 200, DataContext = vm, Content = layers
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private sealed class NoOpModeAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
        }
    }
}
