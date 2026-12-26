using PicView.Core.DebugTools;

namespace PicView.Core.FileHandling;

/// <summary>
/// Compares whole paths as the system does: names that differ only in letter case are two files on Linux, and the same
/// one on Windows and macOS.
/// </summary>
public static class FilePaths
{
    /// <summary>
    /// How paths compare on this system.
    /// </summary>
    public static StringComparison Comparison { get; } =
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>
    /// Compares as <see cref="Comparison"/> does, for collections with a path as their key.
    /// </summary>
    public static StringComparer Comparer { get; } = StringComparer.FromComparison(Comparison);

    /// <summary>
    /// Whether both are the same path on this system. Reads nothing from the disk.
    /// </summary>
    public static bool AreSame(ReadOnlySpan<char> a, ReadOnlySpan<char> b) => a.Equals(b, Comparison);

    /// <summary>
    /// Whether both paths lead to one file, asked of the disk when they differ only in letter case. To ask before
    /// deleting or overwriting one of them, since a drive may differ from the system: Linux also mounts drives that
    /// ignore case. Paths that cannot be looked up count as one, so nothing is deleted.
    /// </summary>
    public static bool AreOneFile(string a, string b) => AreOneFile(a, b, Path.Exists,
        static folder => Directory.EnumerateFileSystemEntries(folder).Select(static entry => Path.GetFileName(entry)));

    /// <param name="exists">Whether a path leads to a file or folder.</param>
    /// <param name="namesIn">The names a folder lists.</param>
    /// <inheritdoc cref="AreOneFile(string, string)"/>
    internal static bool AreOneFile(string a, string b, Func<string, bool> exists,
        Func<string, IEnumerable<string>> namesIn)
    {
        if (string.Equals(a, b, StringComparison.Ordinal))
        {
            return true;
        }

        if (!string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            return exists(a) && exists(b) && !AreListedApart(a, b, namesIn);
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(FilePaths), nameof(AreOneFile), ex);
            return true;
        }
    }

    // Whether some folder on the way lists both spellings, which makes them two
    private static bool AreListedApart(string a, string b, Func<string, IEnumerable<string>> namesIn)
    {
        while (!string.Equals(a, b, StringComparison.Ordinal) && Path.GetDirectoryName(a) is { } folderOfA &&
               Path.GetDirectoryName(b) is { } folderOfB)
        {
            var nameOfA = Path.GetFileName(a);
            var nameOfB = Path.GetFileName(b);
            if (!string.Equals(nameOfA, nameOfB, StringComparison.Ordinal))
            {
                var listsA = false;
                var listsB = false;
                foreach (var name in namesIn(folderOfA))
                {
                    listsA |= string.Equals(name, nameOfA, StringComparison.Ordinal);
                    listsB |= string.Equals(name, nameOfB, StringComparison.Ordinal);
                }

                if (listsA && listsB)
                {
                    return true;
                }
            }

            a = folderOfA;
            b = folderOfB;
        }

        return false;
    }
}
