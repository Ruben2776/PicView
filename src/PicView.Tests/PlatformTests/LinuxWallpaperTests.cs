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

        var script = LinuxWallpaper.BuildKdeWallpaperScript(path);

        var expectedLiteral = JsonSerializer.Serialize(new Uri(path).AbsoluteUri);
        Assert.Contains($"d.writeConfig('Image', {expectedLiteral});", script, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", script, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildKdeWallpaperScript_EscapesUnicodeLineSeparators()
    {
        const string path = "/tmp/line\u2028sep\u2029end.jpg";

        var script = LinuxWallpaper.BuildKdeWallpaperScript(path);

        Assert.DoesNotContain('\u2028', script);
        Assert.DoesNotContain('\u2029', script);
    }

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

    [Theory]
    [InlineData(WallpaperStyle.Fill, "zoom")]
    [InlineData(WallpaperStyle.Fit, "scaled")]
    [InlineData(WallpaperStyle.Stretch, "stretched")]
    [InlineData(WallpaperStyle.Center, "centered")]
    [InlineData(WallpaperStyle.Tile, "wallpaper")]
    public void ToGSettingsPictureOptions_MapsEveryStyle(WallpaperStyle style, string expected)
    {
        Assert.Equal(expected, LinuxWallpaper.ToGSettingsPictureOptions(style));
    }

    [Theory]
    [InlineData(WallpaperStyle.Fill, "fit")]
    [InlineData(WallpaperStyle.Fit, "fit")]
    [InlineData(WallpaperStyle.Stretch, "stretch")]
    [InlineData(WallpaperStyle.Center, "center")]
    [InlineData(WallpaperStyle.Tile, "tile")]
    public void ToPcmanfmWallpaperMode_MapsEveryStyle(WallpaperStyle style, string expected)
    {
        Assert.Equal(expected, LinuxWallpaper.ToPcmanfmWallpaperMode(style));
    }

    [Theory]
    [InlineData(WallpaperStyle.Fill, 5)]
    [InlineData(WallpaperStyle.Fit, 4)]
    [InlineData(WallpaperStyle.Stretch, 3)]
    [InlineData(WallpaperStyle.Center, 1)]
    [InlineData(WallpaperStyle.Tile, 2)]
    public void ToXfceImageStyle_MapsEveryStyle(WallpaperStyle style, int expected)
    {
        Assert.Equal(expected, LinuxWallpaper.ToXfceImageStyle(style));
    }

    [Fact]
    public void ToXfceImageStyleProperty_ReplacesTheLastImageSuffix()
    {
        Assert.Equal("/backdrop/screen0/monitor1/workspace0/image-style",
            LinuxWallpaper.ToXfceImageStyleProperty("/backdrop/screen0/monitor1/workspace0/last-image"));
        Assert.Equal("/backdrop/screen0/monitor0/workspace0/image-style",
            LinuxWallpaper.ToXfceImageStyleProperty("/backdrop/screen0/monitor0/workspace0/image-style"));
    }

    [Fact]
    public void QuoteGvariantString_EscapesSingleQuotesAndBackslashes()
    {
        Assert.Equal("'file:///tmp/it\\'s\\\\a.jpg'", FileManagerDbus.QuoteGvariantString("file:///tmp/it's\\a.jpg"));
    }
}
#endif