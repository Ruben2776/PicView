using PicView.Core.FileHandling;
using PicView.Core.Navigation.Interfaces;

namespace PicView.Core.FileSorting;

/// <summary>
/// The files of a Listed Directory in its File Order, with the ordering they are in, the directory they were listed
/// from, whether its subfolders' files are among them, and the order taken from the file manager for it, if one was.
/// </summary>
public readonly record struct Listing(
    IReadOnlyList<FileInfo> Files,
    FileOrdering Ordering,
    string? Directory,
    bool WithSubdirectories,
    FileOrder? Followed);

/// <summary>
/// Whether a listing may take another tab's Listing of the directory instead of reading the disk (ADR-0049), and
/// which tab asks, so its own Listing is never taken.
/// </summary>
public readonly record struct ListingReuse(bool Allowed, ViewModels.TabViewModel? Asker)
{
    /// <summary>The disk is read whatever other tabs list, as when relisting a folder.</summary>
    public static ListingReuse None => new(false, null);

    /// <summary>Any tab's current Listing of the directory may be taken, for a listing no tab asks for.</summary>
    public static ListingReuse Any => new(true, null);

    /// <summary>Another tab's current Listing may be taken for <paramref name="tab"/>, never its own.</summary>
    public static ListingReuse For(ViewModels.TabViewModel tab) => new(true, tab);
}

