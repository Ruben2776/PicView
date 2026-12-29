#if LINUX
using PicView.Core.Linux.Wallpaper;

namespace PicView.Tests.PlatformTests;

public sealed class KeptWallpaperTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("PicViewKeptWallpaper").FullName;
    private readonly string _folder;

    public KeptWallpaperTests() => _folder = Path.Combine(_temp, "backgrounds");

    public void Dispose() => Directory.Delete(_temp, true);

    [Fact]
    public void Set_AFileThatStays_IsUsedAsItIs()
    {
        var used = new List<string>();

        Assert.True(KeptWallpaper.Set("/usr/share/backgrounds/a.png", _folder, "wallpaper", path =>
        {
            used.Add(path);
            return true;
        }));

        Assert.Equal(["/usr/share/backgrounds/a.png"], used);
        Assert.False(Directory.Exists(_folder));
    }

    [Fact]
    public void Set_ATemporaryFile_UsesACopyThatOutlivesIt()
    {
        var source = Write("a.png", "picture");
        var used = string.Empty;

        Assert.True(KeptWallpaper.Set(source, _folder, "wallpaper", path =>
        {
            used = path;
            return true;
        }));
        File.Delete(source);

        Assert.Equal(_folder, Path.GetDirectoryName(used));
        Assert.Equal(".png", Path.GetExtension(used));
        Assert.Equal("picture", File.ReadAllText(used));
    }

    [Fact]
    public void Set_Again_ReplacesOnlyItsOwnEarlierCopy()
    {
        var others = Directory.CreateDirectory(_folder).CreateSubdirectory("x").FullName;
        File.WriteAllText(Path.Combine(_folder, "mine.png"), "mine");
        var used = new List<string>();
        Set("one", "wallpaper");
        Set("lock", "lockscreen");
        Set("two", "wallpaper");

        Assert.NotEqual(used[0], used[2]);
        Assert.False(File.Exists(used[0]));
        Assert.Equal(["lock", "mine", "two"],
            Directory.GetFiles(_folder).Select(File.ReadAllText).Order(StringComparer.Ordinal));
        Assert.True(Directory.Exists(others));
        return;

        void Set(string content, string name) => KeptWallpaper.Set(Write(content + ".png", content), _folder, name, path =>
        {
            used.Add(path);
            return true;
        });
    }

    [Fact]
    public void Set_TheDesktopRefuses_KeepsTheEarlierCopyAndNotTheNewOne()
    {
        KeptWallpaper.Set(Write("one.png", "one"), _folder, "wallpaper", _ => true);

        Assert.False(KeptWallpaper.Set(Write("two.png", "two"), _folder, "wallpaper", _ => false));

        Assert.Equal("one", File.ReadAllText(Assert.Single(Directory.GetFiles(_folder))));
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(_temp, name);
        File.WriteAllText(path, content);
        return path;
    }
}
#endif
