using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.CustomControls.Zoom;

namespace PicView.Tests.Controls;

/// <summary>
/// The zoom control reports each change of its scale through one event (ADR-0016), so the viewer can set the tab's
/// Zoom Factor at once instead of polling the scale every frame.
/// </summary>
[Collection("Sequential")]
public class ZoomPanControlTests
{
    public ZoomPanControlTests()
    {
        SetDefaults();
    }

    [AvaloniaFact]
    public void ZoomIn_FromOne_RaisesTheNewScale()
    {
        var control = Control(out var raised);

        control.ZoomIn();

        Assert.Equal([1.2], raised);
        Assert.Equal(1.2, control.Scale);
    }

    [AvaloniaFact]
    public void ResetZoomSlim_FromAZoomedControl_RaisesOne()
    {
        var control = Control(out var raised);
        control.ZoomIn();
        raised.Clear();

        control.ResetZoomSlim();
        control.ResetZoomSlim();

        Assert.Equal([1.0], raised);
    }

    [AvaloniaFact]
    public void ZoomOut_AtOneWithAvoidZoomingOut_RaisesNothing()
    {
        Settings.Zoom.AvoidZoomingOut = true;
        var control = Control(out var raised);

        control.ZoomOut();

        Assert.Empty(raised);
    }

    [AvaloniaFact]
    public void ZoomToFactor_InsideTheDeadzone_RaisesTheExactFactor()
    {
        var control = Control(out var raised);

        control.ZoomToFactor(1.03); // DeadzoneTolerance defaults to 0.05

        Assert.Equal([1.03], raised);
    }

    [AvaloniaFact]
    public void ZoomToFactor_BelowOneWithAvoidZoomingOut_StaysAtOne()
    {
        Settings.Zoom.AvoidZoomingOut = true;
        var control = Control(out var raised);

        control.ZoomToFactor(0.5);

        Assert.Empty(raised);
        Assert.Equal(1.0, control.Scale);
    }

    [AvaloniaFact]
    public void ZoomToFactor_BelowOneWithoutAvoidZoomingOut_RaisesIt()
    {
        Settings.Zoom.AvoidZoomingOut = false;
        var control = Control(out var raised);

        control.ZoomToFactor(0.5);

        Assert.Equal([0.5], raised);
    }

    [AvaloniaTheory]
    [InlineData(double.NaN)]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    public void ZoomToFactor_InvalidFactor_RaisesNothing(double factor)
    {
        Settings.Zoom.AvoidZoomingOut = false;
        var control = Control(out var raised);

        control.ZoomToFactor(factor);

        Assert.Empty(raised);
    }

    [AvaloniaFact]
    public void ZoomWithPointerWheelCore_In_RaisesOnePlusTheZoomSpeed()
    {
        Settings.Zoom.ZoomSpeed = 0.3;
        var control = Control(out var raised);

        control.ZoomWithPointerWheelCore(isZoomIn: true, new Point(0, 0));

        Assert.Equal([1.3], raised);
    }

    [Theory]
    // host, left pressed, scale, modifiers, Space held, aligning, unrestricted => pans
    [InlineData(ZoomPanHost.ImageViewer, true, 2.0, KeyModifiers.None, false, false, false, true)]
    [InlineData(ZoomPanHost.ImageViewer, true, 2.0, KeyModifiers.Shift, false, false, false, false)]
    [InlineData(ZoomPanHost.ImageViewer, true, 1.0, KeyModifiers.None, false, false, false, false)]
    [InlineData(ZoomPanHost.ImageViewer, false, 2.0, KeyModifiers.None, false, false, false, false)]
    [InlineData(ZoomPanHost.Crop, true, 2.0, KeyModifiers.None, false, false, false, false)]
    [InlineData(ZoomPanHost.Crop, true, 2.0, KeyModifiers.None, true, false, false, true)]
    [InlineData(ZoomPanHost.Crop, true, 2.0, KeyModifiers.Shift, true, false, false, true)]
    [InlineData(ZoomPanHost.Crop, true, 1.0, KeyModifiers.None, true, false, false, false)]
    [InlineData(ZoomPanHost.Crop, true, 0.5, KeyModifiers.None, true, false, false, false)]
    [InlineData(ZoomPanHost.Comparison, true, 2.0, KeyModifiers.None, false, false, false, true)]
    [InlineData(ZoomPanHost.Comparison, true, 2.0, KeyModifiers.None, false, true, false, false)]
    [InlineData(ZoomPanHost.Comparison, true, 2.0, KeyModifiers.Shift, false, false, false, false)]
    [InlineData(ZoomPanHost.Comparison, true, 1.0, KeyModifiers.None, false, false, false, false)]
    [InlineData(ZoomPanHost.ImageViewer, true, 1.0, KeyModifiers.None, false, false, true, true)]
    [InlineData(ZoomPanHost.ImageViewer, true, 0.5, KeyModifiers.None, false, false, true, true)]
    [InlineData(ZoomPanHost.ImageViewer, true, 1.0, KeyModifiers.Shift, false, false, true, false)]
    [InlineData(ZoomPanHost.Comparison, true, 1.0, KeyModifiers.None, false, false, true, true)]
    [InlineData(ZoomPanHost.Comparison, true, 1.0, KeyModifiers.None, false, true, true, false)]
    [InlineData(ZoomPanHost.Crop, true, 1.0, KeyModifiers.None, true, false, true, false)]
    internal void StartsPan_HostAndInput_FollowsTheHost(ZoomPanHost host, bool left, double scale,
        KeyModifiers modifiers, bool space, bool aligning, bool unrestricted, bool expected)
        => Assert.Equal(expected,
            ZoomPanControl.StartsPan(host, left, scale, modifiers, space, aligning, isUnrestricted: unrestricted));

