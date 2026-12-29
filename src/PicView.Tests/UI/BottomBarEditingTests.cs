using System.Reflection;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Buttons;
using PicView.Core.Config;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using static PicView.Tests.UI.TabViewsHarness;
using BottomBar = PicView.Avalonia.Views.Components.BottomBar;

namespace PicView.Tests.UI;

/// <summary>
/// The bottom bar's editing mode, used while the toolbar button picker is open.
/// </summary>
[Collection("Sequential")]
public class BottomBarEditingTests
{
    private int _saves;

    public BottomBarEditingTests()
    {
        SetDefaults();
    }

    private static BottomBar ShowBar(object? dataContext = null, double height = 60)
    {
        var bar = new BottomBar();
        // The drag ghost is a popup, which a headless window opens in its overlay layer
        var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = bar };
        typeof(VisualLayerManager)
            .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(layers, true);
        var window = new Window
        {
            Content = layers, Width = 1000, Height = height, DataContext = dataContext
        };
        window.Show();
        window.UpdateLayout();
        // Hit testing reads the rendered scene
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return bar;
    }

    private ValueTask<bool> CountingSave()
    {
        _saves++;
        return ValueTask.FromResult(true);
    }

    // A view model whose core counts the saves of the App Settings
    private MainWindowViewModel CountingViewModel()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), saveSettings: CountingSave);
        return new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
    }

    [AvaloniaFact]
    public void ResponsiveToolbar_InterleavedNavigation_OverflowsLastAndKeepsMenuOrder()
    {
        string[] ids = [ToolbarButtonIds.Open, ToolbarButtonIds.Next, ToolbarButtonIds.Flip, ToolbarButtonIds.Previous];
        Settings.UIProperties.ToolbarButtons = ids;
        var bar = ShowBar();
        var window = Assert.IsType<Window>(TopLevel.GetTopLevel(bar));
        try
        {
            var children = bar.ButtonsPanel.Children;
            var reserved = window.Bounds.Width - bar.ToolbarHost.Bounds.Width;
            void Resize(double width)
            {
                window.Width = reserved + width;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
            }

            Resize(106);
            Assert.Equal([false, true, false, true], children.Select(child => child.IsVisible));
            Assert.True(children[1].Bounds.Right <= children[3].Bounds.Left);
            var menu = Assert.IsType<MenuFlyout>(bar.OverflowButton.Flyout);
            menu.ShowAt(bar.OverflowButton);
            Assert.Equal(2, menu.Items.Count);
            Assert.Equal(((Button)children[0]).CommandParameter, Assert.IsType<StyledMenuItem>(menu.Items[0]).CommandParameter);
            Assert.Equal(((Button)children[2]).CommandParameter, Assert.IsType<StyledMenuItem>(menu.Items[1]).CommandParameter);

            Resize(105);
            Assert.False(menu.IsOpen);
            Assert.Equal([false, true, false, false], children.Select(child => child.IsVisible));
            Resize(128);
            Assert.All(children, child => Assert.True(child.IsVisible));
            Assert.Equal(ids, bar.Controller.ShownButtonIds);
        }
        finally
        {
            window.Close();
            Settings.UIProperties.ToolbarButtons = null;
        }
    }

    [AvaloniaFact]
    public void ResponsiveToolbar_OnlyLastNavigationButtonWouldOverflow_MovesTwoActions()
    {
        Settings.UIProperties.ToolbarButtons = [ToolbarButtonIds.Open, ToolbarButtonIds.Flip, ToolbarButtonIds.Next];
        var bar = ShowBar();
        var window = Assert.IsType<Window>(TopLevel.GetTopLevel(bar));
        try
        {
            // At 89, replacing just Next (38) with the menu (30) would fit.
            var reserved = window.Bounds.Width - bar.ToolbarHost.Bounds.Width;
            window.Width = reserved + 89;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(bar.OverflowButton.IsVisible);
            Assert.True(bar.ButtonsPanel.Children[2].IsVisible);
            var menu = Assert.IsType<MenuFlyout>(bar.OverflowButton.Flyout);
            menu.ShowAt(bar.OverflowButton);
            Assert.Equal(2, menu.Items.Count);
            menu.Hide();

            bar.Controller.RemoveToolbarButton(ToolbarButtonIds.Open);
            bar.Controller.RemoveToolbarButton(ToolbarButtonIds.Flip);
            window.Width = reserved + 35;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.False(bar.OverflowButton.IsVisible);
            Assert.True(Assert.Single(bar.ButtonsPanel.Children).IsVisible);
        }
        finally
        {
            window.Close();
            Settings.UIProperties.ToolbarButtons = null;
        }
    }

    [AvaloniaFact]
    public void ResponsiveToolbar_OverflowOnly_KeepsZoomEditorAndNumberedNavigation()
    {
        Settings.UIProperties.ToolbarButtons = [ToolbarButtonIds.Next100, ToolbarButtonIds.Zoom];
        var bar = ShowBar();
        var window = Assert.IsType<Window>(TopLevel.GetTopLevel(bar));
        try
        {
            window.Width = window.Bounds.Width - bar.ToolbarHost.Bounds.Width + 60;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.All(bar.ButtonsPanel.Children, child => Assert.False(child.IsVisible));
            var menu = Assert.IsType<MenuFlyout>(bar.OverflowButton.Flyout);
            menu.ShowAt(bar.OverflowButton);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, menu.Items.Count);
            var zoom = Assert.IsType<StyledMenuItem>(menu.Items[1]);
            Assert.True(zoom.StaysOpenOnClick);
            Assert.IsType<ZoomToolbarButton>(zoom.Header);
            menu.Hide();
        }
        finally
        {
            window.Close();
            Settings.UIProperties.ToolbarButtons = null;
        }
    }

    [AvaloniaFact]
    public void OverflowMenu_ItemOfAGreyedOutButton_IsGreyedOut_ButCanBeRemoved()
    {
        Settings.UIProperties.ToolbarButtons =
            [ToolbarButtonIds.CopyFile, ToolbarButtonIds.Settings, ToolbarButtonIds.Open];
        using var vm = CountingViewModel();
        var bar = ShowBar(vm);
        var window = Assert.IsType<Window>(TopLevel.GetTopLevel(bar));
        try
        {
            // Room for the menu button only, so all three overflow
            window.Width = window.Bounds.Width - bar.ToolbarHost.Bounds.Width + 35;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.Equal([false, true, true], EnabledItems());

            vm.WindowTabs.ActiveTab.CurrentValue.Display(BitmapModel("a.jpg"));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal([true, true, true], EnabledItems());

            vm.WindowTabs.ActiveTab.CurrentValue.Display(new ImageModel());
            Dispatcher.UIThread.RunJobs();
            Assert.Equal([false, true, true], EnabledItems());

            bar.Controller.IsEditingButtons = true;
            Assert.Equal([true, true, true], EnabledItems());
        }
        finally
        {
            window.Close();
            Settings.UIProperties.ToolbarButtons = null;
        }

        bool[] EnabledItems()
        {
            var menu = Assert.IsType<MenuFlyout>(bar.OverflowButton.Flyout);
            menu.ShowAt(bar.OverflowButton);
            bool[] enabled = [.. menu.Items.Cast<StyledMenuItem>().Select(item => item.IsEnabled)];
            menu.Hide();
            return enabled;
        }
    }

    [AvaloniaFact]
    public void ResponsiveToolbar_SmallNavigation_UsesStandardSizesAndUpdatesAfterRemoval()
    {
        Settings.UIProperties.ToolbarButtons =
            [ToolbarButtonIds.SmallPrevious, ToolbarButtonIds.SmallNext, ToolbarButtonIds.Flip];
        var bar = ShowBar();
        var window = Assert.IsType<Window>(TopLevel.GetTopLevel(bar));
        try
        {
            var panel = bar.ButtonsPanel;
            Assert.All(panel.Children, child => Assert.Equal(38, child.Bounds.Width));
            window.Width = window.Bounds.Width - bar.ToolbarHost.Bounds.Width + 90;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.All(panel.Children, child => Assert.Equal(30, child.Bounds.Width));

            window.Width -= 13;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(bar.OverflowButton.IsVisible);
            bar.Controller.IsEditingButtons = true;
            var menu = Assert.IsType<MenuFlyout>(bar.OverflowButton.Flyout);
            menu.ShowAt(bar.OverflowButton);
            var remove = Assert.IsType<StyledMenuItem>(menu.Items[1]);
            Assert.Null(remove.Command);
            remove.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            window.UpdateLayout();
            Assert.False(bar.OverflowButton.IsVisible);
            Assert.Equal([ToolbarButtonIds.SmallPrevious, ToolbarButtonIds.SmallNext], bar.Controller.ShownButtonIds);
        }
        finally
        {
            window.Close();
            Settings.UIProperties.ToolbarButtons = null;
        }
    }

    [AvaloniaFact]
    public void ResponsiveToolbar_Resize_RestoresWidthsAndClosesOverflow()
    {
        var bar = ShowBar(height: 240);
        var panel = bar.ButtonsPanel;
        var window = Assert.IsType<Window>(TopLevel.GetTopLevel(bar));
        var reserved = window.Bounds.Width - bar.ToolbarHost.Bounds.Width;
        Assert.Equal(464, panel.Bounds.Width);
        Assert.False(bar.OverflowButton.IsVisible);

        void Resize(double width)
        {
            window.Width = width + reserved;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }

        Assert.Equal(window.Bounds.Width / 2, panel.TranslatePoint(new Rect(panel.Bounds.Size).Center, window)!.Value.X);
        Resize(470);
        Assert.Equal(6, panel.Bounds.X);
        Assert.Equal(38, panel.Children[0].Bounds.Width);
        Resize(464);
        Assert.Equal(0, panel.Bounds.X);
        Assert.Equal(38, panel.Children[0].Bounds.Width);

        Resize(402);
        Assert.Equal(34, panel.Children[0].Bounds.Width);
        Assert.Equal(65, panel.Children[4].Bounds.Width);

        Resize(340);
        Assert.Equal(30, panel.Children[0].Bounds.Width);
        Assert.Equal(50, panel.Children[4].Bounds.Width);
        Assert.False(bar.OverflowButton.IsVisible);

        Resize(312);
        Assert.Equal(28, panel.Children[0].Bounds.Width);
        Assert.Equal(44, panel.Children[4].Bounds.Width);

        Resize(284);
        Assert.Equal(38, panel.Children[4].Bounds.Width);
        Assert.Equal(38, panel.Children[5].Bounds.Width);
        Assert.Equal(26, panel.Children[0].Bounds.Width);
        Assert.False(bar.OverflowButton.IsVisible);

        Resize(283);
        Assert.True(bar.OverflowButton.IsVisible);
        Assert.Equal(8, panel.Children.Count(child => child.IsVisible));
        Assert.False(panel.Children[8].IsVisible);
        Assert.False(panel.Children[9].IsVisible);
        Assert.True(panel.Children[7].Bounds.Right <= bar.OverflowButton.Bounds.Left);
        var menu = Assert.IsType<MenuFlyout>(bar.OverflowButton.Flyout);
        var command = new CountingCommand();
        ((Button)panel.Children[8]).Command = command;
        var center = bar.OverflowButton.TranslatePoint(new Point(15, 10), window)!.Value;
        ClickAt(bar, center);
        Assert.True(menu.IsOpen);
        Assert.Equal(2, menu.Items.Count);
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        foreach (var entry in menu.Items)
        {
            var row = Assert.IsType<StyledMenuItem>(entry);
            Assert.True(row.Bounds.Width > 20 && row.Bounds.Height >= 27, $"Menu row bounds {row.Bounds}");
        }
        Assert.Same(command, Assert.IsType<StyledMenuItem>(menu.Items[0]).Command);
        Assert.Equal(((Button)panel.Children[8]).CommandParameter,
            Assert.IsType<StyledMenuItem>(menu.Items[0]).CommandParameter);

        var firstRow = Assert.IsType<StyledMenuItem>(menu.Items[0]);
        ClickAt(bar, firstRow.TranslatePoint(new Rect(firstRow.Bounds.Size).Center, window)!.Value);
        Assert.Equal(1, command.Runs);
        Assert.False(menu.IsOpen);

        ClickAt(bar, center);
        Assert.True(menu.IsOpen);
        Resize(500);
        Assert.False(menu.IsOpen);
        Assert.False(bar.OverflowButton.IsVisible);
        Assert.Equal(38, panel.Children[0].Bounds.Width);
        Assert.Equal(80, panel.Children[4].Bounds.Width);
        Assert.All(panel.Children, child => Assert.True(child.IsVisible));
        Assert.Equal(ToolbarButtonIds.Default, bar.Controller.ShownButtonIds);
        Assert.Null(Settings.UIProperties.ToolbarButtons);
        window.Close();
    }

    [AvaloniaFact]
    public void Divider_PutsTheButtonsBeforeItLeftAndAfterItRight()
    {
        Settings.UIProperties.ToolbarButtons =
            [ToolbarButtonIds.Open, ToolbarButtonIds.Flip, ToolbarButtonIds.Divider, ToolbarButtonIds.Next];
        var bar = ShowBar();
        var window = Assert.IsType<Window>(TopLevel.GetTopLevel(bar));
        try
        {
            var panel = bar.ButtonsPanel;
            var children = panel.Children;
            Assert.Equal(bar.ToolbarHost.Bounds.Width, panel.Bounds.Width);
            Assert.Equal(0, children[0].Bounds.X);
            Assert.Equal(38, children[1].Bounds.X);
            Assert.Equal(76, children[2].Bounds.X);
            Assert.Equal(children[2].Bounds.Right, children[3].Bounds.X);
            Assert.Equal(panel.Bounds.Width, children[3].Bounds.Right);
            Assert.False(bar.OverflowButton.IsVisible);
        }
        finally
        {
            window.Close();
            Settings.UIProperties.ToolbarButtons = null;
        }
    }

    [AvaloniaFact]
    public void Divider_FirstOrLast_PushesEveryButtonToTheOtherEdge()
    {
        Settings.UIProperties.ToolbarButtons = [ToolbarButtonIds.Divider, ToolbarButtonIds.Open, ToolbarButtonIds.Next];
        var bar = ShowBar();
        var window = Assert.IsType<Window>(TopLevel.GetTopLevel(bar));
        try
        {
            var panel = bar.ButtonsPanel;
            var children = panel.Children;
            Assert.Equal(0, children[0].Bounds.X);
            Assert.Equal(children[0].Bounds.Right, children[1].Bounds.X);
            Assert.Equal(children[1].Bounds.Right, children[2].Bounds.X);
            Assert.Equal(panel.Bounds.Width, children[2].Bounds.Right);
        }
        finally
        {
            window.Close();
            Settings.UIProperties.ToolbarButtons = null;
        }
    }

    [AvaloniaFact]
    public void Divider_TooNarrow_OverflowsButtonsButNeverItself()
    {
        Settings.UIProperties.ToolbarButtons =
        [
            ToolbarButtonIds.Open, ToolbarButtonIds.Flip, ToolbarButtonIds.Divider, ToolbarButtonIds.Print,
            ToolbarButtonIds.Crop
        ];
        var bar = ShowBar();
        var window = Assert.IsType<Window>(TopLevel.GetTopLevel(bar));
        try
        {
            window.Width = window.Bounds.Width - bar.ToolbarHost.Bounds.Width + 60;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var panel = bar.ButtonsPanel;
            Assert.True(bar.OverflowButton.IsVisible);
            Assert.False(panel.IsOverflowed(panel.Children[2]));
            Assert.True(panel.Children[2].IsVisible);
        }
        finally
        {
            window.Close();
            Settings.UIProperties.ToolbarButtons = null;
        }
    }

    [AvaloniaFact]
    public void Divider_IsOnlyDrawnWhileEditing_AndClosesTheGroupBeforeIt()
    {
        Settings.UIProperties.ToolbarButtons = [ToolbarButtonIds.Open, ToolbarButtonIds.Divider, ToolbarButtonIds.Next];
        try
        {
            var bar = new BottomBar();
            var children = bar.ButtonsPanel.Children;
            var divider = Assert.IsType<DividerToolbarButton>(children[1]);
            Assert.Equal(0, divider.Opacity);
            Assert.Equal(new Thickness(1, 0, 1, 0), ((Button)children[0]).BorderThickness);
            Assert.Equal(default, divider.BorderThickness);
            Assert.Equal(new Thickness(1, 0, 1, 0), ((Button)children[2]).BorderThickness);

            bar.Controller.IsEditingButtons = true;
            Assert.True(divider.Opacity > 0);

            bar.Controller.IsEditingButtons = false;
            Assert.Equal(0, divider.Opacity);
        }
        finally
        {
            Settings.UIProperties.ToolbarButtons = null;
        }
    }

    [AvaloniaFact]
    public void ShownButtonIds_Default_IsDefaultLayout()
    {
        Assert.Equal(ToolbarButtonIds.Default, new BottomBar().Controller.ShownButtonIds);
    }

    [AvaloniaFact]
    public void IsEditingButtons_Default_False()
    {
        Assert.False(new BottomBar().Controller.IsEditingButtons);
    }

    [AvaloniaFact]
    public void RemoveToolbarButton_Shown_RemovesAndSaves()
    {
        var bar = new BottomBar();

        Assert.True(bar.Controller.RemoveToolbarButton(ToolbarButtonIds.Flip));

        string[] expected = [.. ToolbarButtonIds.Default.Where(id => id != ToolbarButtonIds.Flip)];
        Assert.Equal(expected, bar.Controller.ShownButtonIds);
        Assert.Equal(expected, Settings.UIProperties.ToolbarButtons);
    }

    [AvaloniaFact]
    public void ResetToolbarLayout_AfterEdits_ShowsDefaultAndSavesNull()
    {
        var bar = new BottomBar();
        bar.Controller.RemoveToolbarButton(ToolbarButtonIds.Flip);
        bar.Controller.RemoveToolbarButton(ToolbarButtonIds.Open);

        bar.Controller.ResetToolbarLayout();

        Assert.Equal(ToolbarButtonIds.Default, bar.Controller.ShownButtonIds);
        Assert.Null(Settings.UIProperties.ToolbarButtons);
    }

    [AvaloniaFact]
    public void RemoveToolbarButton_NotShown_ReturnsFalse()
    {
        var bar = new BottomBar();

        Assert.False(bar.Controller.RemoveToolbarButton(ToolbarButtonIds.Crop));
        Assert.Null(Settings.UIProperties.ToolbarButtons);
    }

    [AvaloniaFact]
    public void RemoveToolbarButton_Shown_SavesOnce()
    {
        using var vm = CountingViewModel();
        var bar = new BottomBar { DataContext = vm };

        bar.Controller.RemoveToolbarButton(ToolbarButtonIds.Flip);

        Assert.Equal(1, _saves);
    }

    [AvaloniaFact]
    public void ResetToolbarLayout_AfterAnEdit_SavesOnce()
    {
        using var vm = CountingViewModel();
        var bar = new BottomBar { DataContext = vm };
        bar.Controller.RemoveToolbarButton(ToolbarButtonIds.Flip);

        bar.Controller.ResetToolbarLayout();

        // One for the removal and one for the reset
        Assert.Equal(2, _saves);
    }

    [AvaloniaFact]
    public void ResetToolbarLayout_DefaultLayout_SavesNothing()
    {
        using var vm = CountingViewModel();
        var bar = new BottomBar { DataContext = vm };

        bar.Controller.ResetToolbarLayout();

        Assert.Equal(0, _saves);
        Assert.Equal(ToolbarButtonIds.Default, bar.Controller.ShownButtonIds);
    }

    [AvaloniaFact]
    public void TryMoveToolbarButton_ToWhereItIs_SavesNothing()
    {
        using var vm = CountingViewModel();
        var bar = ShowBar(vm);
        var window = Assert.IsType<Window>(TopLevel.GetTopLevel(bar));
        try
        {
            var first = bar.ButtonsPanel.Children[0];
            var point = first.TranslatePoint(new Point(1, first.Bounds.Height / 2), window)!.Value;

            Assert.True(bar.Controller.TryMoveToolbarButton(ToolbarButtonIds.Default[0], point));

            Assert.Equal(ToolbarButtonIds.Default, bar.Controller.ShownButtonIds);
            Assert.Equal(0, _saves);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void TryMoveToolbarButton_LeftOfFirst_MovesToStart()
    {
        var bar = ShowBar();
        var first = bar.ButtonsPanel.Children[0];
        var point = first.TranslatePoint(new Point(1, first.Bounds.Height / 2), TopLevel.GetTopLevel(bar)!)!.Value;

        Assert.True(bar.Controller.TryMoveToolbarButton(ToolbarButtonIds.Settings, point));

        Assert.Equal(ToolbarButtonIds.Settings, bar.Controller.ShownButtonIds[0]);
        Assert.Equal(ToolbarButtonIds.Default.Length, bar.Controller.ShownButtonIds.Length);
        Assert.Equal(bar.Controller.ShownButtonIds, Settings.UIProperties.ToolbarButtons);
    }

    [AvaloniaFact]
    public void TryMoveToolbarButton_NotShown_ReturnsFalse()
    {
        var bar = ShowBar();
        var first = bar.ButtonsPanel.Children[0];
        var point = first.TranslatePoint(new Point(1, 1), TopLevel.GetTopLevel(bar)!)!.Value;

        Assert.False(bar.Controller.TryMoveToolbarButton(ToolbarButtonIds.Crop, point));
        Assert.Equal(ToolbarButtonIds.Default, bar.Controller.ShownButtonIds);
    }

    [AvaloniaFact]
    public void IsEditingButtons_EmptyBar_KeepsDropWidth()
    {
        var bar = ShowBar();
        bar.Controller.IsEditingButtons = true;
        foreach (var id in ToolbarButtonIds.Default)
        {
            bar.Controller.RemoveToolbarButton(id);
        }

        bar.UpdateLayout();

        Assert.Empty(bar.Controller.ShownButtonIds);
        Assert.True(bar.ButtonsPanel.Bounds.Width >= 60);
    }

    [AvaloniaFact]
    public void ShowDropPreview_LeftOfFirst_PushesButtonsAsideWithoutSaving()
    {
        var bar = ShowBar();
        var first = bar.ButtonsPanel.Children[0];
        var firstLeft = first.Bounds.X;
        var point = first.TranslatePoint(new Point(1, first.Bounds.Height / 2), TopLevel.GetTopLevel(bar)!)!.Value;

        bar.Controller.ShowDropPreview(ToolbarButtonIds.Crop, point);
        bar.UpdateLayout();

        Assert.IsNotType<IconButton>(bar.ButtonsPanel.Children[0]);
        Assert.True(first.Bounds.X > firstLeft);
        Assert.Equal(ToolbarButtonIds.Default, bar.Controller.ShownButtonIds);
        Assert.Null(Settings.UIProperties.ToolbarButtons);

        bar.Controller.HideDropPreview();

        Assert.Equal(ToolbarButtonIds.Default.Length, bar.ButtonsPanel.Children.Count);
        Assert.Equal(ToolbarButtonIds.Default, bar.Controller.ShownButtonIds);
    }

    [AvaloniaFact]
    public void TryAddToolbarButton_WithDropPreview_TakesItsPlace()
    {
        var bar = ShowBar();
        var first = bar.ButtonsPanel.Children[0];
        var point = first.TranslatePoint(new Point(1, first.Bounds.Height / 2), TopLevel.GetTopLevel(bar)!)!.Value;
        bar.Controller.ShowDropPreview(ToolbarButtonIds.Crop, point);

        // Anywhere on the bar: the preview decides the place
        Assert.True(bar.Controller.TryAddToolbarButton(ToolbarButtonIds.Crop, new Point(-100, -100)));

        Assert.Equal([ToolbarButtonIds.Crop, .. ToolbarButtonIds.Default], bar.Controller.ShownButtonIds);
        Assert.Equal(ToolbarButtonIds.Default.Length + 1, bar.ButtonsPanel.Children.Count);
    }

    [AvaloniaFact]
    public void ShowDropPreview_OfShownButton_HidesItUntilHidden()
    {
        var bar = ShowBar();
        var settings = bar.Controller.FindButton(ToolbarButtonIds.Settings)!;
        var first = bar.ButtonsPanel.Children[0];
        var point = first.TranslatePoint(new Point(1, first.Bounds.Height / 2), TopLevel.GetTopLevel(bar)!)!.Value;

        bar.Controller.ShowDropPreview(ToolbarButtonIds.Settings, point);
        Assert.False(settings.IsVisible);

        bar.Controller.HideDropPreview();
        Assert.True(settings.IsVisible);
        Assert.Equal(ToolbarButtonIds.Default, bar.Controller.ShownButtonIds);
    }

    private static Point CenterOf(BottomBar bar, string id)
    {
        var button = bar.ButtonsPanel.Children[Array.IndexOf(bar.Controller.ShownButtonIds, id)];
        return button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), TopLevel.GetTopLevel(bar)!)!.Value;
    }

    // Presses at from, moves past the drag threshold to to, and releases there
    private static void Drag(BottomBar bar, Point from, Point to)
    {
        var window = (Window)TopLevel.GetTopLevel(bar)!;
        window.MouseDown(from, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        window.MouseMove(new Point(from.X + 10, from.Y), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(to, MouseButton.Left, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    [AvaloniaFact]
    public void Drag_WhileEditing_RightOfLast_MovesToEnd() => WithWindow((_, vm, _) =>
    {
        var bar = ShowBar(vm);
        bar.Controller.IsEditingButtons = true;
        var last = CenterOf(bar, ToolbarButtonIds.Settings);

        Drag(bar, CenterOf(bar, ToolbarButtonIds.Open), new Point(last.X + 10, last.Y));

        Assert.Equal(ToolbarButtonIds.Open, bar.Controller.ShownButtonIds[^1]);
        Assert.Equal(ToolbarButtonIds.ZoomOut, bar.Controller.ShownButtonIds[0]);
        Assert.Equal(bar.Controller.ShownButtonIds, Settings.UIProperties.ToolbarButtons);
    });

    [AvaloniaFact]
    public void Drag_WhileEditing_DisabledButton_MovesIt() => WithWindow((_, vm, _) =>
    {
        var bar = ShowBar(vm);
        bar.Controller.IsEditingButtons = true;
        bar.Controller.FindButton(ToolbarButtonIds.Previous)!.IsEnabled = false;
        var first = CenterOf(bar, ToolbarButtonIds.Open);

        Drag(bar, CenterOf(bar, ToolbarButtonIds.Previous), new Point(first.X - 10, first.Y));

        Assert.Equal(ToolbarButtonIds.Previous, bar.Controller.ShownButtonIds[0]);
    });

    [AvaloniaFact]
    public void Drag_NotEditing_ChangesNothing() => WithWindow((_, vm, _) =>
    {
        var bar = ShowBar(vm);
        var last = CenterOf(bar, ToolbarButtonIds.Settings);

        Drag(bar, CenterOf(bar, ToolbarButtonIds.Open), new Point(last.X + 10, last.Y));

        Assert.Equal(ToolbarButtonIds.Default, bar.Controller.ShownButtonIds);
        Assert.Null(Settings.UIProperties.ToolbarButtons);
    });

    [AvaloniaFact]
    public void Click_WhileEditing_DoesNotRunCommand() => WithWindow((_, vm, tab) =>
    {
        tab.Display(BitmapModel("a.jpg"));
        var bar = ShowBar(vm);
        bar.Controller.IsEditingButtons = true;
        var command = new CountingCommand();
        var flip = bar.Controller.FindButton(ToolbarButtonIds.Flip)!;
        flip.Command = command;
        Assert.True(flip.IsEffectivelyEnabled);

        ClickAt(bar, CenterOf(bar, ToolbarButtonIds.Flip));

        Assert.Equal(0, command.Runs);
        Assert.Equal(ToolbarButtonIds.Default, bar.Controller.ShownButtonIds);
    });

    [AvaloniaFact]
    public void Click_AfterEditingEnds_RunsCommand() => WithWindow((_, vm, tab) =>
    {
        tab.Display(BitmapModel("a.jpg"));
        var bar = ShowBar(vm);
        bar.Controller.IsEditingButtons = true;
        bar.Controller.IsEditingButtons = false;
        var command = new CountingCommand();
        var flip = bar.Controller.FindButton(ToolbarButtonIds.Flip)!;
        flip.Command = command;
        Assert.True(flip.IsEffectivelyEnabled);

        ClickAt(bar, CenterOf(bar, ToolbarButtonIds.Flip));

        Assert.Equal(1, command.Runs);
    });

    private static void ClickAt(BottomBar bar, Point point)
    {
        var window = (Window)TopLevel.GetTopLevel(bar)!;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class CountingCommand : ICommand
    {
        public int Runs { get; private set; }

        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => Runs++;
    }
}
