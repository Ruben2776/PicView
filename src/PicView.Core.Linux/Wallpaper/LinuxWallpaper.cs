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
    ///     Sets the desktop background to <paramref name="imagePath" /> using the command line
    ///     interface of the running desktop environment.
    /// </summary>
    /// <returns>True when the desktop environment accepted the new wallpaper.</returns>
    public static bool SetWallpaper(string imagePath)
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
                    foreach (var property in GetXfceProperties())
                    {
                        if (TryRun("xfconf-query", out _, "-c", "xfce4-desktop", "-p", property, "-s", fullPath))
                        {
                            return true;
                        }
                    }

                    break;
                case LinuxDesktopEnvironment.Kde:
                    if (TryRun("plasma-apply-wallpaperimage", out _, fullPath))
                    {
                        return true;
                    }

                    if (TryRun("qdbus", out _, "org.kde.plasmashell", "/PlasmaShell", "org.kde.PlasmaShell.evaluateScript",
                            $"var allDesktops = desktops(); for (var i = 0; i < allDesktops.length; i++) {{ var d = allDesktops[i]; d.wallpaperPlugin = 'org.kde.image'; d.currentConfigGroup = ['Wallpaper', 'org.kde.image', 'General']; d.writeConfig('Image', 'file://{fullPath}'); }}"))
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

    private static bool TryRun(string fileName, out string output, params string[] arguments)
    {
        output = string.Empty;
        try
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = System.Diagnostics.Process.Start(startInfo);
            if (process is null)
            {
                return false;
            }

            output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(5000);
            return process.HasExited && process.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}