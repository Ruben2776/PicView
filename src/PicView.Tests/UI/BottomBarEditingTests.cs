using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC;
using PicView.Core.Config;

using static PicView.Tests.UI.TabViewsHarness;

namespace PicView.Tests.UI;

/// <summary>
/// The bottom bar's editing mode, used while the toolbar button picker is open.
/// </summary>
[Collection("Sequential")]
public class BottomBarEditingTests
{
    public BottomBarEditingTests()
    {
        SetDefaults();
    }

    private static BottomBar ShowBar(object? dataContext = null)
    {
        var bar = new BottomBar();
        // The drag ghost is a popup, which a headless window opens in its overlay layer
        var window = new Window
        {
            Content = new VisualLayerManager { Child = bar }, Width = 1000, Height = 60, DataContext = dataContext
        };
        window.Show();
        window.UpdateLayout();
        // Hit testing reads the rendered scene
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return bar;
    }

    [AvaloniaFact]
    public void ShownButtonIds_Default_IsDefaultLayout()
    {
        Assert.Equal(ToolbarButtonIds.Default, new BottomBar().ShownButtonIds);
    }

    [AvaloniaFact]
    public void IsEditingButtons_Default_False()
    {
        Assert.False(new BottomBar().IsEditingButtons);
    }

    [AvaloniaFact]
    public void RemoveToolbarButton_Shown_RemovesAndSaves()
    {
        var bar = new BottomBar();

        Assert.True(bar.RemoveToolbarButton(ToolbarButtonIds.Flip));

        string[] expected = [.. ToolbarButtonIds.Default.Where(id => id != ToolbarButtonIds.Flip)];
        Assert.Equal(expected, bar.ShownButtonIds);
        Assert.Equal(expected, Settings.UIProperties.ToolbarButtons);
    }

    [AvaloniaFact]
    public void ResetToolbarLayout_AfterEdits_ShowsDefaultAndSavesNull()
    {
        var bar = new BottomBar();
        bar.RemoveToolbarButton(ToolbarButtonIds.Flip);
        bar.RemoveToolbarButton(ToolbarButtonIds.Open);

        bar.ResetToolbarLayout();

        Assert.Equal(ToolbarButtonIds.Default, bar.ShownButtonIds);
        Assert.Null(Settings.UIProperties.ToolbarButtons);
    }

    [AvaloniaFact]
    public void RemoveToolbarButton_NotShown_ReturnsFalse()
    {
        var bar = new BottomBar();

        Assert.False(bar.RemoveToolbarButton(ToolbarButtonIds.Crop));
        Assert.Null(Settings.UIProperties.ToolbarButtons);
    }

    [AvaloniaFact]
    public void TryMoveToolbarButton_LeftOfFirst_MovesToStart()
    {
        var bar = ShowBar();
        var first = bar.ButtonsPanel.Children[0];
        var point = first.TranslatePoint(new Point(1, first.Bounds.Height / 2), TopLevel.GetTopLevel(bar)!)!.Value;

        Assert.True(bar.TryMoveToolbarButton(ToolbarButtonIds.Settings, point));

        Assert.Equal(ToolbarButtonIds.Settings, bar.ShownButtonIds[0]);
        Assert.Equal(ToolbarButtonIds.Default.Length, bar.ShownButtonIds.Length);
        Assert.Equal(bar.ShownButtonIds, Settings.UIProperties.ToolbarButtons);
    }

    [AvaloniaFact]
    public void TryMoveToolbarButton_NotShown_ReturnsFalse()
    {
        var bar = ShowBar();
        var first = bar.ButtonsPanel.Children[0];
        var point = first.TranslatePoint(new Point(1, 1), TopLevel.GetTopLevel(bar)!)!.Value;

        Assert.False(bar.TryMoveToolbarButton(ToolbarButtonIds.Crop, point));
        Assert.Equal(ToolbarButtonIds.Default, bar.ShownButtonIds);
    }

    [AvaloniaFact]
    public void IsEditingButtons_EmptyBar_KeepsDropWidth()
    {
        var bar = ShowBar();
        bar.IsEditingButtons = true;
        foreach (var id in ToolbarButtonIds.Default)
        {
            bar.RemoveToolbarButton(id);
        }

        bar.UpdateLayout();

        Assert.Empty(bar.ShownButtonIds);
        Assert.True(bar.ButtonsPanel.Bounds.Width >= 60);
    }

    [AvaloniaFact]
    public void ShowDropPreview_LeftOfFirst_PushesButtonsAsideWithoutSaving()
    {
        var bar = ShowBar();
        var first = bar.ButtonsPanel.Children[0];
        var firstLeft = first.Bounds.X;
        var point = first.TranslatePoint(new Point(1, first.Bounds.Height / 2), TopLevel.GetTopLevel(bar)!)!.Value;

        bar.ShowDropPreview(ToolbarButtonIds.Crop, point);
        bar.UpdateLayout();

        Assert.IsNotType<IconButton>(bar.ButtonsPanel.Children[0]);
        Assert.True(first.Bounds.X > firstLeft);
        Assert.Equal(ToolbarButtonIds.Default, bar.ShownButtonIds);
        Assert.Null(Settings.UIProperties.ToolbarButtons);

        bar.HideDropPreview();

        Assert.Equal(ToolbarButtonIds.Default.Length, bar.ButtonsPanel.Children.Count);
        Assert.Equal(ToolbarButtonIds.Default, bar.ShownButtonIds);
    }

