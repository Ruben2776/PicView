#if LINUX
using System.Text.Json;
using PicView.Core.IPlatform;
using PicView.Core.Linux.FileFunctions;
using PicView.Core.Linux.Wallpaper;

namespace PicView.Tests.PlatformTests;

public class LinuxWallpaperTests
{
    [Fact]
    public void BuildKdeWallpaperScript_SerializesFilePathAsJavaScriptStringLiteral()
    {
        const string path = "/tmp/it's a \"quoted\" \\ path.jpg";

        var script = LinuxWallpaper.BuildKdeWallpaperScript(path, WallpaperStyle.Fill);

        var expectedLiteral = JsonSerializer.Serialize(new Uri(path).AbsoluteUri);
        Assert.Contains($"d.writeConfig('Image', {expectedLiteral});", script, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", script, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildKdeWallpaperScript_EscapesUnicodeLineSeparators()
    {
        const string path = "/tmp/line\u2028sep\u2029end.jpg";

        var script = LinuxWallpaper.BuildKdeWallpaperScript(path, WallpaperStyle.Fill);

        Assert.DoesNotContain('\u2028', script);
        Assert.DoesNotContain('\u2029', script);
    }

    [Theory]
    [InlineData(LinuxDesktopEnvironment.Gnome, WallpaperStyle.Fill,
        "org.gnome.desktop.background picture-uri file:///tmp/a%20b.jpg",
        "org.gnome.desktop.background picture-uri-dark file:///tmp/a%20b.jpg",
        "org.gnome.desktop.background picture-options zoom")]
    [InlineData(LinuxDesktopEnvironment.Cinnamon, WallpaperStyle.Fit,
        "org.cinnamon.desktop.background picture-uri file:///tmp/a%20b.jpg",
        "org.cinnamon.desktop.background picture-options scaled")]
    [InlineData(LinuxDesktopEnvironment.Mate, WallpaperStyle.Stretch,
        "org.mate.background picture-filename /tmp/a b.jpg",
        "org.mate.background picture-options stretched")]
    public void Commands_DesktopsWithGsettings_UseTheirOwnNames(LinuxDesktopEnvironment desktop, WallpaperStyle style,
        params string[] expected) =>
        Assert.Equal(expected.Select(command => "gsettings set " + command),
            LinuxWallpaper.Commands(desktop, "/tmp/a b.jpg", style).Select(command => string.Join(' ', command)));

    [Theory]
    [InlineData(WallpaperStyle.Fill, "zoom", 2)]
    [InlineData(WallpaperStyle.Fit, "scaled", 1)]
    [InlineData(WallpaperStyle.Stretch, "stretched", 0)]
    [InlineData(WallpaperStyle.Center, "centered", 6)]
    [InlineData(WallpaperStyle.Tile, "wallpaper", 3)]
    public void Commands_EveryStyle_HasAName(WallpaperStyle style, string gnome, int kde)
    {
        Assert.Equal(gnome, LinuxWallpaper.Commands(LinuxDesktopEnvironment.Gnome, "/tmp/a.jpg", style)[^1][^1]);
        Assert.Contains($"d.writeConfig('FillMode', {kde});",
            LinuxWallpaper.Commands(LinuxDesktopEnvironment.Kde, "/tmp/a.jpg", style)[0][^1], StringComparison.Ordinal);
    }

    [Fact]
    public void Commands_Kde_TriesTheScriptWithEachToolBeforePlasmasOwnCommand()
    {
        var commands = LinuxWallpaper.Commands(LinuxDesktopEnvironment.Kde, "/tmp/a.jpg", WallpaperStyle.Tile);

        Assert.Equal(["qdbus6", "qdbus", "dbus-send", "plasma-apply-wallpaperimage"],
            commands.Select(command => command[0]));
        Assert.Equal(commands[0][1..], commands[1][1..]);
        Assert.Equal("string:" + commands[0][^1], commands[2][^1]);
        Assert.Equal("/tmp/a.jpg", commands[3][^1]);
    }

    [Theory]
    [InlineData(LinuxDesktopEnvironment.Xfce)]
    [InlineData(LinuxDesktopEnvironment.Lxqt)]
    [InlineData(LinuxDesktopEnvironment.Deepin)]
    public void Commands_OtherDesktops_AreNone(LinuxDesktopEnvironment desktop) =>
        Assert.Empty(LinuxWallpaper.Commands(desktop, "/tmp/a.jpg", WallpaperStyle.Fill));

    [Fact]
    public void SetXfceProperties_UpdatesEveryPropertyEvenAfterASuccess()
    {
        var visited = new List<string>();

        var result = LinuxWallpaper.SetXfceProperties(
            ["/backdrop/screen0/monitor0/workspace0/last-image", "/backdrop/screen0/monitor1/workspace0/last-image",
                "/backdrop/screen0/monitor0/workspace1/last-image"],
            property =>
            {
                visited.Add(property);
                return property != "/backdrop/screen0/monitor0/workspace0/last-image";
            });

        Assert.True(result);
        Assert.Equal(
            ["/backdrop/screen0/monitor0/workspace0/last-image", "/backdrop/screen0/monitor1/workspace0/last-image",
                "/backdrop/screen0/monitor0/workspace1/last-image"],
            visited);
        Assert.False(LinuxWallpaper.SetXfceProperties(["/a", "/b"], _ => false));
    }

    [Fact]
    public void QuoteGvariantString_EscapesSingleQuotesAndBackslashes()
    {
        Assert.Equal("'file:///tmp/it\\'s\\\\a.jpg'", FileManagerDbus.QuoteGvariantString("file:///tmp/it's\\a.jpg"));
    }
}
#endif