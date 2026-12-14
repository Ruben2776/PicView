using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Diagnostics;
using Avalonia.Layout;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Core.Gallery;

namespace PicView.Tests.Views;

/// <summary>
/// The dots standing in for the docked gallery fill their strip end to end: as many as fit with at least the
/// smallest gap, the leftover length shared out between them.
/// </summary>
[Collection("Sequential")]
public class GalleryDockDotsTests
{
    // The defaults, which the preview's styles start from
    private const double DotSize = 5;
    private const double MinGap = 4;
    private const double Inset = 12;

    [Fact]
    public void Fit_SideStripOfThePreview_HoldsSevenDots_FourApart()
    {
        // 83 px inside the frame's border, less 12 px at each end: 7 dots of 5 px and 6 gaps of 4 px
        var (count, gap) = GalleryDockDots.Fit(83, DotSize, MinGap, Inset);

        Assert.Equal(7, count);
        Assert.Equal(4, gap, 3);
    }

    [Fact]
    public void Fit_TopStripOfThePreview_FillsItsLength()
    {
        var (count, gap) = GalleryDockDots.Fit(288, DotSize, MinGap, Inset);

        Assert.Equal(29, count);
        // The leftover is shared out, so the last dot ends at the inset
        Assert.Equal(288 - 2 * Inset, count * DotSize + (count - 1) * gap, 3);
        Assert.True(gap >= MinGap);
    }

    [Fact]
    public void Fit_TooShortForTwo_DrawsOneOrNone()
    {
        Assert.Equal(1, GalleryDockDots.Fit(2 * Inset + DotSize, DotSize, MinGap, Inset).Count);
        Assert.Equal(0, GalleryDockDots.Fit(0, DotSize, MinGap, Inset).Count);
    }

    [Fact]
    public void Fit_LargerDotsAndGaps_FitFewer()
    {
        Assert.Equal(5, GalleryDockDots.Fit(83, 6, 7, 12).Count);
        Assert.Equal(0, GalleryDockDots.Fit(83, 0, MinGap, Inset).Count);
    }

    [Fact]
    public void Fit_GapThatCancelsTheDot_DrawsNoMoreThanOnePerPixel()
    {
        // A gap of minus the dot's size would divide by zero
        var (count, gap) = GalleryDockDots.Fit(83, DotSize, -DotSize, Inset);

        Assert.InRange(count, 0, 83);
        Assert.True(gap >= 0);
    }

    [Fact]
    public void Fit_TinyDotsWithNoGap_DrawNoMoreThanOnePerPixel()
    {
        Assert.InRange(GalleryDockDots.Fit(288, 0.001, 0, Inset).Count, 0, 288);
    }

    [Fact]
    public void Fit_NotANumber_DrawsNothing()
    {
        Assert.Equal(0, GalleryDockDots.Fit(double.NaN, DotSize, MinGap, Inset).Count);
        Assert.Equal(0, GalleryDockDots.Fit(83, double.NaN, MinGap, Inset).Count);
        Assert.Equal(0, GalleryDockDots.Fit(83, DotSize, double.NaN, Inset).Count);
        Assert.Equal(0, GalleryDockDots.Fit(83, DotSize, MinGap, double.NaN).Count);
    }

    [AvaloniaFact]
    public void Preview_SidesAndTopOrBottom_TakeTheirOwnStyle()
    {
        var side = new GalleryDockPreview { Position = GalleryDockPosition.Left };
        var top = new GalleryDockPreview { Position = GalleryDockPosition.Top };
        var window = new Window { Content = new StackPanel { Children = { side, top } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var sideDots = side.FindControl<GalleryDockDots>("Dots")!;
            var topDots = top.FindControl<GalleryDockDots>("Dots")!;
            // Set by the preview's styles, which select on the orientation, not left at the defaults
            BindingPriority[] fromAStyle = [BindingPriority.Style, BindingPriority.StyleTrigger];
            foreach (var property in new[]
                     {
                         GalleryDockDots.DotSizeProperty, GalleryDockDots.MinGapProperty, GalleryDockDots.InsetProperty
                     })
            {
                Assert.Contains(sideDots.GetDiagnostic(property).Priority, fromAStyle);
                Assert.Contains(topDots.GetDiagnostic(property).Priority, fromAStyle);
            }
            Assert.NotNull(sideDots.Fill);
            Assert.NotNull(topDots.Fill);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Preview_DotsSpanTheStripsWholeLength()
    {
        foreach (var (position, length, orientation) in new[]
                 {
                     (GalleryDockPosition.Bottom, 288d, Orientation.Horizontal),
                     (GalleryDockPosition.Left, 83d, Orientation.Vertical)
                 })
        {
            var preview = new GalleryDockPreview { Position = position };
            var window = new Window { Content = preview };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var dots = preview.FindControl<GalleryDockDots>("Dots")!;
                Assert.Equal(orientation, dots.Orientation);
                Assert.Equal(length,
                    orientation == Orientation.Horizontal ? dots.Bounds.Width : dots.Bounds.Height, 3);
            }
            finally
            {
                window.Close();
            }
        }
    }
}
