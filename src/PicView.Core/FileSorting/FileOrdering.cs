using System.Runtime.InteropServices;

namespace PicView.Core.FileSorting;

/// <summary>
/// What an archive entry offers for ordering before it is extracted.
/// </summary>
public readonly record struct ArchiveEntryOrderKey(string Name, string Key, long Size, DateTime? Modified);

/// <summary>
/// The date a file takes for the Date field where no date was read for it: the earlier of its creation and last write
/// time, as the file manager shows it, or its creation time alone, as the EXIF date taken is ordered by (ADR-0052).
/// </summary>
public enum DateFallback
{
    EarlierOfCreatedAndWritten,
    CreationTime
}

/// <summary>
/// A <see cref="FileOrder"/> with the name comparison to apply it with: the one comparison for files and archive entries.
/// </summary>
/// <param name="knownDate">The date read from the file manager for a file, which the Date field takes before the
/// file system's; null, or a null result, where none was read.</param>
/// <param name="dateFallback">The date a file takes where none was read for it.</param>
public sealed class FileOrdering(FileOrder order, Func<string, string, int> compareNames,
    Func<FileInfo, DateTime?>? knownDate = null,
    DateFallback dateFallback = DateFallback.EarlierOfCreatedAndWritten)
{
    // What the file system reports for a file that does not exist.
    private static readonly DateTime MissingFileTime = DateTime.FromFileTimeUtc(0);

    public FileOrder Order { get; } = order;

    /// <summary>
    /// The name comparison alone, with the direction applied.
    /// </summary>
    public int CompareNames(string a, string b) => Direction(compareNames(a, b));

    /// <summary>
    /// Never called for Random.
    /// </summary>
    public int Compare(FileInfo a, FileInfo b) => Compare(CompareField(a, b), a, b);

    // From how the files compare in the field alone
    private int Compare(int result, FileInfo a, FileInfo b)
    {
        if (result == 0)
        {
            result = compareNames(a.Name, b.Name);
        }

        if (result == 0)
        {
            result = string.CompareOrdinal(a.FullName, b.FullName);
        }

        return Direction(result);
    }

    public int Compare(in ArchiveEntryOrderKey a, in ArchiveEntryOrderKey b)
    {
        var result = CompareField(a, b);
        if (result == 0)
        {
            result = compareNames(a.Name, b.Name);
        }

        // The name is the flat name the entry is extracted under, so this ends as its file does, on the path in one
        // folder, where the name comparison calls two names equal, as a natural one can 01.jpg and 1.jpg
        if (result == 0)
        {
            result = string.CompareOrdinal(a.Name, b.Name);
        }

        if (result == 0)
        {
            result = string.CompareOrdinal(a.Key, b.Key);
        }

        return Direction(result);
    }

    /// <summary>
    /// The files in this order. Random shuffles them.
    /// </summary>
    public List<FileInfo> Sort(IEnumerable<FileInfo> files)
    {
        var list = new List<FileInfo>(files);
        if (Order.By == SortFilesBy.Random)
        {
            Random.Shared.Shuffle(CollectionsMarshal.AsSpan(list));
            return list;
        }

        if (Order.By == SortFilesBy.Date)
        {
            SortByDate(CollectionsMarshal.AsSpan(list));
            return list;
        }

        // The comparison ends in the full path, so no two distinct files tie and an unstable sort cannot reorder any.
        list.Sort(Compare);
        return list;
    }

    /// <summary>
    /// Sorts by the Date field, asking for each file's date once: a date that was read is looked up by the file's path,
    /// which costs more than the rest of a comparison. A date read while this sorts does not change the order halfway.
    /// </summary>
    private void SortByDate(Span<FileInfo> files)
    {
        var dated = new (DateTime Date, FileInfo File)[files.Length];
        for (var i = 0; i < files.Length; i++)
        {
            dated[i] = (DateOf(files[i]), files[i]);
        }

        Array.Sort(dated, (a, b) => Compare(a.Date.CompareTo(b.Date), a.File, b.File));
        for (var i = 0; i < files.Length; i++)
        {
            files[i] = dated[i].File;
        }
    }

    /// <summary>
    /// Whether <paramref name="files"/> are in this order now, as they stop being when what a field compares changes
    /// under them: the Date field, once dates are read. Random has no order to be out of.
    /// </summary>
    public bool IsSorted(IReadOnlyList<FileInfo> files)
    {
        if (Order.By == SortFilesBy.Random)
        {
            return true;
        }

        for (var i = 1; i < files.Count; i++)
        {
            if (Compare(files[i - 1], files[i]) > 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Where <paramref name="file"/> goes in <paramref name="sorted"/>. Random appends.
    /// </summary>
    public int InsertPosition(IReadOnlyList<FileInfo> sorted, FileInfo file)
    {
        if (Order.By == SortFilesBy.Random)
        {
            return sorted.Count;
        }

        var low = 0;
        var high = sorted.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (Compare(sorted[middle], file) <= 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    // The sign alone is flipped, as negating int.MinValue gives int.MinValue
    private int Direction(int result) => Order.Ascending ? result : -Math.Sign(result);

    // The same extension for a file and an entry of the same name, compared without a string per comparison
    private static int CompareExtensions(string a, string b) =>
        Path.GetExtension(a.AsSpan()).CompareTo(Path.GetExtension(b.AsSpan()), StringComparison.OrdinalIgnoreCase);

    private int CompareField(FileInfo a, FileInfo b) => Order.By switch
    {
        SortFilesBy.FileSize => SizeOf(a).CompareTo(SizeOf(b)),
        SortFilesBy.CreationTime => TimeOf(a, SortFilesBy.CreationTime).CompareTo(TimeOf(b, SortFilesBy.CreationTime)),
        SortFilesBy.LastAccessTime => TimeOf(a, SortFilesBy.LastAccessTime).CompareTo(TimeOf(b, SortFilesBy.LastAccessTime)),
        SortFilesBy.LastWriteTime => TimeOf(a, SortFilesBy.LastWriteTime).CompareTo(TimeOf(b, SortFilesBy.LastWriteTime)),
        SortFilesBy.Date => DateOf(a).CompareTo(DateOf(b)),
        SortFilesBy.Extension => CompareExtensions(a.Name, b.Name),
        _ => compareNames(a.Name, b.Name)
    };

    private int CompareField(in ArchiveEntryOrderKey a, in ArchiveEntryOrderKey b) => Order.By switch
    {
        SortFilesBy.FileSize => a.Size.CompareTo(b.Size),
        SortFilesBy.CreationTime or SortFilesBy.LastAccessTime or SortFilesBy.LastWriteTime or SortFilesBy.Date =>
            (a.Modified ?? DateTime.MinValue).CompareTo(b.Modified ?? DateTime.MinValue),
        SortFilesBy.Extension => CompareExtensions(a.Name, b.Name),
        _ => compareNames(a.Name, b.Name)
    };

    private static long SizeOf(FileInfo file)
    {
        try
        {
            return file.Length;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static DateTime TimeOf(FileInfo file, SortFilesBy field)
    {
        try
        {
            var time = field switch
            {
                SortFilesBy.CreationTime => file.CreationTimeUtc,
                SortFilesBy.LastAccessTime => file.LastAccessTimeUtc,
                _ => file.LastWriteTimeUtc
            };
            return time == MissingFileTime ? DateTime.MinValue : time;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return DateTime.MinValue;
        }
    }

    /// <summary>
    /// The date <paramref name="file"/> takes for the Date field: the date read for it when there is one, else by the
    /// <see cref="DateFallback"/> of this ordering. The earlier of its creation and last write time, as the file manager
    /// shows it, or its creation time alone. A file with either of them missing has no date, as the file manager shows
    /// none for it, and goes before every dated file. The one place the Date field takes a file's date from, so a
    /// date taken, once known, has one place to take precedence in.
    /// </summary>
    private DateTime DateOf(FileInfo file)
    {
        if (knownDate?.Invoke(file) is { } known)
        {
            return known;
        }

        if (dateFallback is DateFallback.CreationTime)
        {
            return TimeOf(file, SortFilesBy.CreationTime);
        }

        try
        {
            var created = file.CreationTimeUtc;
            var written = file.LastWriteTimeUtc;
            if (created == MissingFileTime || written == MissingFileTime)
            {
                return DateTime.MinValue;
            }

            return created < written ? created : written;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return DateTime.MinValue;
        }
    }
}
