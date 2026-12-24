using PicView.Core.IPlatform;

namespace PicView.Core.Linux.Wallpaper;

public static class WallpaperHelper
{
    public static Task SetWallpaper(string path, WallpaperStyle style = WallpaperStyle.Fill)
    {
        return Task.Run(() => LinuxWallpaper.SetWallpaper(path, style));
    }
}