using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;

namespace PicView.Tests.ToolWindows;

/// <summary>
/// An Adaptive View is compact when what its wide layout needs, measured from its content, does not fit its width.
/// </summary>
public class AdaptiveViewTests
{
    // Two equal columns 50 apart, as the resize view's: the wide layout needs twice its widest cell and the spacing
    private static (AdaptiveView View, Border Left, Window Window) TwoColumns(double leftWidth, double rightMinWidth)
    {
        var left = new Border { Width = leftWidth };
        var right = new Border { MinWidth = rightMinWidth, HorizontalAlignment = HorizontalAlignment.Stretch };
        Grid.SetColumn(right, 1);
        var grid = new ProportionalGrid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 50 };
        grid.Children.Add(left);
        grid.Children.Add(right);
        var view = new AdaptiveView { Content = grid };
        // In a window, so its template is applied
        var window = new Window { Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (view, left, window);
    }

    private static void LayOut(Window window, double width)
    {
        window.Width = width;
        window.Height = 500;
        window.UpdateLayout();
    }

    [AvaloniaFact]
    public void Free_IsWide_AtItsPreferredWidth()
    {
        var (view, _, window) = TwoColumns(100, 100);
        view.PreferredWidth = 460;

        view.Measure(Size.Infinity);

        Assert.False(view.IsCompact);
        Assert.Equal(460, view.DesiredSize.Width);
        window.Close();
    }

    [AvaloniaFact]
    public void Free_AsksForMoreThanItPrefers_WhenItsContentNeedsIt()
    {
        var (view, _, window) = TwoColumns(300, 100);
        view.PreferredWidth = 460;

        view.Measure(Size.Infinity);

        Assert.False(view.IsCompact);
        Assert.Equal(650, view.DesiredSize.Width);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(250, false)]
    [InlineData(249, true)]
    public void Width_PicksTheLayout(double width, bool compact)
    {
        var (view, _, window) = TwoColumns(100, 100);

        view.Measure(new Size(width, 500));

        Assert.Equal(compact, view.IsCompact);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(390, false)]
    [InlineData(389, true)]
    public void WideCell_InEqualColumns_NeedsTwiceItsWidth(double width, bool compact)
    {
        // A label of 170 beside a field of 130: the columns are equal, so less than 390 cuts the label
        var (view, _, window) = TwoColumns(170, 130);

        view.Measure(new Size(width, 500));

        Assert.Equal(compact, view.IsCompact);
        window.Close();
    }

    [AvaloniaFact]
    public void Widened_TurnsWideAgain()
    {
        var (view, _, window) = TwoColumns(100, 100);
        view.Measure(new Size(200, 500));
        Assert.True(view.IsCompact);

        view.Measure(new Size(400, 500));

        Assert.False(view.IsCompact);
        window.Close();
    }

    [AvaloniaFact]
    public void ContentThatShrinks_WhileCompact_TurnsWideWhenItFits()
    {
        var (view, left, window) = TwoColumns(300, 100);
        LayOut(window, 400);
        Assert.True(view.IsCompact);

        left.Width = 100;
        window.UpdateLayout();

        Assert.False(view.IsCompact);
        window.Close();
    }

    [AvaloniaFact]
    public void ContentThatGrows_TurnsCompact()
    {
        var (view, left, window) = TwoColumns(100, 100);
        LayOut(window, 400);
        Assert.False(view.IsCompact);

        left.Width = 300;
        window.UpdateLayout();

        Assert.True(view.IsCompact);
        window.Close();
    }
}
