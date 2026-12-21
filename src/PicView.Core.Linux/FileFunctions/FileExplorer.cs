using PicView.Core.DebugTools;

namespace PicView.Core.Linux.FileFunctions;

public static class FileExplorer
{
    private const int DbusTimeoutMs = 5000;

    /// <summary>
    /// Opens the file manager with the file selected, through the freedesktop
    /// <c>org.freedesktop.FileManager1.ShowItems</c> D-Bus call (Nautilus, Dolphin, Nemo, Caja, Thunar...).
    /// Falls back to opening the containing folder with <c>xdg-open</c>.
    /// </summary>
    /// <remarks>Blocks until the file manager answers, so call it off the UI thread.</remarks>
    public static void OpenFolderAndSelectFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var fullPath = Path.GetFullPath(path);
        var uri = new Uri(fullPath).AbsoluteUri;

        if (FileManagerDbus.ShowItems(uri))
        {
            return;
        }

        var folder = Directory.Exists(fullPath) ? fullPath : Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        RunDetached("xdg-open", [folder]);
    }

    private static bool RunDetached(string fileName, string[] args)
    {
        try
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo(fileName)
            {
                UseShellExecute = false
            };
            foreach (var arg in args)
            {
                startInfo.ArgumentList.Add(arg);
            }

            using var process = System.Diagnostics.Process.Start(startInfo);
            return process is not null;
        }
        catch (Exception ex)
        {
            // Not installed: the caller has no further fallback
            DebugHelper.LogDebug(nameof(FileExplorer), fileName, ex);
            return false;
        }
    }
}