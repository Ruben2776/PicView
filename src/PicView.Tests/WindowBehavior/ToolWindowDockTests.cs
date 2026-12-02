using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Core.ToolWindows;

namespace PicView.Tests.WindowBehavior;

[Collection("Sequential")]
public class ToolWindowDockTests
{
    [AvaloniaFact]
    public void Dock_FreeEdge_TakesTheEdgeAndReservesItsSize()
    {
        var (dock, content, window) = CreateShownDock(800, 600);
        var view = new Border();

        var docked = dock.Dock(view, ToolWindowEdge.Right, 300, canResize: true);
        Dispatcher.UIThread.RunJobs();

        Assert.True(docked);
        Assert.Contains(ToolWindowEdge.Right, dock.TakenEdges);
        Assert.Equal(ToolWindowEdge.Right, dock.EdgeOf(view));
        Assert.Equal(new Size(300, 0), dock.Reserved.CurrentValue);
        Assert.Equal(500, content.Bounds.Width, precision: 6);
        Assert.Equal(600, content.Bounds.Height, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_TakenEdge_IsRefusedAndNothingIsDisplaced()
    {
        var (dock, _, window) = CreateShownDock(800, 600);
        var first = new Border();
        var second = new Border();
        dock.Dock(first, ToolWindowEdge.Left, 200, canResize: true);

        var docked = dock.Dock(second, ToolWindowEdge.Left, 250, canResize: true);

        Assert.False(docked);
        Assert.Equal(ToolWindowEdge.Left, dock.EdgeOf(first));
        Assert.Null(dock.EdgeOf(second));
        Assert.Null(second.Parent);
        Assert.Equal(new Size(200, 0), dock.Reserved.CurrentValue);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_ToolsAtEveryEdge_ReserveBothAxes_AndTheSidesSitBetweenTopAndBottom()
    {
        var (dock, content, window) = CreateShownDock(1000, 800);
        var left = new Border();
        var top = new Border();

        dock.Dock(left, ToolWindowEdge.Left, 150, canResize: true);
        dock.Dock(top, ToolWindowEdge.Top, 130, canResize: true);
        dock.Dock(new Border(), ToolWindowEdge.Right, 250, canResize: true);
        dock.Dock(new Border(), ToolWindowEdge.Bottom, 170, canResize: true);
        Dispatcher.UIThread.RunJobs();

        // The top and bottom tools each take a 12 px Drag Handle on top of their remembered size
        Assert.Equal(new Size(400, 324), dock.Reserved.CurrentValue);
        Assert.Equal(new Rect(150, 142, 600, 476), content.Bounds);
        // The slot each view sits in: the top one spans the width, the left one starts below it
        Assert.Equal(new Rect(0, 0, 1000, 142), ((Control)top.Parent!).Bounds);
        Assert.Equal(new Rect(0, 142, 150, 476), ((Control)left.Parent!).Bounds);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_SizeBelowTheMinimum_IsRaisedToIt()
    {
        var (dock, _, window) = CreateShownDock(800, 600);

        dock.Dock(new Border(), ToolWindowEdge.Bottom, 10, canResize: true);

        Assert.Equal(new Size(0, ToolWindowDock.MinimumDockedSize), dock.Reserved.CurrentValue);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_ToolThatCannotResize_TakesTheSizeOfItsContent()
    {
        var (dock, content, window) = CreateShownDock(800, 600);
        var view = new Border { Width = 180, Height = 90 };

        dock.Dock(view, ToolWindowEdge.Left, 400, canResize: false);
        Dispatcher.UIThread.RunJobs();

        // Its content and the line along its inner side
        Assert.Equal(new Size(180 + ToolWindowDock.EdgeLineThickness, 0), dock.Reserved.CurrentValue);
        Assert.Equal(620 - ToolWindowDock.EdgeLineThickness, content.Bounds.Width, precision: 6);
        Assert.Null(dock.Undock(view));
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_ToolThatCannotResizeAtTheBottom_TakesTheHeightItsContentNeedsAtTheDocksWidth()
    {
        // Ten items of 100 wrap to three a row at 300 wide: four rows, where an unlimited width would give one
        var (dock, _, window) = CreateShownDock(300, 600);
        var view = new WrapPanel();
        for (var i = 0; i < 10; i++)
        {
            view.Children.Add(new Border { Width = 100, Height = 20 });
        }

        dock.Dock(view, ToolWindowEdge.Bottom, null, canResize: false);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(80, view.Bounds.Height, precision: 6);
        Assert.True(dock.Reserved.CurrentValue.Height >= 80);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_ToolThatCannotResizeAsksForMoreThanTheRoom_LeavesTheContentItsLeastRoom()
    {
        var (dock, content, window) = CreateShownDock(800, 300);
        var view = new Border { Width = 180, Height = 500 };

        dock.Dock(view, ToolWindowEdge.Bottom, null, canResize: false);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(100, content.Bounds.Height, precision: 6);
        Assert.Equal(200, dock.Reserved.CurrentValue.Height, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_ToolThatCannotResizeChangesItsContent_ReservesTheNewSize()
    {
        var (dock, _, window) = CreateShownDock(800, 600);
        var view = new Border { Width = 180, Height = 90 };
        dock.Dock(view, ToolWindowEdge.Left, null, canResize: false);
        Dispatcher.UIThread.RunJobs();

        view.Width = 220;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(220 + ToolWindowDock.EdgeLineThickness, 0), dock.Reserved.CurrentValue);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_ToAnotherEdge_MovesItAndKeepsItsSize()
    {
        var (dock, _, window) = CreateShownDock(800, 600);
        var view = new Border();
        dock.Dock(view, ToolWindowEdge.Left, 260, canResize: true);

        var docked = dock.Dock(view, ToolWindowEdge.Right, null, canResize: true);

        Assert.True(docked);
        Assert.Equal(ToolWindowEdge.Right, dock.EdgeOf(view));
        Assert.DoesNotContain(ToolWindowEdge.Left, dock.TakenEdges);
        Assert.Equal(260, dock.ExtentAt(ToolWindowEdge.Right));
        window.Close();
    }

    [AvaloniaFact]
    public void Undock_GivesTheViewBackWithItsSize_AndFreesTheEdge()
    {
        var (dock, content, window) = CreateShownDock(800, 600);
        var view = new Border();
        dock.Dock(view, ToolWindowEdge.Right, 300, canResize: true);
        Dispatcher.UIThread.RunJobs();

        var size = dock.Undock(view);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(300, size);
        Assert.Empty(dock.TakenEdges);
        Assert.Null(view.Parent);
        Assert.Equal(default, dock.Reserved.CurrentValue);
        Assert.Equal(800, content.Bounds.Width, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void DockedViewContaining_AControlInsideADockedView_FindsTheView()
    {
        var (dock, content, window) = CreateShownDock(800, 600);
        var inner = new TextBox();
        var view = new Border { Child = inner };
        dock.Dock(view, ToolWindowEdge.Right, 300, canResize: true);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(view, dock.DockedViewContaining(inner));
        Assert.Null(dock.DockedViewContaining(content));
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_InAWindowThatFollowsItsContent_TheWindowGrowsByTheTool()
    {
        var dock = new ToolWindowDock();
        dock.Children.Add(new Border { Width = 400, Height = 300 });
        var window = new Window { Content = dock, SizeToContent = SizeToContent.WidthAndHeight };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new Size(400, 300), window.ClientSize);
        // Taller than the image, which must not make the window taller
        var view = new Border { MinHeight = 900 };

        dock.Dock(view, ToolWindowEdge.Right, 200, canResize: true);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(600, 300), window.ClientSize);
        window.Close();
    }

    [AvaloniaFact]
    public void ShowPreview_RightEdge_CoversTheRoomBetweenTheTopAndBottomTools()
    {
        var (dock, _, window) = CreateShownDock(800, 600);
        dock.Dock(new Border(), ToolWindowEdge.Top, 150, canResize: true);
        dock.Dock(new Border(), ToolWindowEdge.Bottom, 130, canResize: true);

        dock.ShowPreview(ToolWindowEdge.Right, 250);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(ToolWindowEdge.Right, dock.PreviewEdge);
        Assert.Equal(new Rect(550, 162, 250, 296), dock.PreviewBounds);
        window.Close();
    }

    [AvaloniaFact]
    public void ShowPreview_BottomEdge_SpansTheWidth()
    {
        var (dock, _, window) = CreateShownDock(800, 600);
        dock.Dock(new Border(), ToolWindowEdge.Left, 150, canResize: true);

        dock.ShowPreview(ToolWindowEdge.Bottom, 80);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Rect(0, 520, 800, 80), dock.PreviewBounds);
        window.Close();
    }

    [AvaloniaFact]
    public void ShowPreview_LeavesReservedAndContentUnchanged()
    {
        var (dock, content, window) = CreateShownDock(800, 600);
        dock.Dock(new Border(), ToolWindowEdge.Right, 300, canResize: true);
        Dispatcher.UIThread.RunJobs();
        var contentBounds = content.Bounds;

        dock.ShowPreview(ToolWindowEdge.Left, 200);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(300, 0), dock.Reserved.CurrentValue);
        Assert.Equal(contentBounds, content.Bounds);
        window.Close();
    }

    [AvaloniaFact]
    public void HidePreview_ClearsThePreview()
    {
        var (dock, _, window) = CreateShownDock(800, 600);
        dock.ShowPreview(ToolWindowEdge.Left, 200);
        Dispatcher.UIThread.RunJobs();

        dock.HidePreview();
        Dispatcher.UIThread.RunJobs();

        Assert.Null(dock.PreviewEdge);
        Assert.Equal(default, dock.PreviewBounds);
        window.Close();
    }

    [AvaloniaFact]
    public void DockedExtentFor_ResizableTool_IsTheRememberedSize()
    {
        var (dock, _, window) = CreateShownDock(800, 600);

        var extent = dock.DockedExtentFor(new Border(), ToolWindowEdge.Right, 300, canResize: true);

        Assert.Equal(300, extent, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void DockedExtentFor_ToolThatCannotResize_IsItsContentSize()
    {
        var (dock, _, window) = CreateShownDock(800, 600);
        var view = new Border { Width = 180, Height = 90 };

        var extent = dock.DockedExtentFor(view, ToolWindowEdge.Left, 400, canResize: false);

        Assert.Equal(180 + ToolWindowDock.EdgeLineThickness, extent, precision: 6);
        window.Close();
    }

    private static (ToolWindowDock Dock, Border Content, Window Window) CreateShownDock(double width, double height)
    {
        var content = new Border();
        var dock = new ToolWindowDock();
        dock.Children.Add(content);
        var window = new Window { Content = dock, Width = width, Height = height };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (dock, content, window);
    }
}