    [AvaloniaFact]
    public void Press_CropHostWithoutSpace_DoesNotPan()
        => Hosted(ZoomPanHost.Crop, (window, control, _) =>
        {
            Drag(window);

            Assert.Equal(-200, control.TranslateX);
        });

    [AvaloniaFact]
    public void Press_CropHostWithSpaceHeld_PansAndHandlesThePress()
        => Hosted(ZoomPanHost.Crop, (window, control, child) =>
        {
            var pressed = 0;
            child.PointerPressed += (_, _) => pressed++;
            Space(window, down: true);

            Drag(window);

            Assert.Equal(-250, control.TranslateX);
            Assert.Equal(0, pressed);
        });

    [AvaloniaFact]
    public void Press_ImageViewerHost_PansWithoutSpace()
        => Hosted(ZoomPanHost.ImageViewer, (window, control, _) =>
        {
            Drag(window);

            Assert.Equal(-250, control.TranslateX);
        });

    [AvaloniaFact]
    public void SpaceReleased_ClearsIsSpaceHeld()
        => Hosted(ZoomPanHost.Crop, (window, control, _) =>
        {
            var changes = new List<bool>();
            control.SpaceHeldChanged += changes.Add;

            Space(window, down: true);
            Space(window, down: true);
            Space(window, down: false);

            Assert.False(control.IsSpaceHeld);
            Assert.Equal([true, false], changes);
        });

    [AvaloniaFact]
    public void OnWindowDeactivated_WithSpaceHeld_ClearsIt()
        => Hosted(ZoomPanHost.Crop, (window, control, _) =>
        {
            // The window never sees Space released once another window, a dialog or a menu has the keyboard
            Space(window, down: true);

            control.OnWindowDeactivated();
            Drag(window);

            Assert.False(control.IsSpaceHeld);
            Assert.Equal(-200, control.TranslateX);
        });

    [AvaloniaFact]
    public void Space_ImageViewerHost_IsNotTracked()
        => Hosted(ZoomPanHost.ImageViewer, (window, control, _) =>
        {
            Space(window, down: true);

            Assert.False(control.IsSpaceHeld);
        });

    [AvaloniaFact]
    public void SetView_ThenViewCentre_RoundTrips()
        => Hosted(ZoomPanHost.Crop, (_, control, _) =>
        {
            control.ShowChildAt(2, new Point(100, 75));

            Assert.Equal(2, control.Scale);
            Assert.Equal(new Point(100, 75), control.ViewCenter);
            Assert.Equal(new Rect(0, 0, 200, 150), control.VisibleChildRect);
        });

    [AvaloniaFact]
    public void ZoomIn_CropHostWithAnimatedZoomOn_SetsNoTransitions()
    {
        Settings.Zoom.IsZoomAnimated = true;
        Hosted(ZoomPanHost.Crop, (_, control, child) =>
        {
            control.ZoomIn();
            control.ZoomIn();

            var group = Assert.IsType<TransformGroup>(child.RenderTransform);
            Assert.All(group.Children, transform => Assert.Null(((Animatable)transform).Transitions));
        });
    }

    [AvaloniaFact]
    public void ZoomIn_ImageViewerHostWithAnimatedZoomOn_SetsTransitions()
    {
        Settings.Zoom.IsZoomAnimated = true;
        Hosted(ZoomPanHost.ImageViewer, (_, control, child) =>
        {
            control.ZoomIn();
            control.ZoomIn();

            var group = Assert.IsType<TransformGroup>(child.RenderTransform);
            Assert.All(group.Children, transform => Assert.NotNull(((Animatable)transform).Transitions));
        });
    }

