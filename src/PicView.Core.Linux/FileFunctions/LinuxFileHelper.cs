using System.Globalization;
using System.Text;

namespace PicView.Core.Linux.FileFunctions;

public static class LinuxFileHelper
{
    private const string TrashInfoHeader = "[Trash Info]";
    private const int MaxTrashNameAttempts = 100_000;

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
        string? reservedInfoPath = null;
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

            // Atomically reserve both the .trashinfo name and the matching destination name.
            // FileMode.CreateNew makes name selection safe against concurrent trash operations:
            // only one operation can create a given .trashinfo file, and no other operation can
            // pick the same destination name.
            if (!TryReserveTrashEntry(name, fullPath, filesDirectory, infoDirectory,
                    out var destinationPath, out var infoPath))
            {
                return false;
            }

            reservedInfoPath = infoPath;
            var isDirectory = IsDirectory(fullPath) && !IsSymbolicLink(fullPath);
            try
            {
                if (isDirectory)
                {
                    Directory.Move(fullPath, destinationPath);
                }
                else
                {
                    File.Move(fullPath, destinationPath);
                }

                return true;
            }
            catch (IOException)
            {
                // The file may live on another filesystem than the trash directory.
                // The trash spec allows copying the entry there and removing the original.
            }

            if (PathExists(destinationPath))
            {
                // Another process created the destination despite its reserved name; never clean it up.
                TryDeleteFile(infoPath);
                reservedInfoPath = null;
                return false;
            }

            try
            {
                // Copy phase: failures here mean the original is untouched and the partial
                // destination belongs to this operation, so it can be cleaned up safely.
                var removedOriginal = isDirectory
                    ? CopyDirectoryAndRemoveOriginal(fullPath, destinationPath)
                    : CopyFileAndRemoveOriginal(fullPath, destinationPath);

                // If copying completed but removing the original failed (for example a partially
                // deleted directory), keep the completed trash copy and its metadata intact.
                // It is the only remaining copy of any entries already removed from the source.
                return removedOriginal;
            }
            catch (Exception)
            {
                TryDeletePath(destinationPath);
                TryDeleteFile(infoPath);
                reservedInfoPath = null;
                return false;
            }
        }
        catch (Exception)
        {
            if (reservedInfoPath is not null)
            {
                TryDeleteFile(reservedInfoPath);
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

    private static bool TryReserveTrashEntry(string name, string fullPath, string filesDirectory,
        string infoDirectory, out string destinationPath, out string infoPath)
    {
        destinationPath = string.Empty;
        infoPath = string.Empty;

        var trashInfo = BuildTrashInfo(fullPath, DateTime.Now);
        var extension = Path.GetExtension(name);
        var stem = Path.GetFileNameWithoutExtension(name);
        if (string.IsNullOrEmpty(stem))
        {
            stem = name;
            extension = string.Empty;
        }

        for (var attempt = 0; attempt < MaxTrashNameAttempts; attempt++)
        {
            var candidate = attempt == 0 ? name : $"{stem}.{attempt + 1}{extension}";
            var candidateInfo = Path.Combine(infoDirectory, candidate + ".trashinfo");
            var candidateDestination = Path.Combine(filesDirectory, candidate);

            if (PathExists(candidateDestination))
            {
                continue; // An orphaned trash file without a .trashinfo entry
            }

            if (!TryCreateTrashInfo(candidateInfo, trashInfo))
            {
                continue; // Another operation reserved this name first
            }

            if (PathExists(candidateDestination))
            {
                // Re-check after the atomic reservation before taking ownership of the name.
                TryDeleteFile(candidateInfo);
                continue;
            }

            destinationPath = candidateDestination;
            infoPath = candidateInfo;
            return true;
        }

        return false;
    }

    private static bool TryCreateTrashInfo(string infoPath, string content)
    {
        var created = false;
        try
        {
            using var stream = new FileStream(infoPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            created = true;
            var bytes = Encoding.UTF8.GetBytes(content);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(flushToDisk: true);
            return true;
        }
        catch (Exception)
        {
            if (created)
            {
                TryDeleteFile(infoPath);
            }

            return false;
        }
    }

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

    /// <summary>
    ///     Copies a cross-filesystem entry into the trash. Returns true only when the original was
    ///     fully removed; false means the trash copy is complete and must be preserved.
    /// </summary>
    private static bool CopyDirectoryAndRemoveOriginal(string sourcePath, string destinationPath)
    {
        CopyDirectoryRecursively(sourcePath, destinationPath);
        try
        {
            Directory.Delete(sourcePath, recursive: true);
            return true;
        }
        catch (Exception)
        {
            // The recursive delete may already have removed some files. Keep the completed
            // trash copy and its metadata so no file is permanently lost.
            return false;
        }
    }

    private static bool CopyFileAndRemoveOriginal(string sourcePath, string destinationPath)
    {
        if (IsSymbolicLink(sourcePath))
        {
            var linkTarget = GetLinkTarget(sourcePath);
            if (linkTarget is null)
            {
                throw new IOException("Could not read symbolic link target.");
            }

            // Preserve the link itself instead of copying the file or directory it points to.
            if (IsDirectory(sourcePath))
            {
                Directory.CreateSymbolicLink(destinationPath, linkTarget);
            }
            else
            {
                File.CreateSymbolicLink(destinationPath, linkTarget);
            }
        }
        else
        {
            File.Copy(sourcePath, destinationPath, overwrite: false);
        }

        try
        {
            File.Delete(sourcePath);
            return true;
        }
        catch (Exception)
        {
            // Keep the complete copy in the trash; the original still exists at its old path.
            return false;
        }
    }

    private static string? GetLinkTarget(string path)
    {
        var fileTarget = new FileInfo(path).LinkTarget;
        return fileTarget ?? new DirectoryInfo(path).LinkTarget;
    }

    private static void CopyDirectoryRecursively(string sourceDirectory, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);
        var pending = new Stack<(DirectoryInfo Source, string Target)>();
        pending.Push((new DirectoryInfo(sourceDirectory), destinationDirectory));

        while (pending.Count > 0)
        {
            var (source, target) = pending.Pop();
            foreach (var entry in source.EnumerateFileSystemInfos())
            {
                var targetPath = Path.Combine(target, entry.Name);
                var linkTarget = entry.LinkTarget;
                if (linkTarget is not null)
                {
                    // Recreate symbolic links instead of following them, so a link to a directory
                    // cannot recurse into unrelated data or loop forever.
                    if (entry is DirectoryInfo)
                    {
                        Directory.CreateSymbolicLink(targetPath, linkTarget);
                    }
                    else
                    {
                        File.CreateSymbolicLink(targetPath, linkTarget);
                    }

                    continue;
                }

                switch (entry)
                {
                    case DirectoryInfo directory:
                        Directory.CreateDirectory(targetPath);
                        pending.Push((directory, targetPath));
                        break;
                    case FileInfo file:
                        File.Copy(file.FullName, targetPath, overwrite: false);
                        break;
                }
            }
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