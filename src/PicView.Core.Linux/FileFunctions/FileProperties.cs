namespace PicView.Core.Linux.FileFunctions;

public static class FileProperties
{
    private const int XdgMimeTimeoutMs = 3000;
    private const int LaunchFailureTimeoutMs = 1000;

    public static void Show(string path)
    {
        _ = Task.Run(() => ShowCore(path));
    }

    public static Task ShowFilePropertiesAsync(string path)
    {
        return Task.Run(() => ShowCore(path));
    }

    private static void ShowCore(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception)
        {
            return;
        }

        // freedesktop.org File Manager D-Bus Interface, implemented by Nautilus, Dolphin,
        // Nemo, Caja, Thunar and others. This is the only interface that opens the
        // properties dialog directly on GNOME.
        var uri = LinuxFileHelper.GetFileUrl(fullPath);
        if (uri is not null && FileManagerDbus.ShowProperties(uri))
        {
            return;
        }

        // Fall back to command line switches of file managers that lack the D-Bus method.
        var fileManager = DetectFileManager();
        switch (fileManager)
        {
            case LinuxFileManager.Nautilus:
                // Nautilus has no --properties switch; selecting the item is the closest fallback.
                TryRun("nautilus", out _, "--select", fullPath);
                break;
            case LinuxFileManager.Nemo:
            case LinuxFileManager.Caja:
                var executable = fileManager == LinuxFileManager.Nemo ? "nemo" : "caja";
                if (TryRun(executable, out _, "--properties", fullPath) ||
                    TryRun(executable, out _, fullPath, "--properties"))
                {
                    return;
                }

                break;
            case LinuxFileManager.Dolphin:
                TryRun("dolphin", out _, "--select", fullPath);
                break;
            case LinuxFileManager.Thunar:
                TryRun("thunar", out _, fullPath);
                break;
            case LinuxFileManager.Pcmanfm:
            case LinuxFileManager.PcmanfmQt:
                TryRun(fileManager == LinuxFileManager.PcmanfmQt ? "pcmanfm-qt" : "pcmanfm", out _, fullPath);
                break;
        }
    }

    private enum LinuxFileManager
    {
        Unknown,
        Nautilus,
        Nemo,
        Caja,
        Dolphin,
        Thunar,
        Pcmanfm,
        PcmanfmQt
    }

    private static LinuxFileManager DetectFileManager()
    {
        // xdg-mime query default inode/directory tells which file manager handles folders
        if (LinuxProcess.RunCapture("xdg-mime", ["query", "default", "inode/directory"], XdgMimeTimeoutMs,
                out var output, out _))
        {
            output = output.Trim().ToLowerInvariant();
            if (output.Contains("nautilus", StringComparison.Ordinal)) return LinuxFileManager.Nautilus;
            if (output.Contains("nemo", StringComparison.Ordinal)) return LinuxFileManager.Nemo;
            if (output.Contains("caja", StringComparison.Ordinal)) return LinuxFileManager.Caja;
            if (output.Contains("dolphin", StringComparison.Ordinal)) return LinuxFileManager.Dolphin;
            if (output.Contains("thunar", StringComparison.Ordinal)) return LinuxFileManager.Thunar;
            if (output.Contains("pcmanfm-qt", StringComparison.Ordinal)) return LinuxFileManager.PcmanfmQt;
            if (output.Contains("pcmanfm", StringComparison.Ordinal)) return LinuxFileManager.Pcmanfm;
        }

        var desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")?.ToLowerInvariant() ?? string.Empty;
        if (desktop.Contains("kde", StringComparison.Ordinal)) return LinuxFileManager.Dolphin;
        if (desktop.Contains("xfce", StringComparison.Ordinal)) return LinuxFileManager.Thunar;
        if (desktop.Contains("cinnamon", StringComparison.Ordinal)) return LinuxFileManager.Nemo;
        if (desktop.Contains("mate", StringComparison.Ordinal)) return LinuxFileManager.Caja;
        if (desktop.Contains("lxqt", StringComparison.Ordinal)) return LinuxFileManager.PcmanfmQt;
        if (desktop.Contains("lxde", StringComparison.Ordinal)) return LinuxFileManager.Pcmanfm;
        if (desktop.Contains("gnome", StringComparison.Ordinal) || desktop.Contains("unity", StringComparison.Ordinal) ||
            desktop.Contains("budgie", StringComparison.Ordinal))
        {
            return LinuxFileManager.Nautilus;
        }

        return LinuxFileManager.Unknown;
    }

    private static bool TryRun(string fileName, out string output, params string[] arguments)
    {
        // File managers keep running after opening their window, so only wait for an early failure.
        return LinuxProcess.WaitForEarlyFailure(fileName, arguments, LaunchFailureTimeoutMs, out output, out _);
    }
}