    [AvaloniaFact]
    public void Pan_RaisesViewChanged()
        => Hosted(ZoomPanHost.ImageViewer, (window, control, _) =>
        {
            var raised = 0;
            control.ViewChanged += () => raised++;

            Drag(window);

            Assert.True(raised > 0);
        });

    [AvaloniaFact]
    public void Initialize_WithoutAPreviewer_Zooms()
        => Hosted(ZoomPanHost.Crop, (_, control, _) =>
        {
            control.SetScaleImmediate(1);
            var raised = new List<double>();
            control.ScaleChanged += raised.Add;

            control.ZoomIn();

            Assert.Equal([1.2], raised);
        });

    [AvaloniaFact]
    public void Pan_Unrestricted_PassesTheEdge()
    {
        Settings.Zoom.IsPanningUnrestricted = true;
        Hosted(ZoomPanHost.ImageViewer, (window, control, _) =>
        {
            DragRight400(window);

            Assert.Equal(200, control.TranslateX);
        });
    }

    [AvaloniaFact]
    public void Pan_UnrestrictedAtScaleOne_Pans()
    {
        Settings.Zoom.IsPanningUnrestricted = true;
        Hosted(ZoomPanHost.ImageViewer, (window, control, _) =>
        {
            control.SetScaleImmediate(1);

            Drag(window);

            Assert.Equal(-50, control.TranslateX);
        });
    }

    [AvaloniaFact]
    public void ResetZoom_UnrestrictedAfterPanAtScaleOne_Recenters()
    {
        Settings.Zoom.IsPanningUnrestricted = true;
        Hosted(ZoomPanHost.ImageViewer, (window, control, _) =>
        {
            control.SetScaleImmediate(1);
            Drag(window);

            control.ResetZoom(false);

            Assert.Equal(0, control.TranslateX);
            Assert.Equal(0, control.TranslateY);
        });
    }

    [AvaloniaFact]
    public void ResetZoomSlim_UnrestrictedAfterPanAtScaleOne_Recenters()
    {
        Settings.Zoom.IsPanningUnrestricted = true;
        Hosted(ZoomPanHost.ImageViewer, (window, control, _) =>
        {
            control.SetScaleImmediate(1);
            Drag(window);

            control.ResetZoomSlim();

            Assert.Equal(0, control.TranslateX);
            Assert.Equal(0, control.TranslateY);
        });
    }

    [AvaloniaFact]
    public void Resize_Unrestricted_KeepsTheDisplacedImage()
    {
        Settings.Zoom.IsPanningUnrestricted = true;
        Hosted(ZoomPanHost.ImageViewer, (window, control, _) =>
        {
            DragRight400(window);

            window.Width = 500;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(200, control.TranslateX);
        });
    }

    [AvaloniaFact]
    public void Pan_UnrestrictedCropHost_StillClamps()
    {
        Settings.Zoom.IsPanningUnrestricted = true;
        Hosted(ZoomPanHost.Crop, (window, control, _) =>
        {
            Space(window, down: true);

            DragRight400(window);

            Assert.Equal(0, control.TranslateX);
        });
    }

