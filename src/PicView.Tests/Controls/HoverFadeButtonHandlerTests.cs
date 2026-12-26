using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.UI;

namespace PicView.Tests.Controls;

/// <summary>
/// The hover fade of the hover bar, click arrows, gallery icon and alt buttons, and its Disable fading animations
/// setting.
/// </summary>
[Collection("Sequential")]
public class HoverFadeButtonHandlerTests
{
    public HoverFadeButtonHandlerTests()
    {
        SetDefaults();
    }

    private static (Window Window, Border Button, HoverFadeButtonHandler Handler) Create()
    {
        var button = new Border
        {
            Width = 100,
            Height = 100,
            Opacity = 0,
            Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top
        };
        var area = new Panel { Background = Brushes.Transparent, Children = { button } };
        var window = new Window { Width = 400, Height = 400, Content = area };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, button, new HoverFadeButtonHandler(button, null, area));
    }

    // Headless rendering does not move the animation clock on, so a running fade holds the value it started at:
    // the opacity a fade shows here is the one it started from

    [AvaloniaFact]
    public void Disabled_PointerEnters_ShowsAtOnce()
    {
        Settings.Animation!.DisableFadeAnimation = true;
        var (window, button, handler) = Create();

        window.MouseMove(new Point(50, 50));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, button.Opacity);
        handler.Dispose();
        window.Close();
    }

    [AvaloniaFact]
    public void Disabled_PointerLeaves_HidesAtOnce()
    {
        Settings.Animation!.DisableFadeAnimation = true;
        var (window, button, handler) = Create();
        window.MouseMove(new Point(50, 50));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, button.Opacity);

        window.MouseMove(new Point(300, 300));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, button.Opacity);
        handler.Dispose();
        window.Close();
    }

    [AvaloniaFact]
    public void Enabled_PointerEnters_IsStillFading()
    {
        var (window, button, handler) = Create();

        window.MouseMove(new Point(50, 50));
        Dispatcher.UIThread.RunJobs();

        Assert.True(button.Opacity < 1);
        handler.Dispose();
        window.Close();
    }

    [AvaloniaFact]
    public void Disabled_WhileAFadeRuns_SnapsAndStopsIt()
    {
        var (window, button, handler) = Create();
        button.Opacity = 1;
        window.MouseMove(new Point(50, 50));
        Dispatcher.UIThread.RunJobs();
        // A fade-out from 1 starts, and holds the button at 1
        window.MouseMove(new Point(300, 300));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, button.Opacity);

        Settings.Animation!.DisableFadeAnimation = true;
        window.MouseMove(new Point(50, 50));
        Dispatcher.UIThread.RunJobs();
        window.MouseMove(new Point(300, 300));
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();

        // The fade-out that was running no longer holds it
        Assert.Equal(0, button.Opacity);
        handler.Dispose();
        window.Close();
    }
}
