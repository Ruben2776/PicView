using System.Diagnostics;

namespace PicView.Core.Linux.AppLaunching;

/// <summary>
///     Finds installed desktop applications that can open a file, based on the freedesktop.org
///     MIME type associations declared in .desktop entries.
/// </summary>
public static class AssociatedApplications
{
    /// <summary>
    ///     Returns the applications declaring support for the file's MIME type, sorted by name.
    /// </summary>
    public static async Task<DesktopEntry[]> GetApplicationsForFileAsync(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return [];
        }

        var mimeType = await GetMimeTypeAsync(filePath).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(mimeType) ? [] : GetApplicationsForMime(mimeType);
    }

    public static async Task<string?> GetMimeTypeAsync(string filePath)
    {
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
            startInfo.ArgumentList.Add("filetype");
            startInfo.ArgumentList.Add(filePath);

            using var process = Process.Start(startInfo);
            if (process is not null)
            {
                var output = await process.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
                await process.WaitForExitAsync().ConfigureAwait(false);
                var mimeType = output.Trim();
                if (process.ExitCode == 0 && !string.IsNullOrWhiteSpace(mimeType) &&
                    !string.Equals(mimeType, "application/octet-stream", StringComparison.OrdinalIgnoreCase))
                {
                    return mimeType;
                }
            }
        }
        catch (Exception)
        {
            // Fall back to the extension table below
        }

        return GetMimeTypeFromExtension(filePath);
    }

    public static string? GetMimeTypeFromExtension(string filePath)
    {
        var extension = Path.GetExtension(filePath).ToLowerInvariant();
        return extension switch
        {
            ".jpg" or ".jpeg" or ".jpe" or ".jfif" => "image/jpeg",
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".webp" => "image/webp",
            ".tif" or ".tiff" => "image/tiff",
            ".svg" or ".svgz" => "image/svg+xml",
            ".ico" => "image/x-icon",
            ".avif" => "image/avif",
            ".heic" => "image/heic",
            ".heif" => "image/heif",
            ".jxl" => "image/jxl",
            ".psd" => "image/vnd.adobe.photoshop",
            ".xcf" => "image/x-xcf",
            ".tga" => "image/x-tga",
            _ => null
        };
    }

    public static DesktopEntry[] GetApplicationsForMime(string mimeType, IEnumerable<string>? applicationDirectories = null)
    {
        if (string.IsNullOrWhiteSpace(mimeType))
        {
            return [];
        }

        var directories = applicationDirectories?.ToList() ?? GetApplicationDirectories();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var entries = new List<DesktopEntry>();

        foreach (var directory in directories)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                continue;
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(directory, "*.desktop", SearchOption.TopDirectoryOnly);
            }
            catch (Exception)
            {
                continue;
            }

            Array.Sort(files, StringComparer.Ordinal);
            foreach (var file in files)
            {
                var id = Path.GetFileName(file);
                // A desktop file in a higher priority directory overrides ones with the same id
                if (!seenIds.Add(id))
                {
                    continue;
                }

                // PicView itself is never offered as an "open with" target
                if (string.Equals(id, "picview.desktop", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!DesktopEntry.TryLoad(file, out var entry))
                {
                    continue;
                }

                if (entry.NoDisplay || entry.Hidden || entry.Terminal)
                {
                    continue;
                }

                if (!entry.MimeTypes.Contains(mimeType, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                entries.Add(entry);
            }
        }

        return entries
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.DesktopFilePath, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    ///     Application directories in XDG search order: user data dir, XDG_DATA_DIRS, Flatpak exports.
    /// </summary>
    public static IReadOnlyList<string> GetApplicationDirectories()
    {
        var directories = new List<string>();
        var dataDirectories = new List<string>();

        var home = Environment.GetEnvironmentVariable("HOME");
        if (string.IsNullOrWhiteSpace(home))
        {
            home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        if (!string.IsNullOrWhiteSpace(home))
        {
            directories.Add(Path.Combine(home, ".local", "share", "flatpak", "exports", "share", "applications"));
        }

        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrWhiteSpace(dataHome) && Path.IsPathRooted(dataHome))
        {
            dataDirectories.Add(dataHome);
        }
        else if (!string.IsNullOrWhiteSpace(home))
        {
            dataDirectories.Add(Path.Combine(home, ".local", "share"));
        }

        var dataDirs = Environment.GetEnvironmentVariable("XDG_DATA_DIRS");
        if (string.IsNullOrWhiteSpace(dataDirs))
        {
            dataDirs = "/usr/local/share:/usr/share";
        }

        foreach (var directory in dataDirs.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Path.IsPathRooted(directory))
            {
                dataDirectories.Add(directory);
            }
        }

        foreach (var directory in dataDirectories)
        {
            directories.Add(Path.Combine(directory, "applications"));
        }

        directories.Add("/var/lib/flatpak/exports/share/applications");
        return directories;
    }
}