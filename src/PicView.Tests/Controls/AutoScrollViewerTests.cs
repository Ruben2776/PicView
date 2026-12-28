using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Decorations;
using PicView.Tests.Navigation;
using R3;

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

    [AvaloniaFact]
    public void MiddlePress_FirstShown_ScrollsAndShowsTheSign()
        => WithViewer((window, viewer, clock) => AssertAutoScrolls(window, viewer, clock));

    [AvaloniaFact]
    public void MiddlePress_DetachedAndShownAgain_ScrollsAndShowsTheSign()
        => WithViewer((window, viewer, clock) =>
        {
            Detach(window, viewer);
            Attach(window, viewer);

            AssertAutoScrolls(window, viewer, clock);
        });

    // Leaving while it scrolls ends it, so the next press starts it again instead of stopping it
    [AvaloniaFact]
    public void Detached_WhileAutoScrolling_StopsAndStartsAgainOnTheNextPress()
        => WithViewer((window, viewer, clock) =>
        {
            AssertAutoScrolls(window, viewer, clock);

            Detach(window, viewer);

            Assert.False(viewer.IsAutoScrolling);
            var offset = viewer.Offset;
            clock.Advance(TimeSpan.FromMilliseconds(160));
            Assert.Equal(offset, viewer.Offset);

            Attach(window, viewer);
            AssertAutoScrolls(window, viewer, clock);
        });

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void WindowDeactivated_WhileShown_StopsAutoScroll(bool isShownAgain)
        => WithViewer((window, viewer, _) =>
        {
            if (isShownAgain)
            {
                Detach(window, viewer);
                Attach(window, viewer);
            }

            viewer.IsAutoScrolling = true;
            Deactivate(window);

            Assert.False(viewer.IsAutoScrolling);
        });

    // A window that still reached the viewer would keep it, and the tab it was in, alive
    [AvaloniaFact]
    public void WindowDeactivated_AfterDetach_NoLongerReachesTheViewer()
        => WithViewer((window, viewer, _) =>
        {
            Detach(window, viewer);

            viewer.IsAutoScrolling = true;
            Deactivate(window);

            Assert.True(viewer.IsAutoScrolling);
        });

    private static void Detach(Window window, AutoScrollViewer viewer)
    {
        window.Content = null;
        Dispatcher.UIThread.RunJobs();
        Assert.False(viewer.IsAttachedToVisualTree());
    }

    private static void Attach(Window window, AutoScrollViewer viewer)
    {
        window.Content = viewer;
        Dispatcher.UIThread.RunJobs();
        Assert.True(viewer.IsAttachedToVisualTree());
    }

    // The headless window is deactivated by hiding it
    private static void Deactivate(Window window)
    {
        var wasDeactivated = false;
        window.Deactivated += (_, _) => wasDeactivated = true;
        window.Hide();
        Dispatcher.UIThread.RunJobs();
        Assert.True(wasDeactivated);
    }

    // Clicks the middle button and moves past the 20 px dead zone
    private static void AssertAutoScrolls(Window window, AutoScrollViewer viewer, ManualTimeProvider clock)
    {
        var sign = viewer.GetVisualDescendants().OfType<AutoScrollSign>().Single();
        var before = viewer.Offset.Y;

        window.MouseDown(new Point(100, 100), MouseButton.Middle);
        window.MouseUp(new Point(100, 100), MouseButton.Middle);
        window.MouseMove(new Point(100, 160));
        clock.Advance(TimeSpan.FromMilliseconds(160));
        Dispatcher.UIThread.RunJobs();

        Assert.True(viewer.IsAutoScrolling);
        Assert.True(viewer.Offset.Y > before, $"{viewer.Offset.Y} should be below {before}");
        Assert.True(sign.IsVisible);
    }

    private static void WithViewer(Action<Window, AutoScrollViewer, ManualTimeProvider> test)
    {
        // The app runs R3's timers on the UI thread; here the test advances them
        var clock = new ManualTimeProvider();
        var previous = ObservableSystem.DefaultTimeProvider;
        ObservableSystem.DefaultTimeProvider = clock;
        var viewer = new AutoScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            Content = new Border { Width = 100, Height = 2000 }
        };
        var window = new Window { Width = 200, Height = 200, Content = viewer };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            test(window, viewer, clock);
        }
        finally
        {
            window.Close();
            ObservableSystem.DefaultTimeProvider = previous;
        }
    }
}
