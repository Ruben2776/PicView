#if LINUX
using PicView.Core.Config;
using PicView.Core.Linux;

namespace PicView.Tests.PlatformTests;

public class LinuxFirstStartTests
{
    [Fact]
    public void ForgetPosition_NewSettings_ArePlacedInTheCenterOfTheScreen()
    {
        var settings = new AppSettings { WindowProperties = new WindowProperties() };

        LinuxFirstStart.ForgetPosition(settings);

        // On no screen, so the window opens in the center of the one it is on
        Assert.False(RememberedPlacement.IsOnAScreen((int)settings.WindowProperties.Left,
            (int)settings.WindowProperties.Top, settings.WindowProperties.Width, settings.WindowProperties.Height,
            [new ScreenArea(-1920, 0, 1920, 1080), new ScreenArea(0, 0, 1920, 1080)]));
        Assert.Equal(750, settings.WindowProperties.Width);
    }
}
#endif
