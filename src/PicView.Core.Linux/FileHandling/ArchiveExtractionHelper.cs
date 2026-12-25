using PicView.Core.DebugTools;
using PicView.Core.FileHandling;

namespace PicView.Core.Linux.FileHandling;

/// <summary>
///     Extracts archives that cannot be read in-process (such as 7z and cb7) with a 7-Zip compatible
///     command line extractor installed on the system.
/// </summary>
public static class ArchiveExtractionHelper
{
    // 7-Zip for Linux installs its console tool as 7zz, older p7zip packages as 7z or 7za.
    private static readonly string[] ExtractorNames = ["7zz", "7z", "7za", "7zzs"];

    /// <summary>
    ///     Extracts the supported image files of the archive into <paramref name="tempDirectory" /> using the
    ///     first extractor found on PATH.
    /// </summary>
    /// <returns>True when an extractor was found and exited with code 0.</returns>
    public static async Task<bool> ExtractWithLocalSoftwareAsync(string pathToArchiveFile, string tempDirectory)
    {
        if (string.IsNullOrWhiteSpace(pathToArchiveFile) || string.IsNullOrWhiteSpace(tempDirectory) ||
            !File.Exists(pathToArchiveFile))
        {
            return false;
        }

        var extractor = FindExtractor();
        if (extractor is null)
        {
            return false;
        }

        var archivePath = Path.GetFullPath(pathToArchiveFile);
        var arguments = BuildArguments(archivePath, Path.GetFullPath(tempDirectory));

        // Extraction only ends when every entry is written, so wait without a timeout like the Windows
        // implementation does. RunCapture drains both output streams so a chatty child cannot deadlock.
        var (success, error) = await Task.Run(() =>
        {
            var exited = LinuxProcess.RunCapture(extractor, arguments, Timeout.Infinite, out _, out var stderr);
            return (exited, stderr);
        }).ConfigureAwait(false);

        if (!success)
        {
            DebugHelper.LogDebug(nameof(ArchiveExtractionHelper), nameof(ExtractWithLocalSoftwareAsync),
                $"Extracting \"{archivePath}\" with {extractor} failed: {error}");
        }

        return success;
    }

    /// <summary>
    ///     Builds the 7-Zip arguments: extract the supported image extensions, including files in nested
    ///     folders, without overwriting existing files and matching the extensions case-insensitively.
    /// </summary>
    internal static List<string> BuildArguments(string archivePath, string tempDirectory)
    {
        var arguments = new List<string>
        {
            "x",
            archivePath,
            $"-o{tempDirectory}",
            "-y",
            "-bd",
            "-r",
            "-aou",
            "-ssc-"
        };
        foreach (var extension in SupportedFiles.FileExtensions)
        {
            arguments.Add($"*{extension}");
        }

        return arguments;
    }

    /// <summary>
    ///     Returns the full path of the first 7-Zip compatible extractor found on PATH, or null when none is
    ///     installed.
    /// </summary>
    internal static string? FindExtractor(string? pathVariable = null)
    {
        var path = pathVariable ?? Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var directories = path.Split(Path.PathSeparator,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var directory in directories)
        {
            foreach (var name in ExtractorNames)
            {
                var candidate = Path.Combine(directory, name);
                if (File.Exists(candidate) && IsExecutable(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static bool IsExecutable(string path)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                return true;
            }

            var mode = File.GetUnixFileMode(path);
            return mode.HasFlag(UnixFileMode.UserExecute) || mode.HasFlag(UnixFileMode.GroupExecute) ||
                   mode.HasFlag(UnixFileMode.OtherExecute);
        }
        catch (Exception)
        {
            return false;
        }
    }
}