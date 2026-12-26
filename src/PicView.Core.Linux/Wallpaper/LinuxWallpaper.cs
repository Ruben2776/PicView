using System.Text.Json;
using PicView.Core.DebugTools;
using PicView.Core.IPlatform;

namespace PicView.Core.Linux.Wallpaper;

public enum LinuxDesktopEnvironment
{
    Unknown,
    Gnome,
    Cinnamon,
    Mate,
    Xfce,
    Kde,
    Lxde,
    Lxqt,
    Deepin
}

public static class LinuxWallpaper
{
    /// <summary>
    ///     Sets the lock screen background to <paramref name="imagePath" /> on desktop environments
    ///     that expose it through gsettings (GNOME family, Cinnamon, MATE, Deepin).
    /// </summary>
    /// <returns>True when the desktop environment accepted the new lock screen image.</returns>
    public static bool SetLockScreen(string imagePath)
    {
        return KeepAndSet(imagePath, "lockscreen", ApplyLockScreen);
    }

    private static bool ApplyLockScreen(string fullPath)
    {
        var environment = DetectDesktopEnvironment();
        var uri = ToFileUri(fullPath);
        switch (environment)
        {
            case LinuxDesktopEnvironment.Gnome:
                return TryRun("gsettings", out _, "set", "org.gnome.desktop.screensaver", "picture-uri", uri);
            case LinuxDesktopEnvironment.Cinnamon:
                return TryRun("gsettings", out _, "set", "org.cinnamon.desktop.screensaver", "picture-uri", uri) ||
                       TryRun("gsettings", out _, "set", "org.cinnamon.desktop.screensaver", "picture-image", fullPath);
            case LinuxDesktopEnvironment.Mate:
                return TryRun("gsettings", out _, "set", "org.mate.screensaver", "picture-filename", fullPath);
            case LinuxDesktopEnvironment.Deepin:
                return TryRun("gsettings", out _, "set", "com.deepin.wrap.gnome.desktop.screensaver", "picture-uri", uri) ||
                       TryRun("dconf", out _, "write", "/com/deepin/wrap/gnome/desktop/screensaver/picture-uri", $"'{uri}'");
        }

        // The remaining desktops have no dependable command line for the lock screen image
        return false;
    }

    /// <summary>
    ///     Sets the desktop background to <paramref name="imagePath" /> using the command line
    ///     interface of the running desktop environment.
    /// </summary>
    /// <param name="imagePath">The picture.</param>
    /// <param name="style">How it fills the screen. Only GNOME, Cinnamon, MATE and KDE take it.</param>
    /// <returns>True when the desktop environment accepted the new wallpaper.</returns>
    public static bool SetWallpaper(string imagePath, WallpaperStyle style)
    {
        return KeepAndSet(imagePath, "wallpaper", fullPath => ApplyWallpaper(fullPath, style));
    }

    private static bool ApplyWallpaper(string fullPath, WallpaperStyle style)
    {
        var environment = DetectDesktopEnvironment();

        // An unknown desktop is taken as GNOME first, whose settings many smaller desktops read
        var commands = Commands(environment is LinuxDesktopEnvironment.Unknown
            ? LinuxDesktopEnvironment.Gnome
            : environment, fullPath, style);
        if (environment is LinuxDesktopEnvironment.Gnome or LinuxDesktopEnvironment.Cinnamon or LinuxDesktopEnvironment.Mate or LinuxDesktopEnvironment.Unknown)
        {
            if (TryRun(commands[0]))
            {
                // Not every desktop or version has the others, which only add to the first
                foreach (var command in commands.Skip(1))
                {
                    TryRun(command);
                }

                return true;
            }

            if (environment != LinuxDesktopEnvironment.Unknown)
            {
                return false;
            }
        }

        if (environment == LinuxDesktopEnvironment.Lxqt)
        {
            if (TryRun("pcmanfm-qt", out _, "--set-wallpaper", fullPath, "--wallpaper-mode", "fit"))
            {
                return true;
            }
        }

        if (environment is LinuxDesktopEnvironment.Lxde or LinuxDesktopEnvironment.Lxqt or LinuxDesktopEnvironment.Unknown)
        {
            if (TryRun("pcmanfm", out _, "--set-wallpaper", fullPath))
            {
                return true;
            }
        }

        switch (environment)
        {
            case LinuxDesktopEnvironment.Xfce:
                if (ApplyXfceWallpaperProperties(fullPath))
                {
                    return true;
                }

                break;
            case LinuxDesktopEnvironment.Kde:
                if (commands.Any(TryRun))
                {
                    return true;
                }

                break;
            case LinuxDesktopEnvironment.Deepin:
                if (TryRun("gsettings", out _, "set", "com.deepin.wrap.gnome.desktop.background", "picture-uri", ToFileUri(fullPath)) ||
                    TryRun("dconf", out _, "write", "/com/deepin/wrap/gnome/desktop/background/picture-uri", $"'{ToFileUri(fullPath)}'"))
                {
                    return true;
                }

                break;
        }

        // Last resort: try the command line tools of the well known desktops
        return TryRun("plasma-apply-wallpaperimage", out _, fullPath) ||
               TryRun("xfconf-query", out _, "-c", "xfce4-desktop", "-p", "/backdrop/screen0/monitor0/workspace0/last-image", "-s", fullPath) ||
               TryRun("gsettings", out _, "set", "org.gnome.desktop.background", "picture-uri", ToFileUri(fullPath));
    }

