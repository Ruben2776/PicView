using System.Globalization;
using System.Text.Json;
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
        try
        {
            if (string.IsNullOrWhiteSpace(imagePath))
            {
                return false;
            }

            var fullPath = Path.GetFullPath(imagePath);
            if (!File.Exists(fullPath))
            {
                return false;
            }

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
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    ///     Sets the desktop background to <paramref name="imagePath" /> in the given
    ///     <paramref name="style" /> using the command line interface of the running desktop environment.
    /// </summary>
    /// <returns>True when the desktop environment accepted the new wallpaper.</returns>
    public static bool SetWallpaper(string imagePath, WallpaperStyle style = WallpaperStyle.Fill)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(imagePath))
            {
                return false;
            }

            var fullPath = Path.GetFullPath(imagePath);
            if (!File.Exists(fullPath))
            {
                return false;
            }

            var environment = DetectDesktopEnvironment();

            // GNOME based desktops (GNOME, Cinnamon, MATE, Unity) share the gsettings schema
            if (environment is LinuxDesktopEnvironment.Gnome or LinuxDesktopEnvironment.Cinnamon or LinuxDesktopEnvironment.Mate or LinuxDesktopEnvironment.Unknown)
            {
                var uri = ToFileUri(fullPath);
                if (TryRun("gsettings", out _, "set", "org.gnome.desktop.background", "picture-uri", uri))
                {
                    // Recent GNOME versions use a separate key for dark mode; not all desktops have it
                    TryRun("gsettings", out _, "set", "org.gnome.desktop.background", "picture-uri-dark", uri);
                    // The style is its own key; leaving it alone shows the image in the zoom style
                    TryRun("gsettings", out _, "set", "org.gnome.desktop.background", "picture-options",
                        ToGSettingsPictureOptions(style));
                    return true;
                }

                if (environment != LinuxDesktopEnvironment.Unknown)
                {
                    return false;
                }
            }

            if (environment == LinuxDesktopEnvironment.Lxqt)
            {
                if (TryRun("pcmanfm-qt", out _, "--set-wallpaper", fullPath, "--wallpaper-mode",
                        ToPcmanfmWallpaperMode(style)))
                {
                    return true;
                }
            }

            if (environment is LinuxDesktopEnvironment.Lxde or LinuxDesktopEnvironment.Lxqt or LinuxDesktopEnvironment.Unknown)
            {
                if (TryRun("pcmanfm", out _, "--set-wallpaper", fullPath, "--wallpaper-mode",
                        ToPcmanfmWallpaperMode(style)))
                {
                    return true;
                }
            }

            switch (environment)
            {
                case LinuxDesktopEnvironment.Xfce:
                    if (ApplyXfceWallpaperProperties(fullPath, style))
                    {
                        return true;
                    }

                    break;
                case LinuxDesktopEnvironment.Kde:
                    if (TryRun("plasma-apply-wallpaperimage", out _, fullPath))
                    {
                        return true;
                    }

                    if (TryRun("qdbus", out _, "org.kde.plasmashell", "/PlasmaShell",
                            "org.kde.PlasmaShell.evaluateScript", BuildKdeWallpaperScript(fullPath)))
                    {
                        return true;
                    }

                    break;
                case LinuxDesktopEnvironment.Deepin:
                    if (TryRun("gsettings", out _, "set", "com.deepin.wrap.gnome.desktop.background", "picture-uri", ToFileUri(fullPath)))
                    {
                        TryRun("gsettings", out _, "set", "com.deepin.wrap.gnome.desktop.background", "picture-options",
                            ToGSettingsPictureOptions(style));
                        return true;
                    }

                    if (TryRun("dconf", out _, "write", "/com/deepin/wrap/gnome/desktop/background/picture-uri", $"'{ToFileUri(fullPath)}'"))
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
        catch (Exception)
        {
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
    ///     Builds the PlasmaShell script that sets the wallpaper on every Plasma desktop (activities,
    ///     virtual desktops and monitors). The file URL is serialized as a JavaScript string literal so
    ///     quotes, backslashes and line separators in the path cannot break out of the script.
    /// </summary>
    internal static string BuildKdeWallpaperScript(string fullPath)
    {
        var serializedUrl = JsonSerializer.Serialize(ToFileUri(fullPath))
            .Replace("\u2028", "\\u2028", StringComparison.Ordinal)
            .Replace("\u2029", "\\u2029", StringComparison.Ordinal);
        return "var allDesktops = desktops(); " +
               "for (var i = 0; i < allDesktops.length; i++) { " +
               "var d = allDesktops[i]; " +
               "d.wallpaperPlugin = 'org.kde.image'; " +
               "d.currentConfigGroup = ['Wallpaper', 'org.kde.image', 'General']; " +
               $"d.writeConfig('Image', {serializedUrl}); " +
               "}";
    }

    private static string ToFileUri(string fullPath) => new Uri(fullPath).AbsoluteUri;

    /// <summary>
    ///     Maps a wallpaper style to the <c>picture-options</c> value of the GNOME family's background schema
    ///     (<c>org.gnome.desktop.background</c>, also shared by Cinnamon, MATE and Deepin).
    /// </summary>
    internal static string ToGSettingsPictureOptions(WallpaperStyle style) => style switch
    {
        WallpaperStyle.Tile => "wallpaper",
        WallpaperStyle.Center => "centered",
        WallpaperStyle.Stretch => "stretched",
        WallpaperStyle.Fit => "scaled",
        _ => "zoom" // Fill, the schema's default
    };

    /// <summary>
    ///     Maps a wallpaper style to the <c>--wallpaper-mode</c> value of PCManFM (LXDE) and PCManFM-Qt (LXQt).
    ///     Both have no zoom-and-crop mode, so filling keeps scaling the image to fit.
    /// </summary>
    internal static string ToPcmanfmWallpaperMode(WallpaperStyle style) => style switch
    {
        WallpaperStyle.Tile => "tile",
        WallpaperStyle.Center => "center",
        WallpaperStyle.Stretch => "stretch",
        _ => "fit"
    };

    /// <summary>
    ///     Maps a wallpaper style to the xfce4-desktop <c>image-style</c> value: 1 centered, 2 tiled,
    ///     3 stretched, 4 scaled (fit) and 5 zoomed (fill).
    /// </summary>
    internal static int ToXfceImageStyle(WallpaperStyle style) => style switch
    {
        WallpaperStyle.Center => 1,
        WallpaperStyle.Tile => 2,
        WallpaperStyle.Stretch => 3,
        WallpaperStyle.Fit => 4,
        _ => 5 // Fill
    };

    /// <summary>
    ///     Returns the xfce4-desktop <c>image-style</c> property that holds the style of a <c>last-image</c> property.
    /// </summary>
    internal static string ToXfceImageStyleProperty(string lastImageProperty)
    {
        const string suffix = "/last-image";
        return lastImageProperty.EndsWith(suffix, StringComparison.Ordinal)
            ? string.Concat(lastImageProperty.AsSpan(0, lastImageProperty.Length - suffix.Length), "/image-style")
            : lastImageProperty;
    }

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

    private static bool ApplyXfceWallpaperProperties(string fullPath, WallpaperStyle style)
    {
        var properties = GetXfceProperties();
        var anySucceeded = SetXfceProperties(properties,
            property => TryRun("xfconf-query", out _, "-c", "xfce4-desktop", "-p", property, "-s", fullPath));
        if (!anySucceeded)
        {
            return false;
        }

        // The style is kept in the image-style property that sits beside each last-image property
        var imageStyle = ToXfceImageStyle(style).ToString(CultureInfo.InvariantCulture);
        foreach (var property in properties)
        {
            TryRun("xfconf-query", out _, "-c", "xfce4-desktop", "-p", ToXfceImageStyleProperty(property), "-t", "int",
                "-s", imageStyle);
        }

        return true;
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

    private static bool TryRun(string fileName, out string output, params string[] arguments)
    {
        return LinuxProcess.RunCapture(fileName, arguments, 5000, out output, out _);
    }
}