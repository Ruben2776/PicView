using System.Diagnostics;

namespace PicView.Core.Linux.FileFunctions;

public static class FileProperties
{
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

        // There is no freedesktop standard for opening the properties dialog of a file.
        // The file managers of the major desktops each expose a command line switch, and
        // LibreOffice is kept as a last resort because many distributions ship it.
        var fileManager = DetectFileManager();
        switch (fileManager)
        {
            case LinuxFileManager.Nautilus:
            case LinuxFileManager.Nemo:
            case LinuxFileManager.Caja:
                if (TryRun(fileManager.ToString().ToLowerInvariant(), fullPath, "--properties") ||
                    TryRun(fileManager.ToString().ToLowerInvariant(), "--properties", fullPath))
                {
                    return;
                }

                break;
            case LinuxFileManager.Dolphin:
                if (TryRun("dolphin", out _, "--select", fullPath))
                {
                    return;
                }

                break;
            case LinuxFileManager.Thunar:
                if (TryRun("thunar", out _, fullPath))
                {
                    // Thunar has no properties dialog switch; selecting the file is the closest fallback
                    return;
                }

                break;
            case LinuxFileManager.Pcmanfm:
            case LinuxFileManager.PcmanfmQt:
                if (TryRun(fileManager == LinuxFileManager.PcmanfmQt ? "pcmanfm-qt" : "pcmanfm", out _, fullPath))
                {
                    return;
                }

                break;
        }

        TryRun("libreoffice", out _, "--view", fullPath);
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
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "xdg-mime",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            startInfo.ArgumentList.Add("query");
            startInfo.ArgumentList.Add("default");
            startInfo.ArgumentList.Add("inode/directory");
            using var process = Process.Start(startInfo);
            if (process is not null)
            {
                var output = process.StandardOutput.ReadToEnd().Trim().ToLowerInvariant();
                process.WaitForExit(3000);
                if (output.Contains("nautilus", StringComparison.Ordinal)) return LinuxFileManager.Nautilus;
                if (output.Contains("nemo", StringComparison.Ordinal)) return LinuxFileManager.Nemo;
                if (output.Contains("caja", StringComparison.Ordinal)) return LinuxFileManager.Caja;
                if (output.Contains("dolphin", StringComparison.Ordinal)) return LinuxFileManager.Dolphin;
                if (output.Contains("thunar", StringComparison.Ordinal)) return LinuxFileManager.Thunar;
                if (output.Contains("pcmanfm-qt", StringComparison.Ordinal)) return LinuxFileManager.PcmanfmQt;
                if (output.Contains("pcmanfm", StringComparison.Ordinal)) return LinuxFileManager.Pcmanfm;
            }
        }
        catch (Exception)
        {
            // Fall through to environment detection
        }

        var desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")?.ToLowerInvariant() ?? string.Empty;
        if (desktop.Contains("kde", StringComparison.Ordinal)) return LinuxFileManager.Dolphin;
        if (desktop.Contains("xfce", StringComparison.Ordinal)) return LinuxFileManager.Thunar;
        if (desktop.Contains("cinnamon", StringComparison.Ordinal)) return LinuxFileManager.Nemo;
        if (desktop.Contains("mate", StringComparison.Ordinal)) return LinuxFileManager.Caja;
        if (desktop.Contains("lxqt", StringComparison.Ordinal)) return LinuxFileManager.PcmanfmQt;
        if (desktop.Contains("lxde", StringComparison.Ordinal)) return LinuxFileManager.Pcmanfm;
        if (desktop.Contains("gnome", StringComparison.Ordinal) || desktop.Contains("unity", StringComparison.Ordinal) || desktop.Contains("budgie", StringComparison.Ordinal))
        {
            return LinuxFileManager.Nautilus;
        }

        return LinuxFileManager.Unknown;
    }

    private static bool TryRun(string fileName, string fullPath, string option)
    {
        return TryRun(fileName, out _, option, fullPath);
    }

    private static bool TryRun(string fileName, out string output, params string[] arguments)
    {
        output = string.Empty;
        try
        {
            var startInfo = new ProcessStartInfo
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

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return false;
            }

            // The file manager keeps running after opening the dialog, so only wait for an early failure
            if (process.WaitForExit(1000))
            {
                output = process.StandardOutput.ReadToEnd();
                return process.ExitCode == 0;
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}