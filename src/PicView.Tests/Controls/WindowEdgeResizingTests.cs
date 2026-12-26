using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;

namespace PicView.Tests.Controls;

/// <summary>
/// Resizing a window without decorations by its own edges, as on Linux.
/// </summary>
[Collection("Sequential")]
public class WindowEdgeResizingTests
{
    private const int Width = 400;
    private const int Height = 300;

    private sealed class Shown : IDisposable
    {
        public Shown(bool canResize = true)
        {
            Content = new Border { Background = Brushes.Red, Cursor = null };
            Content.PointerPressed += (_, _) => PressesOnContent++;
            Window = new Window { Width = Width, Height = Height, CanResize = canResize, Content = Content };
            WindowEdgeResizing.Attach(Window, () => Drags++);
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public Window Window { get; }
        public Border Content { get; }
        public int PressesOnContent { get; private set; }
        public int Drags { get; private set; }

        public void Drag(Point from, Point to)
        {
            Window.MouseMove(from);
            Window.MouseDown(from, MouseButton.Left);
            Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            Window.MouseUp(to, MouseButton.Left);
        }

        public void Dispose() => Window.Close();
    }

    [AvaloniaTheory]
    [InlineData(1, 150, WindowEdge.West)]
    [InlineData(399, 150, WindowEdge.East)]
    [InlineData(200, 1, WindowEdge.North)]
    [InlineData(200, 299, WindowEdge.South)]
    [InlineData(1, 1, WindowEdge.NorthWest)]
    [InlineData(399, 1, WindowEdge.NorthEast)]
    [InlineData(1, 299, WindowEdge.SouthWest)]
    [InlineData(399, 299, WindowEdge.SouthEast)]
    [InlineData(200, 150, null)]
    [InlineData(10, 10, null)]
    public void EdgeAt_TellsWhichEdgeOrCornerThePointIsAt(double x, double y, WindowEdge? expected) =>
        Assert.Equal(expected, WindowEdgeResizing.EdgeAt(new Point(x, y), new Size(Width, Height)));

    [AvaloniaFact]
    public void DraggingAnEdge_StartsAResize_AndKeepsThePressFromTheContent()
    {
        using var shown = new Shown();

        shown.Drag(new Point(1, 150), new Point(-20, 150));

        Assert.Equal(1, shown.Drags);
        Assert.Equal(0, shown.PressesOnContent);
    }

    // It would turn AutoFit off for nothing
    [AvaloniaFact]
    public void ClickingAnEdge_StartsNothing()
    {
        using var shown = new Shown();

        shown.Drag(new Point(1, 150), new Point(1, 150));
        shown.Window.MouseMove(new Point(200, 150));

        Assert.Equal(0, shown.Drags);
    }

    [AvaloniaFact]
    public void DraggingInside_IsLeftToTheContent()
    {
        using var shown = new Shown();

        shown.Drag(new Point(200, 150), new Point(100, 150));

        Assert.Equal(0, shown.Drags);
        Assert.Equal(1, shown.PressesOnContent);
    }

    [AvaloniaTheory]
    [InlineData(WindowState.Maximized)]
    [InlineData(WindowState.FullScreen)]
    public void AWindowThatFillsItsScreen_HasNoEdges(WindowState state)
    {
        using var shown = new Shown();
        shown.Window.WindowState = state;
        Dispatcher.UIThread.RunJobs();

        shown.Drag(new Point(1, 150), new Point(30, 150));

        Assert.Equal(0, shown.Drags);
        Assert.Equal(1, shown.PressesOnContent);
    }

    [AvaloniaFact]
    public void AWindowThatCannotResize_HasNoEdges()
    {
        using var shown = new Shown(canResize: false);

        shown.Drag(new Point(1, 150), new Point(-20, 150));

        Assert.Equal(0, shown.Drags);
        Assert.Equal(1, shown.PressesOnContent);
    }

    [AvaloniaFact]
    public void Cursor_ShowsTheEdge_AndIsGivenBackInside()
    {
        using var shown = new Shown();
        var own = new Cursor(StandardCursorType.Cross);
        shown.Window.Cursor = own;

        shown.Window.MouseMove(new Point(1, 150));
        Assert.Equal(new Cursor(StandardCursorType.SizeWestEast).ToString(), shown.Window.Cursor?.ToString());

        shown.Window.MouseMove(new Point(200, 1));
        Assert.Equal(new Cursor(StandardCursorType.SizeNorthSouth).ToString(), shown.Window.Cursor?.ToString());

        shown.Window.MouseMove(new Point(200, 150));
        Assert.Same(own, shown.Window.Cursor);
    }
}
