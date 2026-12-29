using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Views.Components;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.Config;
using PicView.Core.IPlatform;
using PicView.Core.Models;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using PicView.Tests.Navigation;
using BottomBar = PicView.Avalonia.Views.Components.BottomBar;

namespace PicView.Tests.WindowBehavior;

/// <summary>
/// The cursor stays on the toolbar button whose click resized an AutoFit window.
/// </summary>
[Collection("Sequential")]
public class SetCursorOnButtonTests
{
    public SetCursorOnButtonTests()
    {
        SetDefaults();
    }

    [AvaloniaTheory]
    [InlineData(ToolbarButtonIds.Previous)]
    [InlineData(ToolbarButtonIds.Next)]
    [InlineData(ToolbarButtonIds.SmallPrevious)]
    [InlineData(ToolbarButtonIds.SmallNext)]
    [InlineData("Previous10")]
    [InlineData(ToolbarButtonIds.Next100)]
    [InlineData(ToolbarButtonIds.Last)]
    [InlineData(ToolbarButtonIds.NextArchive)]
    [InlineData(ToolbarButtonIds.RotateLeft)]
    [InlineData(ToolbarButtonIds.RotateRight)]
    public void AfterResize_NavigationOrRotateButtonClicked_PutsCursorOnItsCenter(string id) =>
        WithBar([ToolbarButtonIds.Open, ToolbarButtonIds.Divider, id], (window, vm, platform) =>
        {
            var button = Click(window, id);

            Resize(window, vm, 500);

            var center = button.PointToScreen(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2));
            Assert.Equal([center], platform.CursorPositions);
        });

    [AvaloniaFact]
    public void AfterResize_OnWayland_LeavesCursor() =>
        WithBar([ToolbarButtonIds.Next], (window, vm, platform) =>
        {
            platform.PlacesWindows = false;
            Click(window, ToolbarButtonIds.Next);

            Resize(window, vm, 500);

            Assert.Empty(platform.CursorPositions);
        });

    [AvaloniaFact]
    public void AfterResize_AgainWithoutAClick_LeavesCursor() =>
        WithBar([ToolbarButtonIds.Next], (window, vm, platform) =>
        {
            Click(window, ToolbarButtonIds.Next);
            Resize(window, vm, 500);

            Resize(window, vm, 600);

            Assert.Single(platform.CursorPositions);
        });

    [AvaloniaFact]
    public void AfterResize_OtherButtonClicked_LeavesCursor() =>
        WithBar([ToolbarButtonIds.Settings, ToolbarButtonIds.Next], (window, vm, platform) =>
        {
            Click(window, ToolbarButtonIds.Settings);

            Resize(window, vm, 500);

            Assert.Empty(platform.CursorPositions);
        });

    [AvaloniaFact]
    public void AfterResize_ClickedWhileEditing_LeavesCursor() =>
        WithBar([ToolbarButtonIds.Next], (window, vm, platform) =>
        {
            window.SharedBottomBar!.Controller.IsEditingButtons = true;
            Click(window, ToolbarButtonIds.Next);

            Resize(window, vm, 500);

            Assert.Empty(platform.CursorPositions);
        });

    [AvaloniaFact]
    public void AfterResize_ClickedButtonMovedToTheOverflowMenu_LeavesCursor() =>
        WithBar([ToolbarButtonIds.Previous, ToolbarButtonIds.Next, ToolbarButtonIds.First, ToolbarButtonIds.Next100],
            (window, vm, platform) =>
            {
                var button = Click(window, ToolbarButtonIds.Next100);

                Resize(window, vm, 160);

                Assert.False(button.IsVisible);
                Assert.Empty(platform.CursorPositions);
            });

    [AvaloniaFact]
    public void AfterResize_ClickedButtonRemovedFromTheBar_LeavesCursor() =>
        WithBar([ToolbarButtonIds.Previous, ToolbarButtonIds.Next], (window, vm, platform) =>
        {
            Click(window, ToolbarButtonIds.Next);
            window.SharedBottomBar!.Controller.RemoveToolbarButton(ToolbarButtonIds.Next);

            Resize(window, vm, 500);

            Assert.Empty(platform.CursorPositions);
        });

    // As a click does, without running the button's Action
    private static Button Click(MainWindow window, string id)
    {
        var button = window.SharedBottomBar!.Controller.FindButton(id)!;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return button;
    }

    // As the window fitter does once it has placed the window at its new size
    private static void Resize(MainWindow window, MainWindowViewModel vm, double width)
    {
        window.Width = width;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        SetCursorOnButton.AfterResize(window, vm);
        Dispatcher.UIThread.RunJobs();
    }

    private static void WithBar(string[] ids, Action<MainWindow, MainWindowViewModel, CursorPlatform> test)
    {
        Settings.UIProperties.ToolbarButtons = ids;
        var platform = new CursorPlatform();
        var core = new CoreViewModel(platform, _ => new ImageModel(),
            saveSettings: static () => ValueTask.FromResult(true));
        var bar = new BottomBar();
        var window = new TestMainWindow(new NoOpModeAdapter()) { MinWidth = 0, Width = 800, Height = 300 };
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        window.DataContext = vm;
        window.SharedTitleBar = new CustomTitleBar();
        window.SharedBottomBar = bar;
        window.Content = bar;
        var application = Application.Current!;
        var previous = application.DataContext;
        application.DataContext = core;
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            test(window, vm, platform);
        }
        finally
        {
            window.Close();
            application.DataContext = previous;
            Settings.UIProperties.ToolbarButtons = null;
        }
    }

    // Lists the cursor positions it was asked for. Names the interface again, so its own SetCursorPos is the one called
    private sealed class CursorPlatform : TestTabServices.OrdinalPlatform, IPlatformSpecificService
    {
        public List<PixelPoint> CursorPositions { get; } = [];

        public bool PlacesWindows { get; set; } = true;

        void IPlatformSpecificService.SetCursorPos(int x, int y) => CursorPositions.Add(new PixelPoint(x, y));
    }

    private sealed class NoOpModeAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
        }
    }
}
