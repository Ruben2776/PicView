using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;

namespace PicView.Tests.Controls;

/// <summary>
/// An <see cref="AnimatedPopUp"/> outside the Main View: in a plain window, in a panel of its own.
/// </summary>
[Collection("Sequential")]
public class AnimatedPopUpHostTests
{
    public AnimatedPopUpHostTests()
    {
        SetDefaults();
    }

    [AvaloniaFact]
    public void Opening_InAPlainWindow_ShowsThePopUp()
    {
        var (_, popUp) = ShowInPlainWindow(new PlainPopUp { IsHitTestVisible = false });

        Assert.True(popUp.IsVisible);
        Assert.True(popUp.IsHitTestVisible);
    }

    [AvaloniaFact]
    public void FinishClosing_Remove_TakesItOutOfItsOwnPanel()
    {
        var (host, popUp) = ShowInPlainWindow(new PlainPopUp());

        popUp.FinishClosing(remove: true);

        Assert.DoesNotContain(popUp, host.Children);
    }

    [AvaloniaFact]
    public void FinishClosing_Keep_HidesIt()
    {
        var (host, popUp) = ShowInPlainWindow(new PlainPopUp());

        popUp.FinishClosing(remove: false);

        Assert.Contains(popUp, host.Children);
        Assert.False(popUp.IsVisible);
        Assert.False(popUp.IsHitTestVisible);
    }

    private static (Panel Host, AnimatedPopUp PopUp) ShowInPlainWindow(AnimatedPopUp popUp)
    {
        var host = new Panel();
        host.Children.Add(popUp);
        new Window { Content = host, Width = 600, Height = 400 }.Show();
        Dispatcher.UIThread.RunJobs();
        return (host, popUp);
    }

    private sealed class PlainPopUp : AnimatedPopUp;
}
