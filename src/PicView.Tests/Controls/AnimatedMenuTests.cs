using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;

namespace PicView.Tests.Controls;

/// <summary>
/// An <see cref="AnimatedMenu"/>, such as the drop-down menu, with menu animations turned off. Headless rendering does
/// not move the animation clock on, so an animated opening or closing never ends here.
/// </summary>
[Collection("Sequential")]
public class AnimatedMenuTests
{
    public AnimatedMenuTests()
    {
        SetDefaults();
        Settings.Animation!.DisableMenuAnimation = true;
    }

    private static (Window Window, PlainMenu Menu) Show()
    {
        var menu = new PlainMenu { IsVisible = false };
        var window = new Window { Width = 400, Height = 300, Content = menu };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, menu);
    }

    [AvaloniaFact]
    public void Open_MenuAnimationDisabled_IsFullyShownAtOnce()
    {
        var (window, menu) = Show();

        menu.IsOpen = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(menu.IsVisible);
        Assert.Equal(1, menu.Opacity);
        window.Close();
    }

    [AvaloniaFact]
    public void Close_MenuAnimationDisabled_HidesAtOnce()
    {
        var (window, menu) = Show();
        menu.IsOpen = true;
        Dispatcher.UIThread.RunJobs();

        menu.IsOpen = false;
        Dispatcher.UIThread.RunJobs();

        Assert.False(menu.IsVisible);
        window.Close();
    }

    private sealed class PlainMenu : AnimatedMenu;
}
