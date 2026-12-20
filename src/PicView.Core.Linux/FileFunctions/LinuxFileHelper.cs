using System.Globalization;
using System.Text;

namespace PicView.Core.Linux.FileFunctions;

public static class LinuxFileHelper
{
    private const string TrashInfoHeader = "[Trash Info]";

    /// <summary>
    ///     Returns a file:// URL for <paramref name="path" />, or null when the path is empty or invalid.
    /// </summary>
    public static string? GetFileUrl(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return new Uri(Path.GetFullPath(path)).AbsoluteUri;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Deletes <paramref name="path" />, moving it to the trash when <paramref name="recycle" /> is true.
    /// </summary>
    /// <returns>True when the file or directory was deleted.</returns>
    public static bool DeleteFile(string path, bool recycle)
    {
        if (recycle)
        {
            return MoveFileToRecycleBinAsync(path);
        }

        try
        {
            if (IsDirectory(path) && !IsSymbolicLink(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else if (File.Exists(path) || IsSymbolicLink(path))
            {
                File.Delete(path);
            }
            else
            {
                return false;
            }

            return !PathExists(path);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    ///     Whether <see cref="DeleteFile" /> can move the path to the trash instead of deleting it permanently.
    /// </summary>
    public static bool CanMoveToRecycleBin(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            return PathExists(path) && !string.IsNullOrEmpty(GetTrashDirectory());
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    ///     Moves a file or directory to the freedesktop.org trash directory
    ///     (https://specifications.freedesktop.org/trash-spec/latest/).
    /// </summary>
    /// <returns>True when the path was moved to the trash.</returns>
    public static bool MoveFileToRecycleBinAsync(string path)
    {
        string infoPath = string.Empty;
        try
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            var fullPath = Path.GetFullPath(path);
            if (!PathExists(fullPath))
            {
                return false;
            }

            var name = Path.GetFileName(fullPath);
            if (string.IsNullOrEmpty(name))
            {
                return false; // A filesystem root cannot be trashed
            }

            var trashDirectory = GetTrashDirectory();
            if (string.IsNullOrEmpty(trashDirectory))
            {
                return false;
            }

            var filesDirectory = Path.Combine(trashDirectory, "files");
            var infoDirectory = Path.Combine(trashDirectory, "info");
            Directory.CreateDirectory(filesDirectory);
            Directory.CreateDirectory(infoDirectory);

            var uniqueName = GetUniqueTrashName(name, filesDirectory, infoDirectory);
            var destinationPath = Path.Combine(filesDirectory, uniqueName);
            infoPath = Path.Combine(infoDirectory, uniqueName + ".trashinfo");

            // The info file is written first: if the move fails it is removed again,
            // and an interrupted move never leaves an untraceable file in the trash.
            File.WriteAllText(infoPath, BuildTrashInfo(fullPath, DateTime.Now), new UTF8Encoding(false));

            try
            {
                if (IsDirectory(fullPath) && !IsSymbolicLink(fullPath))
                {
                    Directory.Move(fullPath, destinationPath);
                }
                else
                {
                    File.Move(fullPath, destinationPath);
                }
            }
            catch (IOException)
            {
                // The file may live on another filesystem than the trash directory.
                // The trash spec allows copying the entry there and removing the original.
                try
                {
                    CopyToTrashAndRemoveOriginal(fullPath, destinationPath);
                }
                catch (Exception)
                {
                    TryDeletePath(destinationPath);
                    TryDeleteFile(infoPath);
                    throw;
                }
            }
            catch (Exception)
            {
                TryDeleteFile(infoPath);
                throw;
            }

            return true;
        }
        catch (Exception)
        {
            if (!string.IsNullOrEmpty(infoPath))
            {
                TryDeleteFile(infoPath);
            }

            return false;
        }
    }

    /// <summary>
    ///     Returns the per-user trash directory, honouring <c>XDG_DATA_HOME</c>.
    /// </summary>
    public static string GetTrashDirectory()
    {
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrWhiteSpace(dataHome) && Path.IsPathRooted(dataHome))
        {
            return Path.Combine(dataHome, "Trash");
        }

        var home = Environment.GetEnvironmentVariable("HOME");
        if (string.IsNullOrWhiteSpace(home))
        {
            home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        if (string.IsNullOrWhiteSpace(home))
        {
            return string.Empty;
        }

        return Path.Combine(home, ".local", "share", "Trash");
    }

    internal static string BuildTrashInfo(string fullPath, DateTime deletionTime)
    {
        var builder = new StringBuilder();
        builder.Append(TrashInfoHeader).Append('\n');
        builder.Append("Path=").Append(EscapeTrashPath(fullPath)).Append('\n');
        builder.Append("DeletionDate=").Append(deletionTime.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)).Append('\n');
        return builder.ToString();
    }

    /// <summary>
    ///     Percent-encodes a path for the <c>Path</c> key of a .trashinfo file (RFC 2396),
    ///     keeping the path separators readable.
    /// </summary>
    internal static string EscapeTrashPath(string fullPath)
    {
        var builder = new StringBuilder(fullPath.Length);
        foreach (var b in Encoding.UTF8.GetBytes(fullPath))
        {
            var c = (char)b;
            if (b < 0x80 && (char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.' or '!' or '~' or '*' or '\'' or '(' or ')'))
            {
                builder.Append(c);
            }
            else
            {
                builder.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    private static string GetUniqueTrashName(string name, string filesDirectory, string infoDirectory)
    {
        if (!ExistsInTrash(name, filesDirectory, infoDirectory))
        {
            return name;
        }

        var extension = Path.GetExtension(name);
        var stem = Path.GetFileNameWithoutExtension(name);
        if (string.IsNullOrEmpty(stem))
        {
            stem = name;
            extension = string.Empty;
        }

        for (var i = 2; ; i++)
        {
            var candidate = $"{stem}.{i}{extension}";
            if (!ExistsInTrash(candidate, filesDirectory, infoDirectory))
            {
                return candidate;
            }
        }
    }

    private static bool ExistsInTrash(string name, string filesDirectory, string infoDirectory) =>
        PathExists(Path.Combine(filesDirectory, name)) ||
        File.Exists(Path.Combine(infoDirectory, name + ".trashinfo"));

    private static bool PathExists(string path)
    {
        try
        {
            return File.Exists(path) || Directory.Exists(path) || IsSymbolicLink(path);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool IsDirectory(string path)
    {
        try
        {
            return Directory.Exists(path);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool IsSymbolicLink(string path)
    {
        try
        {
            var fileInfo = new FileInfo(path);
            if (fileInfo.LinkTarget is not null)
            {
                return true;
            }

            var directoryInfo = new DirectoryInfo(path);
            return directoryInfo.LinkTarget is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void CopyToTrashAndRemoveOriginal(string sourcePath, string destinationPath)
    {
        if (IsDirectory(sourcePath) && !IsSymbolicLink(sourcePath))
        {
            CopyDirectoryRecursively(sourcePath, destinationPath);
            Directory.Delete(sourcePath, recursive: true);
            return;
        }

        File.Copy(sourcePath, destinationPath, overwrite: false);
        try
        {
            File.Delete(sourcePath);
        }
        catch (Exception)
        {
            TryDeleteFile(destinationPath);
            throw;
        }
    }

    private static void CopyDirectoryRecursively(string sourceDirectory, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);
        foreach (var directory in Directory.EnumerateDirectories(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceDirectory, directory);
            Directory.CreateDirectory(Path.Combine(destinationDirectory, relative));
        }

        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceDirectory, file);
            var target = Path.Combine(destinationDirectory, relative);
            var targetDirectory = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
            }

            File.Copy(file, target, overwrite: false);
        }
    }

    private static void TryDeletePath(string path)
    {
        try
        {
            if (Directory.Exists(path) && !IsSymbolicLink(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else if (File.Exists(path) || IsSymbolicLink(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception)
        {
            // Best effort cleanup
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception)
        {
            // Best effort cleanup
        }
    }
}