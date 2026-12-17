using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Input;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Printing;
using PicView.Avalonia.Services;
using PicView.Core.Config;
using PicView.Core.Sizing;
using PicView.Core.ToolWindows;
using PicView.Core.Update;
using PicView.Core.ViewModels;
using Presenter = PicView.Avalonia.Services.ToolWindows;

namespace PicView.Tests.WindowBehavior;

/// <summary>
/// The Tool Window framework with a stand-in tool: no real Tool Window is on it yet.
/// </summary>
[Collection("Sequential")]
public class ToolWindowsTests
{
    private const SecondaryWindowKind Tool = SecondaryWindowKind.ImageInfo;
    private const SecondaryWindowKind OtherTool = SecondaryWindowKind.Effects;

    private readonly MainWindow _mainWindow;
    private readonly ToolWindowDock _dock = new();
    private readonly Presenter _tools;
    private int _views;
    private int _saves;
    private int _closings;

    public ToolWindowsTests()
    {
        // A Main Window reads its backdrop from the settings as it is made
        SetDefaults();
        _mainWindow = new TestMainWindow(new NoOpModeAdapter(), new ShellProvider())
        {
            Width = 1000,
            Height = 700
        };
        _dock.Children.Add(new Border());
        _mainWindow.Content = _dock;
        _mainWindow.SharedToolDock = _dock;
        // Avalonia refuses to show a window owned by a window that is not visible yet
        _mainWindow.Show();
        Dispatcher.UIThread.RunJobs();
        _tools = _mainWindow.MainWindowInitializer.ToolWindows;
    }

