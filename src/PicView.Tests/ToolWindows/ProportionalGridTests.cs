using Avalonia;
using Avalonia.Controls;
using PicView.Avalonia.CustomControls;

namespace PicView.Tests.ToolWindows;

/// <summary>
/// With no limit on its width, a Proportional Grid asks for the width at which each star column fits its content in
/// its share; a <see cref="Grid"/> asks only for the sum of its columns' content.
/// </summary>
public class ProportionalGridTests
{
    private static ProportionalGrid Grid(string columns, double spacing, params (int Column, int Span, double Width)[] cells)
    {
        var grid = new ProportionalGrid { ColumnDefinitions = new ColumnDefinitions(columns), ColumnSpacing = spacing };
        foreach (var (column, span, width) in cells)
        {
            var cell = new Border { Width = width };
            global::Avalonia.Controls.Grid.SetColumn(cell, column);
            global::Avalonia.Controls.Grid.SetColumnSpan(cell, span);
            grid.Children.Add(cell);
        }

        return grid;
    }

    [AvaloniaFact]
    public void EqualStars_AskForTwiceTheWidestCell()
    {
        var grid = Grid("*,*", 50, (0, 1, 170), (1, 1, 130));

        grid.Measure(Size.Infinity);

        Assert.Equal(390, grid.DesiredSize.Width);
    }

    [AvaloniaTheory]
    [InlineData(double.PositiveInfinity, false)]
    [InlineData(390, false)]
    [InlineData(389, true)]
    public void StacksWhenNarrow_StacksWhereItsColumnsDoNotFit(double width, bool stacked)
    {
        var grid = Grid("*,*", 50, (0, 1, 170), (1, 1, 130));
        grid.StacksWhenNarrow = true;

        grid.Measure(new Size(width, 500));

        Assert.Equal(stacked, grid.IsStacked);
        // It asks only for what its stacked layout needs, so it never makes what holds it wider
        Assert.Equal(170, grid.DesiredSize.Width);
    }

    [AvaloniaFact]
    public void WeightedStars_KeepTheirWeights()
    {
        // The second column is twice the first, so 100 in it makes the first 50
        var grid = Grid("*,2*", 0, (0, 1, 40), (1, 1, 100));

        grid.Measure(Size.Infinity);

        Assert.Equal(150, grid.DesiredSize.Width);
    }

    [AvaloniaFact]
    public void AutoColumn_TakesItsWidestCell_BesideTheStars()
    {
        // As the resize form: Width | link | Height
        var grid = Grid("*,Auto,*", 0, (0, 1, 130), (1, 1, 50), (2, 1, 160));

        grid.Measure(Size.Infinity);

        Assert.Equal(160 * 2 + 50, grid.DesiredSize.Width);
    }

    [AvaloniaFact]
    public void SpanningCell_SharesItsWidthAcrossItsStars()
    {
        var grid = Grid("*,*", 20, (0, 2, 220), (0, 1, 50));

        grid.Measure(Size.Infinity);

        Assert.Equal(220, grid.DesiredSize.Width);
    }

    [AvaloniaFact]
    public void Limited_IsMeasuredAsAGrid()
    {
        var grid = Grid("*,*", 50, (0, 1, 170), (1, 1, 130));

        grid.Measure(new Size(300, 100));

        Assert.True(grid.DesiredSize.Width <= 390);
    }
}