    private static bool KeepAndSet(string imagePath, string name, Func<string, bool> set)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(imagePath))
            {
                return false;
            }

            var fullPath = Path.GetFullPath(imagePath);
            return File.Exists(fullPath) && KeptWallpaper.Set(fullPath, KeptWallpaper.Folder, name, set);
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(LinuxWallpaper), nameof(KeepAndSet), ex);
            return false;
        }
    }

    public static LinuxDesktopEnvironment DetectDesktopEnvironment()
    {
        var desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP");
        if (string.IsNullOrWhiteSpace(desktop))
        {
            desktop = Environment.GetEnvironmentVariable("DESKTOP_SESSION");
        }

        if (string.IsNullOrWhiteSpace(desktop))
        {
            return LinuxDesktopEnvironment.Unknown;
        }

        desktop = desktop.ToLowerInvariant();
        if (desktop.Contains("deepin", StringComparison.Ordinal)) return LinuxDesktopEnvironment.Deepin;
        if (desktop.Contains("lxqt", StringComparison.Ordinal)) return LinuxDesktopEnvironment.Lxqt;
        if (desktop.Contains("lxde", StringComparison.Ordinal)) return LinuxDesktopEnvironment.Lxde;
        if (desktop.Contains("xfce", StringComparison.Ordinal)) return LinuxDesktopEnvironment.Xfce;
        if (desktop.Contains("kde", StringComparison.Ordinal)) return LinuxDesktopEnvironment.Kde;
        if (desktop.Contains("cinnamon", StringComparison.Ordinal)) return LinuxDesktopEnvironment.Cinnamon;
        if (desktop.Contains("mate", StringComparison.Ordinal)) return LinuxDesktopEnvironment.Mate;
        if (desktop.Contains("gnome", StringComparison.Ordinal) || desktop.Contains("unity", StringComparison.Ordinal)) return LinuxDesktopEnvironment.Gnome;
        return LinuxDesktopEnvironment.Unknown;
    }

    /// <summary>
    ///     The commands that set the wallpaper and how it fills the screen, on the desktops that can do both. On GNOME,
    ///     Cinnamon and MATE the first sets the picture and the others add to it. On KDE each does all of it, tried in
    ///     turn: which tool is there depends on the distribution, and Plasma's own command, the last, does not know every
    ///     style in every version. Empty for the other desktops.
    /// </summary>
    internal static IReadOnlyList<string[]> Commands(LinuxDesktopEnvironment desktop, string fullPath,
        WallpaperStyle style)
    {
        const string gnome = "org.gnome.desktop.background";
        const string cinnamon = "org.cinnamon.desktop.background";
        const string mate = "org.mate.background";
        switch (desktop)
        {
            case LinuxDesktopEnvironment.Gnome:
                return
                [
                    Set(gnome, "picture-uri", ToFileUri(fullPath)),
                    // The picture of the dark appearance is a setting of its own
                    Set(gnome, "picture-uri-dark", ToFileUri(fullPath)),
                    Set(gnome, "picture-options", PictureOption(style))
                ];
            case LinuxDesktopEnvironment.Cinnamon:
                return
                [
                    Set(cinnamon, "picture-uri", ToFileUri(fullPath)),
                    Set(cinnamon, "picture-options", PictureOption(style))
                ];
            case LinuxDesktopEnvironment.Mate:
                return
                [
                    Set(mate, "picture-filename", fullPath),
                    Set(mate, "picture-options", PictureOption(style))
                ];
            case LinuxDesktopEnvironment.Kde:
                const string service = "org.kde.plasmashell";
                const string path = "/PlasmaShell";
                const string method = "org.kde.PlasmaShell.evaluateScript";
                var script = BuildKdeWallpaperScript(fullPath, style);
                return
                [
                    ["qdbus6", service, path, method, script],
                    ["qdbus", service, path, method, script],
                    ["dbus-send", "--session", "--print-reply", $"--dest={service}", path, method, $"string:{script}"],
                    ["plasma-apply-wallpaperimage", fullPath]
                ];
            default:
                return [];
        }

        static string[] Set(string schema, string key, string value) => ["gsettings", "set", schema, key, value];
    }

    // The names GNOME, Cinnamon and MATE share
    private static string PictureOption(WallpaperStyle style) => style switch
    {
        WallpaperStyle.Tile => "wallpaper",
        WallpaperStyle.Center => "centered",
        WallpaperStyle.Stretch => "stretched",
        WallpaperStyle.Fit => "scaled",
        _ => "zoom"
    };

    // Qt's Image.FillMode, which Plasma's image wallpaper keeps
    private static int KdeFillMode(WallpaperStyle style) => style switch
    {
        WallpaperStyle.Tile => 3,
        WallpaperStyle.Center => 6,
        WallpaperStyle.Stretch => 0,
        WallpaperStyle.Fit => 1,
        _ => 2
    };

    /// <summary>
    ///     Builds the PlasmaShell script that sets the wallpaper on every Plasma desktop (activities,
    ///     virtual desktops and monitors). The file URL is written as a JavaScript string literal so
    ///     quotes, backslashes and line separators in the path cannot break out of the script.
    /// </summary>
    internal static string BuildKdeWallpaperScript(string fullPath, WallpaperStyle style)
    {
        // Not JsonSerializer.Serialize, which needs reflection and so fails in a release build
        var url = JsonEncodedText.Encode(ToFileUri(fullPath));
        return "var allDesktops = desktops(); " +
               "for (var i = 0; i < allDesktops.length; i++) { " +
               "var d = allDesktops[i]; " +
               "d.wallpaperPlugin = 'org.kde.image'; " +
               "d.currentConfigGroup = ['Wallpaper', 'org.kde.image', 'General']; " +
               $"d.writeConfig('FillMode', {KdeFillMode(style)}); " +
               $"d.writeConfig('Image', \"{url}\"); " +
               "}";
    }

    private static string ToFileUri(string fullPath) => new Uri(fullPath).AbsoluteUri;

    /// <summary>
    ///     Lists the xfce4-desktop <c>last-image</c> properties for the connected monitors and
    ///     workspaces, falling back to the default single monitor property.
    /// </summary>
    private static IReadOnlyList<string> GetXfceProperties()
    {
        var properties = new List<string>();
        if (TryRun("xfconf-query", out var output, "-c", "xfce4-desktop", "-l"))
        {
            foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (line.EndsWith("/last-image", StringComparison.Ordinal))
                {
                    properties.Add(line);
                }
            }
        }

        if (properties.Count == 0)
        {
            properties.Add("/backdrop/screen0/monitor0/workspace0/last-image");
        }

        return properties;
    }

    private static bool ApplyXfceWallpaperProperties(string fullPath)
    {
        return SetXfceProperties(GetXfceProperties(),
            property => TryRun("xfconf-query", out _, "-c", "xfce4-desktop", "-p", property, "-s", fullPath));
    }

    /// <summary>
    ///     Applies the wallpaper to every xfce4-desktop property (all monitors and workspaces),
    ///     continuing even after one property succeeds.
    /// </summary>
    internal static bool SetXfceProperties(IReadOnlyList<string> properties, Func<string, bool> setProperty)
    {
        var anySucceeded = false;
        foreach (var property in properties)
        {
            if (setProperty(property))
            {
                anySucceeded = true;
            }
        }

        return anySucceeded;
    }

    private static bool TryRun(string[] command) => TryRun(command[0], out _, command[1..]);

    private static bool TryRun(string fileName, out string output, params string[] arguments)
    {
        return LinuxProcess.RunCapture(fileName, arguments, 5000, out output, out _);
    }
}