    [AvaloniaFact]
    public void TryAddToolbarButton_WithDropPreview_TakesItsPlace()
    {
        var bar = ShowBar();
        var first = bar.ButtonsPanel.Children[0];
        var point = first.TranslatePoint(new Point(1, first.Bounds.Height / 2), TopLevel.GetTopLevel(bar)!)!.Value;
        bar.ShowDropPreview(ToolbarButtonIds.Crop, point);

        // Anywhere on the bar: the preview decides the place
        Assert.True(bar.TryAddToolbarButton(ToolbarButtonIds.Crop, new Point(-100, -100)));

        Assert.Equal([ToolbarButtonIds.Crop, .. ToolbarButtonIds.Default], bar.ShownButtonIds);
        Assert.Equal(ToolbarButtonIds.Default.Length + 1, bar.ButtonsPanel.Children.Count);
    }

    [AvaloniaFact]
    public void ShowDropPreview_OfShownButton_HidesItUntilHidden()
    {
        var bar = ShowBar();
        var settings = bar.FindButton(ToolbarButtonIds.Settings)!;
        var first = bar.ButtonsPanel.Children[0];
        var point = first.TranslatePoint(new Point(1, first.Bounds.Height / 2), TopLevel.GetTopLevel(bar)!)!.Value;

        bar.ShowDropPreview(ToolbarButtonIds.Settings, point);
        Assert.False(settings.IsVisible);

        bar.HideDropPreview();
        Assert.True(settings.IsVisible);
        Assert.Equal(ToolbarButtonIds.Default, bar.ShownButtonIds);
    }

    private static Point CenterOf(BottomBar bar, string id)
    {
        var button = bar.ButtonsPanel.Children[Array.IndexOf(bar.ShownButtonIds, id)];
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
        bar.IsEditingButtons = true;
        var last = CenterOf(bar, ToolbarButtonIds.Settings);

        Drag(bar, CenterOf(bar, ToolbarButtonIds.Open), new Point(last.X + 10, last.Y));

        Assert.Equal(ToolbarButtonIds.Open, bar.ShownButtonIds[^1]);
        Assert.Equal(ToolbarButtonIds.ZoomOut, bar.ShownButtonIds[0]);
        Assert.Equal(bar.ShownButtonIds, Settings.UIProperties.ToolbarButtons);
    });

    [AvaloniaFact]
    public void Drag_WhileEditing_DisabledButton_MovesIt() => WithWindow((_, vm, _) =>
    {
        var bar = ShowBar(vm);
        bar.IsEditingButtons = true;
        bar.PreviousButton!.IsEnabled = false;
        var first = CenterOf(bar, ToolbarButtonIds.Open);

        Drag(bar, CenterOf(bar, ToolbarButtonIds.Previous), new Point(first.X - 10, first.Y));

        Assert.Equal(ToolbarButtonIds.Previous, bar.ShownButtonIds[0]);
    });

    [AvaloniaFact]
    public void Drag_NotEditing_ChangesNothing() => WithWindow((_, vm, _) =>
    {
        var bar = ShowBar(vm);
        var last = CenterOf(bar, ToolbarButtonIds.Settings);

        Drag(bar, CenterOf(bar, ToolbarButtonIds.Open), new Point(last.X + 10, last.Y));

        Assert.Equal(ToolbarButtonIds.Default, bar.ShownButtonIds);
        Assert.Null(Settings.UIProperties.ToolbarButtons);
    });

    [AvaloniaFact]
    public void Click_WhileEditing_DoesNotRunCommand() => WithWindow((_, vm, _) =>
    {
        var bar = ShowBar(vm);
        bar.IsEditingButtons = true;
        var command = new CountingCommand();
        bar.FindButton(ToolbarButtonIds.Flip)!.Command = command;

        ClickAt(bar, CenterOf(bar, ToolbarButtonIds.Flip));

        Assert.Equal(0, command.Runs);
        Assert.Equal(ToolbarButtonIds.Default, bar.ShownButtonIds);
    });

    [AvaloniaFact]
    public void Click_AfterEditingEnds_RunsCommand() => WithWindow((_, vm, _) =>
    {
        var bar = ShowBar(vm);
        bar.IsEditingButtons = true;
        bar.IsEditingButtons = false;
        var command = new CountingCommand();
        bar.FindButton(ToolbarButtonIds.Flip)!.Command = command;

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

    private sealed class CountingCommand : System.Windows.Input.ICommand
    {
        public int Runs { get; private set; }

        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => Runs++;
    }
}
