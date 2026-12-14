using Avalonia.Controls;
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
    [Fact]
    public void Fit_SideStripOfThePreview_HoldsSevenDots_FourApart()
    {
        // 83 px inside the frame's border, less 12 px at each end: 7 dots of 5 px and 6 gaps of 4 px
        var (count, gap) = GalleryDockDots.Fit(83);

        Assert.Equal(7, count);
        Assert.Equal(4, gap, 3);
    }

    [Fact]
    public void Fit_TopStripOfThePreview_FillsItsLength()
    {
        var (count, gap) = GalleryDockDots.Fit(288);

        Assert.Equal(29, count);
        // The leftover is shared out, so the last dot ends at the inset
        Assert.Equal(288 - 2 * GalleryDockDots.Inset, count * GalleryDockDots.DotSize + (count - 1) * gap, 3);
        Assert.True(gap >= GalleryDockDots.MinGap);
    }

    [Fact]
    public void Fit_TooShortForTwo_DrawsOneOrNone()
    {
        Assert.Equal(1, GalleryDockDots.Fit(2 * GalleryDockDots.Inset + GalleryDockDots.DotSize).Count);
        Assert.Equal(0, GalleryDockDots.Fit(0).Count);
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