    [AvaloniaFact]
    public async Task OpenAsync_NothingRemembered_OpensWindowedInThePlatformWindow()
    {
        await _tools.OpenAsync(Spec(new Properties()));

        Assert.Equal(ToolWindowMode.Windowed, _tools.ModeOf(Tool));
        var window = Assert.IsType<ShellWindow>(TopLevel.GetTopLevel(_tools.ViewOf(Tool)));
        Assert.Equal("Tool - PicView", window.Title);
        Assert.Empty(_dock.TakenEdges);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task OpenAsync_Twice_CreatesTheViewOnce()
    {
        var properties = new Properties();

        await _tools.OpenAsync(Spec(properties));
        var view = _tools.ViewOf(Tool);
        await _tools.OpenAsync(Spec(properties));

        Assert.Equal(1, _views);
        Assert.Same(view, _tools.ViewOf(Tool));
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task OpenAsync_RememberedFloating_OpensInAnOwnedWindowWithoutDecorations()
    {
        await _tools.OpenAsync(Spec(new Properties { State = ToolWindowMode.Floating }));

        Assert.Equal(ToolWindowMode.Floating, _tools.ModeOf(Tool));
        var window = Assert.IsType<FloatingToolWindow>(TopLevel.GetTopLevel(_tools.ViewOf(Tool)));
        Assert.Same(_mainWindow, window.Owner);
        Assert.Equal(WindowDecorations.None, window.WindowDecorations);
        Assert.False(window.ShowInTaskbar);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task OpenAsync_RememberedFloatingAndMaximized_DoesNotMaximize()
    {
        await _tools.OpenAsync(Spec(new Properties { State = ToolWindowMode.Floating, Maximized = true }));

        var window = Assert.IsType<FloatingToolWindow>(TopLevel.GetTopLevel(_tools.ViewOf(Tool)));
        Assert.Equal(WindowState.Normal, window.WindowState);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task OpenAsync_RememberedDocked_SitsAtItsEdgeAtItsRememberedSize()
    {
        var properties = new Properties
        {
            State = ToolWindowMode.Docked, DockEdge = ToolWindowEdge.Left, DockedSize = 280
        };

        await _tools.OpenAsync(Spec(properties));

        Assert.Equal(ToolWindowMode.Docked, _tools.ModeOf(Tool));
        Assert.Equal(ToolWindowEdge.Left, _tools.EdgeOf(Tool));
        Assert.Equal(ToolWindowEdge.Left, _dock.EdgeOf(_tools.ViewOf(Tool)!));
        Assert.Equal(280, _dock.ReservedWidth.CurrentValue);
        Assert.Same(_mainWindow, TopLevel.GetTopLevel(_tools.ViewOf(Tool)));
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task OpenAsync_RememberedDockedAtATakenEdge_OpensWindowedAndStaysRememberedAsDocked()
    {
        await _tools.OpenAsync(Spec(new Properties { State = ToolWindowMode.Docked, DockEdge = ToolWindowEdge.Right }));
        var properties = new Properties { State = ToolWindowMode.Docked, DockEdge = ToolWindowEdge.Right };
        var savesBefore = _saves;

        await _tools.OpenAsync(Spec(properties, OtherTool));

        Assert.Equal(ToolWindowMode.Windowed, _tools.ModeOf(OtherTool));
        Assert.IsType<ShellWindow>(TopLevel.GetTopLevel(_tools.ViewOf(OtherTool)));
        Assert.Equal(ToolWindowMode.Docked, properties.State);
        Assert.Equal(ToolWindowEdge.Right, properties.DockEdge);
        Assert.Equal(savesBefore, _saves);
        Assert.Equal(ToolWindowMode.Docked, _tools.ModeOf(Tool));
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task OpenAsync_OnOpened_RunsOncePerOpen()
    {
        var opened = 0;
        var spec = Spec(new Properties()) with
        {
            OnOpened = _ =>
            {
                opened++;
                return Task.CompletedTask;
            }
        };

        await _tools.OpenAsync(spec);
        await _tools.OpenAsync(spec);
        await _tools.ChangeStateAsync(Tool, ToolWindowMode.Floating);

        Assert.Equal(1, opened);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task ChangeStateAsync_WindowedToDocked_MovesTheSameViewAndRemembersTheState()
    {
        var properties = new Properties();
        await _tools.OpenAsync(Spec(properties));
        var view = _tools.ViewOf(Tool);
        var window = (Window)TopLevel.GetTopLevel(view)!;

        var changed = await _tools.ChangeStateAsync(Tool, ToolWindowMode.Docked, ToolWindowEdge.Left);

        Assert.True(changed);
        Assert.Same(view, _tools.ViewOf(Tool));
        Assert.Equal(1, _views);
        Assert.Equal(ToolWindowEdge.Left, _dock.EdgeOf(view!));
        Assert.False(window.IsVisible);
        Assert.True(_tools.IsOpen(Tool));
        Assert.Equal(0, _closings);
        Assert.Equal(ToolWindowMode.Docked, properties.State);
        Assert.Equal(ToolWindowEdge.Left, properties.DockEdge);
        Assert.True(_saves > 0);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task ChangeStateAsync_DockedToFloating_LeavesTheEdgeAndRemembersItsDockedSize()
    {
        var properties = new Properties
        {
            State = ToolWindowMode.Docked, DockEdge = ToolWindowEdge.Right, DockedSize = 310
        };
        await _tools.OpenAsync(Spec(properties));
        var view = _tools.ViewOf(Tool);

        var changed = await _tools.ChangeStateAsync(Tool, ToolWindowMode.Floating);

        Assert.True(changed);
        Assert.Empty(_dock.TakenEdges);
        Assert.Equal(0, _dock.ReservedWidth.CurrentValue);
        Assert.IsType<FloatingToolWindow>(TopLevel.GetTopLevel(view));
        Assert.Equal(ToolWindowMode.Floating, properties.State);
        // Kept for the next time it docks
        Assert.Equal(ToolWindowEdge.Right, properties.DockEdge);
        Assert.Equal(310, properties.DockedSize);
        Assert.Equal(0, _closings);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task ChangeStateAsync_EachState_SetsOnlyItsPseudoClassOnTheView()
    {
        string[] all =
        [
            Presenter.WindowedPseudoClass, Presenter.FloatingPseudoClass, Presenter.DockedRightPseudoClass,
            Presenter.DockedLeftPseudoClass
        ];
        await _tools.OpenAsync(Spec(new Properties()));
        var view = _tools.ViewOf(Tool)!;

        void AssertOnly(string expected)
        {
            foreach (var pseudoClass in all)
            {
                Assert.Equal(pseudoClass == expected, view.Classes.Contains(pseudoClass));
            }
        }

        AssertOnly(Presenter.WindowedPseudoClass);
        await _tools.ChangeStateAsync(Tool, ToolWindowMode.Floating);
        AssertOnly(Presenter.FloatingPseudoClass);
        await _tools.ChangeStateAsync(Tool, ToolWindowMode.Docked, ToolWindowEdge.Right);
        AssertOnly(Presenter.DockedRightPseudoClass);
        await _tools.ChangeStateAsync(Tool, ToolWindowMode.Docked, ToolWindowEdge.Left);
        AssertOnly(Presenter.DockedLeftPseudoClass);
        await _tools.ChangeStateAsync(Tool, ToolWindowMode.Windowed);
        AssertOnly(Presenter.WindowedPseudoClass);

        await _tools.CloseAsync(Tool);
        Dispatcher.UIThread.RunJobs();
        AssertOnly(string.Empty);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task ChangeStateAsync_FloatingToWindowed_OpensWhereTheFloatingWindowWas()
    {
        var properties = new Properties { State = ToolWindowMode.Floating };
        await _tools.OpenAsync(Spec(properties));
        var floating = (Window)TopLevel.GetTopLevel(_tools.ViewOf(Tool))!;
        floating.Position = new PixelPoint(140, 90);

        await _tools.ChangeStateAsync(Tool, ToolWindowMode.Windowed);

        var windowed = Assert.IsType<ShellWindow>(TopLevel.GetTopLevel(_tools.ViewOf(Tool)));
        Assert.Equal(new PixelPoint(140, 90), windowed.Position);
        Assert.Equal(ToolWindowMode.Windowed, properties.State);
        Assert.Equal(0, _closings);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task ChangeStateAsync_DockedToAnotherEdge_MovesIt()
    {
        var properties = new Properties { State = ToolWindowMode.Docked, DockEdge = ToolWindowEdge.Left };
        await _tools.OpenAsync(Spec(properties));

        var changed = await _tools.ChangeStateAsync(Tool, ToolWindowMode.Docked, ToolWindowEdge.Right);

        Assert.True(changed);
        Assert.Equal(ToolWindowEdge.Right, _tools.EdgeOf(Tool));
        Assert.Equal(ToolWindowEdge.Right, properties.DockEdge);
        Assert.Single(_dock.TakenEdges);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task ChangeStateAsync_ToATakenEdge_IsRefusedAndChangesNothing()
    {
        await _tools.OpenAsync(Spec(new Properties { State = ToolWindowMode.Docked, DockEdge = ToolWindowEdge.Right }));
        var properties = new Properties();
        await _tools.OpenAsync(Spec(properties, OtherTool));
        var window = TopLevel.GetTopLevel(_tools.ViewOf(OtherTool));

        var changed = await _tools.ChangeStateAsync(OtherTool, ToolWindowMode.Docked, ToolWindowEdge.Right);

        Assert.False(changed);
        Assert.Equal(ToolWindowMode.Windowed, _tools.ModeOf(OtherTool));
        Assert.Same(window, TopLevel.GetTopLevel(_tools.ViewOf(OtherTool)));
        Assert.Equal(ToolWindowMode.Windowed, properties.State);
        Assert.Equal(ToolWindowEdge.Right, _tools.EdgeOf(Tool));
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task ChangeStateAsync_SameToolInAnotherMainWindow_StaysAsItIs()
    {
        var other = new TestMainWindow(new NoOpModeAdapter(), new ShellProvider());
        var otherDock = new ToolWindowDock();
        otherDock.Children.Add(new Border());
        other.Content = otherDock;
        other.SharedToolDock = otherDock;
        other.Show();
        // The one config both windows' tools open from
        var properties = new Properties();
        await _tools.OpenAsync(Spec(properties));
        await other.MainWindowInitializer.ToolWindows.OpenAsync(Spec(properties));

        await _tools.ChangeStateAsync(Tool, ToolWindowMode.Docked, ToolWindowEdge.Right);

        Assert.Equal(ToolWindowMode.Docked, _tools.ModeOf(Tool));
        Assert.Equal(ToolWindowMode.Windowed, other.MainWindowInitializer.ToolWindows.ModeOf(Tool));
        Assert.Empty(otherDock.TakenEdges);
        other.Close();
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task CloseAsync_Docked_ClosesOnceFreesTheEdgeAndRemembersItsSize()
    {
        var properties = new Properties
        {
            State = ToolWindowMode.Docked, DockEdge = ToolWindowEdge.Right, DockedSize = 300
        };
        await _tools.OpenAsync(Spec(properties));
        properties.DockedSize = null;

        await _tools.CloseAsync(Tool);

        Assert.False(_tools.IsOpen(Tool));
        Assert.Equal(1, _closings);
        Assert.Empty(_dock.TakenEdges);
        Assert.Equal(300, properties.DockedSize);
        Assert.Equal(ToolWindowMode.Docked, properties.State);
        Assert.True(_saves > 0);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task CloseAsync_Floating_ClosesItsWindowAndTheToolOnce()
    {
        await _tools.OpenAsync(Spec(new Properties { State = ToolWindowMode.Floating }));
        var window = (Window)TopLevel.GetTopLevel(_tools.ViewOf(Tool))!;

        await _tools.CloseAsync(Tool);

        Assert.False(_tools.IsOpen(Tool));
        Assert.False(window.IsVisible);
        Assert.Equal(1, _closings);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task WindowedWindowClosedByTheUser_ClosesTheToolOnce()
    {
        await _tools.OpenAsync(Spec(new Properties()));
        var window = (Window)TopLevel.GetTopLevel(_tools.ViewOf(Tool))!;

        window.Close();

        Assert.False(_tools.IsOpen(Tool));
        Assert.Equal(1, _closings);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task AfterChangingState_ClosingTheTool_RunsOnClosingOnce()
    {
        await _tools.OpenAsync(Spec(new Properties()));
        await _tools.ChangeStateAsync(Tool, ToolWindowMode.Floating);
        await _tools.ChangeStateAsync(Tool, ToolWindowMode.Docked, ToolWindowEdge.Left);
        await _tools.ChangeStateAsync(Tool, ToolWindowMode.Windowed);
        Assert.Equal(0, _closings);

        await _tools.CloseAsync(Tool);

        Assert.Equal(1, _closings);
        Assert.Equal(1, _views);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task CloseToolWindows_AsTheMainWindowCloses_ClosesDockedAndFloatingTools()
    {
        await _tools.OpenAsync(Spec(new Properties { State = ToolWindowMode.Docked, DockEdge = ToolWindowEdge.Left }));
        await _tools.OpenAsync(Spec(new Properties { State = ToolWindowMode.Floating }, OtherTool));

        _mainWindow.MainWindowInitializer.CloseToolWindows();

        Assert.False(_tools.IsOpen(Tool));
        Assert.False(_tools.IsOpen(OtherTool));
        Assert.Equal(2, _closings);
        Assert.Empty(_dock.TakenEdges);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task OnStateChanged_TellsTheStateAsTheToolOpensAndMoves()
    {
        var states = new List<ToolWindowState>();
        var spec = Spec(new Properties()) with { OnStateChanged = states.Add };

        await _tools.OpenAsync(spec);
        await _tools.ChangeStateAsync(Tool, ToolWindowMode.Docked, ToolWindowEdge.Left);
        await _tools.ChangeStateAsync(Tool, ToolWindowMode.Floating);

        Assert.Equal([ToolWindowState.Windowed, ToolWindowState.DockedLeft, ToolWindowState.Floating], states);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task DockedWithADockedWidth_KeepsTheMainWindowWideEnoughForItsMinimum()
    {
        var spec = Spec(new Properties { State = ToolWindowMode.Docked, DockEdge = ToolWindowEdge.Right }) with
        {
            DockedWidth = new DockedWidth(1000, 950)
        };

        await _tools.OpenAsync(spec);
        Dispatcher.UIThread.RunJobs();

        // Its minimum, its edge line and the image's least room
        var least = 950 + ToolWindowDock.EdgeLineThickness + 100;
        Assert.Equal(least, _mainWindow.MinWidth);
        Assert.True(_mainWindow.Width >= least);
        Assert.Equal(950 + ToolWindowDock.EdgeLineThickness, _dock.ReservedWidth.CurrentValue, precision: 6);

        await _tools.CloseAsync(Tool);

        Assert.Equal(SizeDefaults.WindowMinSize, _mainWindow.MinWidth);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task KeyDown_EscapeWithFocusInADockedTool_ClosesItAndKeepsTheMainWindowOpen()
    {
        var inner = new TextBox();
        var spec = Spec(new Properties { State = ToolWindowMode.Docked, DockEdge = ToolWindowEdge.Right }) with
        {
            CreateView = () => new Border { Child = inner }
        };
        await _tools.OpenAsync(spec);
        Dispatcher.UIThread.RunJobs();

        var handled = _tools.KeyDown(new Keybind(Key.Escape), inner);
        Dispatcher.UIThread.RunJobs();

        Assert.True(handled);
        Assert.False(_tools.IsOpen(Tool));
        Assert.Equal(1, _closings);
        Assert.True(_mainWindow.KeybindRouter.IsIgnoredUntilReleased(Key.Escape));
        Assert.True(_mainWindow.IsVisible);
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task KeyDown_EscapeWithFocusInAPopUpInADockedTool_LeavesTheToolOpen()
    {
        var inner = await OpenDockedToolWithPopUp();

        var handled = _tools.KeyDown(new Keybind(Key.Escape), inner);
        Dispatcher.UIThread.RunJobs();

        Assert.True(handled);
        Assert.True(_tools.IsOpen(Tool));
        Assert.Equal(0, _closings);
        _mainWindow.Close();
    }

    [AvaloniaTheory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Down)]
    [InlineData(Key.Right)]
    [InlineData(Key.A)]
    public async Task KeyDown_AnyKeyWithFocusInAPopUpInADockedTool_IsTheTools(Key key)
    {
        var inner = await OpenDockedToolWithPopUp();

        Assert.True(_tools.KeyDown(new Keybind(key), inner));
        _mainWindow.Close();
    }

    // A pop-up over a Docked tool, such as Image Info's date and time picker, with a button in it
    private async Task<Button> OpenDockedToolWithPopUp()
    {
        var inner = new Button();
        var spec = Spec(new Properties { State = ToolWindowMode.Docked, DockEdge = ToolWindowEdge.Right }) with
        {
            CreateView = () => new Panel { Children = { new TestPopUp { Content = inner } } }
        };
        await _tools.OpenAsync(spec);
        Dispatcher.UIThread.RunJobs();
        return inner;
    }

    private sealed class TestPopUp : AnimatedPopUp;

    [AvaloniaFact]
    public async Task KeyDown_TypingInADockedToolsTextBox_IsTheToolsAndElsewhereTheMainWindows()
    {
        var inner = new TextBox();
        var button = new Button();
        var spec = Spec(new Properties { State = ToolWindowMode.Docked, DockEdge = ToolWindowEdge.Right }) with
        {
            CreateView = () => new StackPanel { Children = { inner, button } }
        };
        await _tools.OpenAsync(spec);
        Dispatcher.UIThread.RunJobs();

        Assert.True(_tools.KeyDown(new Keybind(Key.A), inner));
        Assert.False(_tools.KeyDown(new Keybind(Key.A), button));
        Assert.False(_tools.KeyDown(new Keybind(Key.A), _mainWindow));
        Assert.False(_tools.KeyDown(new Keybind(Key.Escape), _mainWindow));
        Assert.True(_tools.IsOpen(Tool));
        _mainWindow.Close();
    }

    [AvaloniaFact]
    public async Task OpenAsync_WindowedWindowIsNoShell_Throws()
    {
        var spec = Spec(new Properties()) with { CreateWindowed = _ => new Window() };

        await Assert.ThrowsAsync<InvalidOperationException>(() => _tools.OpenAsync(spec));
        _mainWindow.Close();
    }

    private ToolWindowSpec Spec(Properties properties, SecondaryWindowKind kind = Tool) =>
        new(kind,
            () =>
            {
                _views++;
                return new Border { Width = 200, Height = 150 };
            },
            provider => provider.CreateImageInfoWindow(null!),
            properties,
            () =>
            {
                _saves++;
                return Task.CompletedTask;
            })
        {
            Title = "Tool - PicView",
            OnClosing = _ =>
            {
                _closings++;
                return Task.CompletedTask;
            }
        };

    private sealed class Properties : RememberedToolWindowProperties;

    // A platform's Tool Window: a window with a title bar that shows the tool's view below it
    private sealed class ShellWindow : Window, IToolWindowShell
    {
        public Control? ToolView
        {
            get => Content as Control;
            set => Content = value;
        }
    }

    private sealed class NoOpModeAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
        }
    }

    private sealed class ShellProvider : IWindowProvider
    {
        public MainWindow CreateMainWindow(TabViewModel? firstTab = null, WindowSettings? windowSettings = null) => throw new NotSupportedException();
        public IWindowModeAdapter CreateWindowModeAdapter() => throw new NotSupportedException();
        public Window CreateAboutWindow() => new();
        public Window CreateBatchResizeWindow() => new();
        public Window CreateFileAssociationsWindow() => new();
        public Window CreateCropWindow(MainWindowViewModel vm) => new ShellWindow();
        public Window CreateEffectsWindow(MainWindowViewModel vm) => new ShellWindow();
        public Window CreateImageInfoWindow(MainWindowViewModel vm) => new ShellWindow();
        public Window CreateKeybindingsWindow() => new();
        public Window CreateSettingsWindow(SettingsWindowConfig config) => new();
        public Window CreateSingleImageResizeWindow(MainWindowViewModel vm) => new ShellWindow();
        public Window CreatePrintPreviewWindow() => new ShellWindow();

        public ISystemPrinters CreateSystemPrinters() => throw new NotSupportedException();

        public Task HandlePlatformUpdate(UpdateInfo updateInfo, string tempPath) => Task.CompletedTask;
    }
}
