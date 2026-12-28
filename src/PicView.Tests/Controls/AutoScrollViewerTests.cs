using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;

namespace PicView.Tests.Controls;

[Collection("Sequential")]
public class AutoScrollViewerTests
{
    public AutoScrollViewerTests()
    {
        SetDefaults();
    }

    // A hidden bar still leaves its direction scrollable, a disabled one does not
    [AvaloniaTheory]
    [InlineData(ScrollBarVisibility.Hidden, ScrollBarVisibility.Disabled, true)]
    [InlineData(ScrollBarVisibility.Disabled, ScrollBarVisibility.Hidden, true)]
    [InlineData(ScrollBarVisibility.Disabled, ScrollBarVisibility.Disabled, false)]
    public void MiddlePress_ScrollBarHidden_StartsAutoScroll(ScrollBarVisibility vertical,
        ScrollBarVisibility horizontal, bool expected)
    {
        var viewer = new AutoScrollViewer
        {
            VerticalScrollBarVisibility = vertical,
            HorizontalScrollBarVisibility = horizontal,
            Content = new Border { Width = 1000, Height = 1000 }
        };
        var window = new Window { Width = 200, Height = 200, Content = viewer };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            window.MouseDown(new Point(100, 100), MouseButton.Middle);

            Assert.Equal(expected, viewer.IsAutoScrolling);
        }
        finally
        {
            window.Close();
        }
    }
}