/// <summary>
/// Lists a directory in its File Order, the same way wherever it is listed: a tab's Load, App Start before the first
/// image shows, or Batch Resize. It asks the file manager how it shows the directory, takes another tab's Listing
/// while that one is current, and builds the ordering from the directory's File Order, the platform's name comparison
/// and the dates read under the Date rule in effect.
/// </summary>
/// <remarks>
/// Holds no state of its own, so one made from a tab's services at any time lists as any other does. It moves no work
/// off the caller's thread: a caller on the UI thread runs it on the thread pool.
/// </remarks>
public sealed class DirectoryListing(
    DirectoryOrders orders,
    FileDates dates,
    FileDates takenDates,
    Func<string, string, int> compareNames,
    IFileWatcherService? watcher = null)
{
    /// <summary>
    /// The files around <paramref name="file"/>: those of <paramref name="root"/> when the file is inside it and
    /// among its files, else those of the file's own folder.
    /// </summary>
    /// <param name="root">The directory to list instead of the file's own, as the remembered start-up directory
    /// when browsing subdirectories; null for the file's own folder.</param>
    public async ValueTask<Listing> AroundAsync(FileInfo file, string? root, ListingReuse reuse,
        CancellationToken ct)
    {
        // Read once, so the listing and what the tab records of it agree when the setting changes meanwhile
        var withSubdirectories = Settings.Sorting.IncludeSubDirectories;
        if (root is not null && IsInside(file, root))
        {
            var rootFollowed = await orders.FollowAsync(root, ct).ConfigureAwait(false);
            if (ListedByAnotherTab(root, withSubdirectories, file, reuse) is { } rootListing)
            {
                return new Listing(rootListing.Files, rootListing.Ordering, root, withSubdirectories, rootFollowed);
            }

            var rootOrdering = OrderingFor(root, rootFollowed);
            var fromRoot = FileListRetriever.RetrieveFiles(new FileInfo(root), rootOrdering);
            // Without subdirectories, a file deeper in the root is not listed from it
            if (Contains(fromRoot, file))
            {
                return new Listing(fromRoot, rootOrdering, root, withSubdirectories, rootFollowed);
            }
        }

        var folder = file.DirectoryName;
        var followed = await orders.FollowAsync(folder, ct).ConfigureAwait(false);
        if (ListedByAnotherTab(folder, withSubdirectories, file, reuse) is { } listing)
        {
            return new Listing(listing.Files, listing.Ordering, folder, withSubdirectories, followed);
        }

        var ordering = OrderingFor(folder, followed);
        return new Listing(FileListRetriever.RetrieveFiles(file, ordering), ordering, folder, withSubdirectories,
            followed);
    }

    /// <summary>
    /// Whether <paramref name="file"/> is inside <paramref name="directory"/> or one of its subfolders, by path, so
    /// a folder whose name only starts with the directory's is not.
    /// </summary>
    public static bool IsInside(FileInfo file, string directory)
    {
        // A root such as E:\ or / keeps its separator when trimmed, so it is not given a second one
        var full = Path.GetFullPath(directory);
        var prefix = Path.EndsInDirectorySeparator(full) ? full : full + Path.DirectorySeparatorChar;
        return file.FullName.StartsWith(prefix, FilePaths.Comparison);
    }

    /// <summary>
    /// The list another tab has of <paramref name="directory"/>, with the ordering it is in, when reuse is allowed
    /// and that list is one a listing now would give: listed with the same Include Subdirectories, and kept as the
    /// folder has it by that tab's own watch of the directory (ADR-0049). Null when no tab has such a list, or it
    /// lacks <paramref name="file"/>, as one written a moment ago; the directory is then listed from the disk.
    /// </summary>
    private (IReadOnlyList<FileInfo> Files, FileOrdering Ordering)? ListedByAnotherTab(string? directory,
        bool withSubdirectories, FileInfo? file, ListingReuse reuse)
    {
        if (!reuse.Allowed || watcher is null || DirectoryOrders.KeyOf(directory) is not { } key)
        {
            return null;
        }

        foreach (var other in orders.TabsListing(key))
        {
            if (ReferenceEquals(other, reuse.Asker) || other.IsDisposed ||
                other.Order.IsListedWithSubdirectories != withSubdirectories ||
                !watcher.IsWatching(other, key) || other.ImageIterator is not { } iterator)
            {
                continue;
            }

            var (files, ordering) = iterator.Snapshot();
            // A tab that left the directory while its list was read has another directory's files
            if (files.Count is 0 ||
                !string.Equals(other.Order.ListedDirectory.CurrentValue, key, FilePaths.Comparison) ||
                (file is not null && !Contains(files, file)))
            {
                continue;
            }

            return (files, ordering);
        }

        return null;
    }

    private static bool Contains(IReadOnlyList<FileInfo> files, FileInfo file) =>
        Navigation.SideBySidePair.IndexOf(files, file) is not null;

    /// <summary>
    /// The files of an opened <paramref name="folder"/>.
    /// </summary>
    public async ValueTask<Listing> FolderAsync(string folder, ListingReuse reuse, CancellationToken ct)
    {
        // Read once, so the listing and what the tab records of it agree when the setting changes meanwhile
        var withSubdirectories = Settings.Sorting.IncludeSubDirectories;
        var followed = await orders.FollowAsync(folder, ct).ConfigureAwait(false);
        if (ListedByAnotherTab(folder, withSubdirectories, null, reuse) is { } listing)
        {
            return new Listing(listing.Files, listing.Ordering, folder, withSubdirectories, followed);
        }

        var ordering = OrderingFor(folder, followed);
        return new Listing(FileListRetriever.RetrieveFiles(new FileInfo(folder), ordering), ordering, folder,
            withSubdirectories, followed);
    }

    /// <summary>
    /// The ordering <paramref name="directory"/> lists with now: its File Order, the Default File Order for a
    /// directory no tab lists, with the platform's name comparison and the dates read under the Date rule in effect.
    /// </summary>
    public FileOrdering OrderingFor(string? directory) => OrderingWith(orders.OrderOf(directory));

    // The order taken from the file manager, which a directory no tab lists yet has nowhere else; the directory's
    // own otherwise
    private FileOrdering OrderingFor(string? directory, FileOrder? followed) =>
        followed is { } order ? OrderingWith(order) : OrderingFor(directory);

    /// <summary>
    /// The dates the Date field sorts by under the rule in effect (ADR-0052): the file manager's while following it,
    /// else the EXIF dates taken; never the one for the other rule.
    /// </summary>
    public FileDates DatesInEffect => DateRule.For(orders).FollowsFileManager ? dates : takenDates;

    private FileOrdering OrderingWith(FileOrder order)
    {
        // The Date field sorts by the dates read under the rule in effect, where there are any
        var read = DatesInEffect;
        return new FileOrdering(order, compareNames, read.CanRead ? read.Known : null, DateRule.For(orders).Fallback);
    }
}
