#if LINUX
using System.Text.Json;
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

    [Fact]
    public void QuoteGvariantString_EscapesSingleQuotesAndBackslashes()
    {
        Assert.Equal("'file:///tmp/it\\'s\\\\a.jpg'", FileManagerDbus.QuoteGvariantString("file:///tmp/it's\\a.jpg"));
    }
}
#endif