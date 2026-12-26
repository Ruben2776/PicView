using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Core.Sizing;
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
        Assert.Equal(300, dock.ReservedWidth.CurrentValue);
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
        Assert.Equal(200, dock.ReservedWidth.CurrentValue);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_ToolsAtBothSides_ReserveTheirWidth_AndTakeTheWholeHeight()
    {
        var (dock, content, window) = CreateShownDock(1000, 800);
        var left = new Border();

        dock.Dock(left, ToolWindowEdge.Left, 150, canResize: true);
        dock.Dock(new Border(), ToolWindowEdge.Right, 250, canResize: true);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(400, dock.ReservedWidth.CurrentValue);
        Assert.Equal(new Rect(150, 0, 600, 800), content.Bounds);
        // The slot the view sits in, through the panel that layers the handle over it
        Assert.Equal(new Rect(0, 0, 150, 800), ((Control)left.Parent!.Parent!).Bounds);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_SizeBelowTheMinimum_IsRaisedToIt()
    {
        var (dock, _, window) = CreateShownDock(800, 600);

        dock.Dock(new Border(), ToolWindowEdge.Left, 10, canResize: true);

        Assert.Equal(ToolWindowDock.MinimumDockedSize, dock.ReservedWidth.CurrentValue);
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
        Assert.Equal(180 + ToolWindowDock.EdgeLineThickness, dock.ReservedWidth.CurrentValue);
        Assert.Equal(620 - ToolWindowDock.EdgeLineThickness, content.Bounds.Width, precision: 6);
        Assert.Null(dock.Undock(view));
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_ToolThatCannotResizeAsksForMoreThanTheRoom_LeavesTheContentItsLeastRoom()
    {
        var (dock, content, window) = CreateShownDock(800, 300);
        var view = new Border { Width = 900, Height = 90 };

        dock.Dock(view, ToolWindowEdge.Left, null, canResize: false);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(100, content.Bounds.Width, precision: 6);
        Assert.Equal(700, dock.ReservedWidth.CurrentValue, precision: 6);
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

        Assert.Equal(220 + ToolWindowDock.EdgeLineThickness, dock.ReservedWidth.CurrentValue);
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
        Assert.Equal(0, dock.ReservedWidth.CurrentValue);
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
    public void ShowPreview_RightSide_CoversItsWidthTheWholeHeight()
    {
        var (dock, _, window) = CreateShownDock(800, 600);
        dock.Dock(new Border(), ToolWindowEdge.Left, 150, canResize: true);

        dock.ShowPreview(ToolWindowEdge.Right, 250);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(ToolWindowEdge.Right, dock.PreviewEdge);
        Assert.Equal(new Rect(550, 0, 250, 600), dock.PreviewBounds);
        window.Close();
    }

    [AvaloniaFact]
    public void ShowPreview_LeavesTheReservedWidthAndContentUnchanged()
    {
        var (dock, content, window) = CreateShownDock(800, 600);
        dock.Dock(new Border(), ToolWindowEdge.Right, 300, canResize: true);
        Dispatcher.UIThread.RunJobs();
        var contentBounds = content.Bounds;

        dock.ShowPreview(ToolWindowEdge.Left, 200);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(300, dock.ReservedWidth.CurrentValue);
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

    [AvaloniaFact]
    public void Dock_FixedWidth_TakesItsPreferredWidth_AndRemembersNoSize()
    {
        var (dock, content, window) = CreateShownDock(1200, 600);
        var view = new Border();

        dock.Dock(view, ToolWindowEdge.Right, 800, canResize: true, new DockedWidth(500, 300));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(500 + ToolWindowDock.EdgeLineThickness, dock.ReservedWidth.CurrentValue);
        Assert.Equal(500, view.Bounds.Width, precision: 6);
        Assert.Equal(700 - ToolWindowDock.EdgeLineThickness, content.Bounds.Width, precision: 6);
        Assert.Null(dock.Undock(view));
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_FixedWidth_NarrowingWindow_NarrowsTheToolBeforeTheContent()
    {
        var (dock, content, window) = CreateShownDock(1200, 600);
        var view = new Border();
        dock.Dock(view, ToolWindowEdge.Left, null, canResize: false, new DockedWidth(500, 300));
        Dispatcher.UIThread.RunJobs();
        var contentWidth = content.Bounds.Width;

        window.Width = 1000;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(300, view.Bounds.Width, precision: 6);
        Assert.Equal(contentWidth, content.Bounds.Width, precision: 6);

        // At its least width, the content gives up the rest
        window.Width = 900;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(300, view.Bounds.Width, precision: 6);
        Assert.Equal(contentWidth - 100, content.Bounds.Width, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_FixedWidth_WideningWindow_GrowsTheToolBackBeforeTheContent()
    {
        var (dock, content, window) = CreateShownDock(1200, 600);
        var view = new Border();
        dock.Dock(view, ToolWindowEdge.Right, null, canResize: false, new DockedWidth(500, 300));
        Dispatcher.UIThread.RunJobs();
        window.Width = 900;
        Dispatcher.UIThread.RunJobs();
        var contentWidth = content.Bounds.Width;

        window.Width = 1000;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(400, view.Bounds.Width, precision: 6);
        Assert.Equal(contentWidth, content.Bounds.Width, precision: 6);

        // Back at its preferred width, the content takes the rest
        window.Width = 1300;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(500, view.Bounds.Width, precision: 6);
        Assert.Equal(contentWidth + 200, content.Bounds.Width, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_FixedWidthBesideAnImage_TakesTheUnusedSpace()
    {
        var (dock, content, window) = CreateShownDock(1200, 600);
        dock.SetUnusedSpace(600, double.NaN);
        var view = new Border();

        dock.Dock(view, ToolWindowEdge.Right, null, canResize: false, new DockedWidth(500, 300));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(600, dock.ReservedWidth.CurrentValue, precision: 6);
        Assert.Equal(600, content.Bounds.Width, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_FixedWidthBesideAnImage_GrowsAndNarrowsWithTheUnusedSpace()
    {
        var (dock, content, window) = CreateShownDock(1200, 600);
        dock.SetUnusedSpace(600, double.NaN);
        var view = new Border();
        dock.Dock(view, ToolWindowEdge.Left, null, canResize: false, new DockedWidth(500, 300));
        Dispatcher.UIThread.RunJobs();

        window.Width = 1500;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(900, dock.ReservedWidth.CurrentValue, precision: 6);
        Assert.Equal(600, content.Bounds.Width, precision: 6);

        // Down to its minimum, after which the image gives up its width
        window.Width = 800;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(300 + ToolWindowDock.EdgeLineThickness, dock.ReservedWidth.CurrentValue, precision: 6);
        Assert.Equal(500 - ToolWindowDock.EdgeLineThickness, content.Bounds.Width, precision: 6);

        // A larger image leaves less
        window.Width = 1200;
        dock.SetUnusedSpace(800, double.NaN);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(400, dock.ReservedWidth.CurrentValue, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_FixedWidthBesideAnAutoFitWindow_TakesTheScreensUnusedSpaceUpToItsMost()
    {
        var (dock, _, window) = CreateShownDock(1200, 600);
        dock.SetUnusedSpace(1000, 700);
        var view = new Border();

        dock.Dock(view, ToolWindowEdge.Right, null, canResize: false, new DockedWidth(500, 300, SizeDefaults.DockedAutoFitMaximumWidth));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(700, dock.ReservedWidth.CurrentValue, precision: 6);

        dock.SetUnusedSpace(1000, 1500);
        Assert.Equal(SizeDefaults.DockedAutoFitMaximumWidth + ToolWindowDock.EdgeLineThickness, dock.ReservedWidth.CurrentValue, precision: 6);

        dock.SetUnusedSpace(1000, 50);
        Assert.Equal(300 + ToolWindowDock.EdgeLineThickness, dock.ReservedWidth.CurrentValue, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void SetUnusedSpace_GivesTheToolItsWidthAtOnce_BeforeTheNextLayout()
    {
        var (dock, _, window) = CreateShownDock(1200, 600);
        dock.SetUnusedSpace(600, double.NaN);
        dock.Dock(new Border(), ToolWindowEdge.Right, null, canResize: false, new DockedWidth(500, 300));
        Dispatcher.UIThread.RunJobs();

        dock.SetUnusedSpace(1000, double.NaN);

        Assert.Equal(300 + ToolWindowDock.EdgeLineThickness, dock.ReservedWidth.CurrentValue, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Dock_FixedWidthBesideAnAutoFitWindow_LeavesWhatTheOtherSideTakes()
    {
        var (dock, _, window) = CreateShownDock(1200, 600);
        dock.Dock(new Border(), ToolWindowEdge.Left, 200, canResize: true);
        dock.SetUnusedSpace(double.NaN, 700);

        dock.Dock(new Border(), ToolWindowEdge.Right, null, canResize: false, new DockedWidth(500, 300, 900));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(200 + 500, dock.ReservedWidth.CurrentValue, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void DockedExtentFor_FixedWidth_IsItsPreferredWidth()
    {
        var (dock, _, window) = CreateShownDock(1200, 600);

        var extent = dock.DockedExtentFor(new Border { Width = 900 }, ToolWindowEdge.Left, 800, canResize: true,
            new DockedWidth(500, 300));

        Assert.Equal(500 + ToolWindowDock.EdgeLineThickness, extent);
        window.Close();
    }

    [AvaloniaFact]
    public void LeastDockWidth_FixedWidthTool_IsItsMinimumWhatTheOtherSideTakesAndTheContentsLeastRoom()
    {
        var (dock, _, window) = CreateShownDock(1200, 600);
        dock.Dock(new Border(), ToolWindowEdge.Left, 200, canResize: true);
        Assert.Equal(0, dock.LeastDockWidth.CurrentValue);

        var view = new Border();
        dock.Dock(view, ToolWindowEdge.Right, null, canResize: false, new DockedWidth(500, 300));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(300 + ToolWindowDock.EdgeLineThickness + 200 + 100, dock.LeastDockWidth.CurrentValue, precision: 6);

        dock.Undock(view);

        Assert.Equal(0, dock.LeastDockWidth.CurrentValue);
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
