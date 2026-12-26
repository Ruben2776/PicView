#if LINUX
using PicView.Core.Config;
using PicView.Core.Linux;

namespace PicView.Tests.PlatformTests;

public class WindowSystemChoiceTests
{
    [Theory]
    [InlineData(LinuxWindowSystem.X11, ":0", "wayland-0", true)]
    [InlineData(LinuxWindowSystem.X11, ":0", null, true)]
    [InlineData(LinuxWindowSystem.X11, null, "wayland-0", false)]
    [InlineData(LinuxWindowSystem.X11, "", "wayland-0", false)]
    [InlineData(LinuxWindowSystem.Automatic, ":0", "wayland-0", false)]
    [InlineData(LinuxWindowSystem.Automatic, ":0", null, true)]
    [InlineData(LinuxWindowSystem.Automatic, ":0", "", true)]
    public void UsesX11(LinuxWindowSystem setting, string? display, string? waylandDisplay, bool expected) =>
        Assert.Equal(expected, WindowSystemChoice.UsesX11(setting, display, waylandDisplay));

    [Theory]
    [InlineData(":0", "wayland-0", true)]
    [InlineData(null, "wayland-0", false)]
    [InlineData(":0", null, false)]
    [InlineData("", "", false)]
    public void IsOffered_OnlyWhereBothAreAvailable(string? display, string? waylandDisplay, bool expected) =>
        Assert.Equal(expected, WindowSystemChoice.IsOffered(display, waylandDisplay));
}
#endif