    [AvaloniaFact]
    public void ZoomInAWindowThatFollowsTheZoom_UnrestrictedAfterPan_CentersInTheNewSize()
    {
        Settings.Zoom.IsPanningUnrestricted = true;
        var child = new Border { Width = 400, Height = 300, Background = Brushes.Black };
        var control = new ZoomPanControl
        {
            Host = ZoomPanHost.ImageViewer, Child = child, Width = 400, Height = 300, WindowGrowthLimit = 2
        };
        var window = new Window { Width = 1000, Height = 800, Content = control };
        try
        {
            window.Show();
            control.Initialize();
            Dispatcher.UIThread.RunJobs();
            window.MouseDown(new Point(500, 400), MouseButton.Left);
            window.MouseMove(new Point(450, 400));
            window.MouseUp(new Point(450, 400), MouseButton.Left);
            Assert.Equal(-50, control.TranslateX);

            // The window follows the zoom, so the control takes the scaled image's size
            control.Width = 480;
            control.Height = 360;
            control.SetScaleImmediate(1.2);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(0, control.TranslateX, 6);
            Assert.Equal(0, control.TranslateY, 6);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ArrangeInAWindowThatFollowsTheZoom_UnrestrictedWithOneAxisCapped_KeepsThePanOnThatAxis()
    {
        Settings.Zoom.IsPanningUnrestricted = true;
        // A panorama whose width has stopped growing with the window while its height still follows the zoom
        FollowingTheZoom(800, 200, growthLimit: 3, (window, control) =>
        {
            control.Width = 800;
            control.Height = 300;
            control.SetScaleImmediate(1.5);
            Dispatcher.UIThread.RunJobs();
            window.MouseDown(new Point(500, 400), MouseButton.Left);
            window.MouseMove(new Point(450, 400));
            window.MouseUp(new Point(450, 400), MouseButton.Left);
            var panned = control.TranslateX;

            control.Height = 301;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(panned, control.TranslateX, 6);
        });
    }

    [AvaloniaFact]
    public void FitTakesItsSizeBack_UnrestrictedPastTheGrowthLimit_KeepsTheViewCenter()
    {
        Settings.Zoom.IsPanningUnrestricted = true;
        FollowingTheZoom(400, 300, growthLimit: 2, (_, control) =>
        {
            control.Width = 800;
            control.Height = 600;
            control.SetScaleImmediate(3);
            Dispatcher.UIThread.RunJobs();
            var center = control.ViewCenter;

            control.Width = double.NaN;
            control.Height = double.NaN;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(center.X, control.ViewCenter.X, 6);
            Assert.Equal(center.Y, control.ViewCenter.Y, 6);
        });
    }

    [AvaloniaFact]
    public void ResetZoomSlim_AfterUnrestrictedIsTurnedOff_RecentersTheDraggedImage()
    {
        Settings.Zoom.IsPanningUnrestricted = true;
        Hosted(ZoomPanHost.ImageViewer, (window, control, _) =>
        {
            control.SetScaleImmediate(1);
            Drag(window);
            Settings.Zoom.IsPanningUnrestricted = false;

            control.ResetZoomSlim();

            Assert.Equal(0, control.TranslateX);
            Assert.Equal(0, control.TranslateY);
        });
    }

    /// <summary>
    /// Runs <paramref name="test"/> on a control the size of a child of <paramref name="width"/> by
    /// <paramref name="height"/>, in a larger window, that takes the scaled image's size while it zooms below
    /// <paramref name="growthLimit"/>, as it does inside a window that follows the zoom.
    /// </summary>
    private static void FollowingTheZoom(double width, double height, double growthLimit,
        Action<Window, ZoomPanControl> test)
    {
        var child = new Border { Width = width, Height = height, Background = Brushes.Black };
        var control = new ZoomPanControl
        {
            Host = ZoomPanHost.ImageViewer, Child = child, Width = width, Height = height,
            WindowGrowthLimit = growthLimit
        };
        var window = new Window { Width = 1000, Height = 800, Content = control };
        try
        {
            window.Show();
            control.Initialize();
            Dispatcher.UIThread.RunJobs();
            test(window, control);
        }
        finally
        {
            window.Close();
        }
    }

    // A press at the left edge of the view, dragged 400 to the right
    private static void DragRight400(Window window)
    {
        window.MouseDown(new Point(0, 150), MouseButton.Left);
        window.MouseMove(new Point(400, 150));
        window.MouseUp(new Point(400, 150), MouseButton.Left);
    }

    // A press at the centre of the view, dragged 50 to the left
    private static void Drag(Window window)
    {
        window.MouseDown(new Point(200, 150), MouseButton.Left);
        window.MouseMove(new Point(150, 150));
        window.MouseUp(new Point(150, 150), MouseButton.Left);
    }

    private static void Space(Window window, bool down)
    {
        if (down)
        {
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        }
        else
        {
            window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        }
    }

    /// <summary>
    /// Runs <paramref name="test"/> on a control that fills a shown 400 by 300 window, holds a child of that size
    /// and is zoomed to 2 about its centre, so its translation starts at -200, -150.
    /// </summary>
    private static void Hosted(ZoomPanHost host, Action<Window, ZoomPanControl, Border> test)
    {
        var child = new Border { Width = 400, Height = 300, Background = Brushes.Black };
        var control = new ZoomPanControl { Host = host, Child = child };
        var window = new Window { Width = 400, Height = 300, Content = control };
        try
        {
            window.Show();
            control.Initialize();
            Dispatcher.UIThread.RunJobs();
            control.SetScaleImmediate(2);
            test(window, control, child);
        }
        finally
        {
            window.Close();
        }
    }

    private static ZoomPanControl Control(out List<double> raised)
    {
        var control = new ZoomPanControl { Child = new Border() };
        var scales = new List<double>();
        control.ScaleChanged += scales.Add;
        raised = scales;
        return control;
    }
}
