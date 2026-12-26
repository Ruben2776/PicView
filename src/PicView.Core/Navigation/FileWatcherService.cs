using PicView.Core.Thumbnailing;
using System.Collections.Concurrent;
using PicView.Core.DebugTools;
using PicView.Core.FileHandling;
using PicView.Core.Models;
using PicView.Core.Navigation.Interfaces;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Core.Navigation;

/// <summary>
/// Watches the folders the tabs browse, and lets every tab watching a folder follow what happens to its files.
/// </summary>
/// <param name="fileRenamed">
/// Gets the old and new path of a rename to an image before any tab follows it. A tab that shows the renamed file records
/// it, which would count as a new view if the histories did not know the new name yet. It also gets a rename to an
/// archive from a path that is not an image either, since the histories list an archive by its own path.
/// </param>
/// <param name="folderRenamed">
/// The same for a renamed folder, with its old and new path: the watched folder, or one of its subfolders. A rename from
/// a path that is not an image to another one goes here too, since that may be a folder.
/// </param>
public class FileWatcherService(
    SharedImageCache cache,
    Thumbnails? thumbnails = null,
    IFolderEvents? folderEvents = null,
    Action<string, string>? fileRenamed = null,
    Action<string, string>? folderRenamed = null)
    : IFileWatcherService, IDisposable
{
    private readonly IFolderEvents _folderEvents = folderEvents ?? new FileSystemFolderEvents();
    private readonly SharedImageCache _cache = cache ?? throw new ArgumentNullException(nameof(cache));
    private readonly Lock _lock = new();

    // Maps Directory Path -> (Watch, Subscribers)
    private readonly
        ConcurrentDictionary<string, (IFolderWatch Watch, IDisposable Subscription,
            List<WeakReference<TabViewModel>> Subscribers)> _watchers = new(FilePaths.Comparer);

    public void Watch(TabViewModel tab, string? directory = null)
    {
        if (tab?.ImageIterator is null)
        {
            return;
        }

        if (tab.Model is null)
        {
            return;
        }
        
        if (string.IsNullOrEmpty(directory))
        {
            var fileInfo = tab.Model?.FileInfo;
            if (fileInfo is null || string.IsNullOrEmpty(fileInfo.DirectoryName))
            {
                return;
            }

            directory = fileInfo.DirectoryName;
        }

        // The tab's Archive Openings list each page of an extraction folder as it is written (ADR-0013)
        if (tab.Archives.IsExtractionFolder(directory))
        {
            return;
        }

        lock (_lock)
        {
            // If we are already watching this directory, just add the subscriber
            if (_watchers.TryGetValue(directory, out var entry))
            {
                // Remove dead references first
                entry.Subscribers.RemoveAll(wr => !wr.TryGetTarget(out _));

                // Add if not exists
                if (!entry.Subscribers.Exists(wr => wr.TryGetTarget(out var t) && ReferenceEquals(t, tab)))
                {
                    entry.Subscribers.Add(new WeakReference<TabViewModel>(tab));
                }

                return;
            }

            if (TryStartWatch(directory) is var (watch, subscription))
            {
                _watchers[directory] = (watch, subscription, [new WeakReference<TabViewModel>(tab)]);
            }
        }
    }

    /// <inheritdoc />
    public bool IsWatching(TabViewModel tab, string directory)
    {
        if (FileSorting.DirectoryOrders.KeyOf(directory) is not { } key)
        {
            return false;
        }

        lock (_lock)
        {
            return _watchers.TryGetValue(key, out var entry) &&
                   entry.Subscribers.Exists(wr => wr.TryGetTarget(out var watching) && ReferenceEquals(watching, tab));
        }
    }

    /// <summary>
    /// Starts every folder watch again with the current Include Subdirectories setting, keeping the tabs watching it.
    /// </summary>
    public void RestartWatches()
    {
        lock (_lock)
        {
            foreach (var directory in _watchers.Keys.ToArray())
            {
                var (watch, subscription, subscribers) = _watchers[directory];
                subscription.Dispose();
                watch.Dispose();

                if (TryStartWatch(directory) is var (newWatch, newSubscription))
                {
                    _watchers[directory] = (newWatch, newSubscription, subscribers);
                }
                else
                {
                    _watchers.TryRemove(directory, out _);
                }
            }
        }
    }

    // Null when the system gives no watch, as Linux does once the user's programs have used up theirs. The tabs browse
    // the folder all the same, and only miss what happens in it
    private (IFolderWatch Watch, IDisposable Subscription)? TryStartWatch(string directory)
    {
        try
        {
            return StartWatch(directory);
        }
        catch (IOException exception)
        {
            DebugHelper.LogDebug(nameof(FileWatcherService), nameof(TryStartWatch), exception);
            return null;
        }
    }

    private (IFolderWatch Watch, IDisposable Subscription) StartWatch(string directory)
    {
        var watch = _folderEvents.Watch(directory, Settings.Sorting.IncludeSubDirectories);

        // The file events of a folder share one queue, and AwaitOperation.Sequential handles them one at a time in the
        // order they came. A file converted to another format is created and then its original deleted: handled
        // side by side, each would change the files list and the gallery by indices the other one has made stale.

        // Each event goes to every tab watching the folder when it arrives, not only the tab that started the watch
        var fileSub = Observable.Merge(
                watch.Created.Select(static e => (Kind: FolderChangeKind.Created, e.FullPath, OldFullPath: (string?)null)),
                watch.Deleted.Select(static e => (Kind: FolderChangeKind.Deleted, e.FullPath, OldFullPath: (string?)null)),
                watch.Renamed.Select(static e => (Kind: FolderChangeKind.Renamed, e.FullPath, OldFullPath: (string?)e.OldFullPath)),
                watch.Changed.Select(static e => (Kind: FolderChangeKind.Changed, e.FullPath, OldFullPath: (string?)null)))
            .SubscribeAwait((Self: this, Directory: directory), static async (e, state, ct) =>
                    await state.Self.HandleAsync(state.Directory, e.Kind, e.FullPath, e.OldFullPath, ct)
                        .ConfigureAwait(false),
                DebugHelper.LogError<(FileWatcherService Self, string Directory)>(
                    nameof(FileWatcherService), nameof(HandleAsync)));

        var folderGoneSub = watch.Gone.SubscribeAwait((Self: this, Directory: directory), static async (_, state, _) =>
                await state.Self.FolderGoneAsync(state.Directory).ConfigureAwait(false),
            DebugHelper.LogError<(FileWatcherService Self, string Directory)>(
                nameof(FileWatcherService), nameof(FolderGoneAsync)));

        var folderMovedSub = watch.Moved.SubscribeAwait((Self: this, Directory: directory),
            static async (newDirectory, state, _) =>
                await state.Self.FolderRenamedAsync(state.Directory, newDirectory).ConfigureAwait(false),
            DebugHelper.LogError<(FileWatcherService Self, string Directory)>(
                nameof(FileWatcherService), nameof(FolderRenamedAsync)));

        return (watch, Disposable.Combine(fileSub, folderGoneSub, folderMovedSub));
    }

    /// <summary>
    /// Watches <paramref name="directory"/> under its new name, as its watch still reports the old paths, and lets
    /// every tab watching it follow its files there.
    /// </summary>
    private async ValueTask FolderRenamedAsync(string directory, string newDirectory)
    {
        lock (_lock)
        {
            if (!_watchers.TryRemove(directory, out var entry))
            {
                return;
            }

            entry.Subscription.Dispose();
            entry.Watch.Dispose();
            try
            {
                var (watch, subscription) = StartWatch(newDirectory);
                _watchers[newDirectory] = (watch, subscription, entry.Subscribers);
            }
            catch (Exception exception)
            {
                // Renamed again or gone already; the tabs keep their files until they browse elsewhere
                DebugHelper.LogDebug(nameof(FileWatcherService), nameof(FolderRenamedAsync), exception);
                return;
            }
        }

        // Before any tab follows, as for a file. Outside the lock, so renaming in every history holds up no Watch or Unwatch
        folderRenamed?.Invoke(directory, newDirectory);

        var change = new FolderChange(FolderChangeKind.FolderRenamed, new FileInfo(newDirectory), directory,
            new FileDetailsSource(new FileInfo(newDirectory), waitUntilReady: false));
        foreach (var tab in SubscribersOf(newDirectory))
        {
            try
            {
                // Not with the old watch's token, which stopping that watch cancelled
                await tab.OnFolderChangedAsync(change).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                DebugHelper.LogDebug(nameof(FileWatcherService), nameof(FolderRenamedAsync), exception);
            }
        }
    }

    /// <summary>
    /// Makes every tab still watching <paramref name="directory"/> fresh, now that the folder is gone.
    /// </summary>
    private async ValueTask FolderGoneAsync(string directory)
    {
        foreach (var tab in SubscribersOf(directory))
        {
            try
            {
                await tab.BecomeFreshAsync().ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                DebugHelper.LogDebug(nameof(FileWatcherService), nameof(FolderGoneAsync), exception);
            }
        }
    }

    private TabViewModel[] SubscribersOf(string directory)
    {
        lock (_lock)
        {
            if (!_watchers.TryGetValue(directory, out var entry))
            {
                return [];
            }
            return entry.Subscribers
                .Select(static reference => reference.TryGetTarget(out var tab) ? tab : null)
                .OfType<TabViewModel>()
                .ToArray();
        }
    }

    /// <summary>
    /// Handles one file event: forgets the file's stale image and thumbnail, hands a rename to the histories, then lets
    /// each tab still watching <paramref name="directory"/> follow it, one tab at a time, so a failure in one tab does not
    /// keep it from the others. The file's details are read at most once, for whichever tabs need them.
    /// </summary>
    private async ValueTask HandleAsync(string directory, FolderChangeKind kind, string fullPath, string? oldFullPath,
        CancellationToken ct)
    {
        if (!fullPath.IsSupported())
        {
            // A deleted or renamed path that is not an image may be a subfolder, whose files go with it
            switch (kind)
            {
                case FolderChangeKind.Deleted:
                    kind = FolderChangeKind.SubfolderDeleted;
                    break;
                case FolderChangeKind.Renamed when oldFullPath is not null && !oldFullPath.IsSupported():
                    kind = FolderChangeKind.FolderRenamed;
                    break;
                default:
                    return;
            }
        }

        var stalePath = kind is FolderChangeKind.Renamed ? oldFullPath ?? fullPath : fullPath;
        // The image first, so a thumbnail made after the thumbnail is forgotten does not scale the old image down
        _cache.Invalidate(stalePath);
        thumbnails?.Forget(stalePath);

        // A rename reaches every history before any tab follows it. The tab that shows the file records it under its new
        // name, which a history that doesn't know the name yet takes for a new view, dropping its entries after the cursor
        if (oldFullPath is { } oldPath)
        {
            switch (kind)
            {
                case FolderChangeKind.Renamed:
                    fileRenamed?.Invoke(oldPath, fullPath);
                    break;
                case FolderChangeKind.FolderRenamed:
                    // A path that is not an image is a folder, or an archive, which the histories list by its own path.
                    // Each call finds only its own: the exact path, or the paths under a folder. So both go, the file
                    // rename only to an archive: a program that saves through ReplaceFile first renames the original
                    // aside, as a.zip to a.zip~RF….TMP, and then deletes it under that name
                    if (fullPath.IsArchive())
                    {
                        fileRenamed?.Invoke(oldPath, fullPath);
                    }
                    folderRenamed?.Invoke(oldPath, fullPath);
                    break;
            }
        }

        var file = new FileInfo(fullPath);
        var change = new FolderChange(kind, file, oldFullPath,
            new FileDetailsSource(file, waitUntilReady: kind is not FolderChangeKind.Deleted));

        foreach (var tab in SubscribersOf(directory))
        {
            try
            {
                await tab.OnFolderChangedAsync(change, ct).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                DebugHelper.LogDebug(nameof(FileWatcherService), kind.ToString(), exception);
            }
        }
    }

    public void Unwatch(TabViewModel tab)
    {
        lock (_lock)
        {
            // iterate all watchers to find the tab
            var keysToRemove = new List<string>();

            foreach (var kvp in _watchers)
            {
                var (watch, subscription, subscribers) = kvp.Value;

                // Remove the tab
                subscribers.RemoveAll(wr => !wr.TryGetTarget(out var t) || ReferenceEquals(t, tab));

                if (subscribers.Count != 0)
                {
                    continue;
                }

                // Dispose the R3 subscription and the folder watch
                subscription.Dispose();
                watch.Dispose();
                keysToRemove.Add(kvp.Key);
            }

            foreach (var key in keysToRemove)
            {
                _watchers.TryRemove(key, out _);
            }
        }
    }

    #region IDispose

    public void Dispose()
    {
        lock (_lock)
        {
            foreach (var (_, (watch, subscription, _)) in _watchers)
            {
                subscription.Dispose();
                watch.Dispose();
            }

            _watchers.Clear();
        }

        GC.SuppressFinalize(this);
    }

    #endregion
}