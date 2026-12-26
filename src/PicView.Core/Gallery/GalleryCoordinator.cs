using PicView.Core.DebugTools;
using PicView.Core.MotionPhoto;
using PicView.Core.Navigation;
using PicView.Core.Thumbnailing;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Core.Gallery;

/// <summary>
/// Keeps a tab's Gallery Items following its file list (ADR-0010): it hears every change to the list from the tab's
/// iterator, and loads the items the first time the gallery is shown. A loading gallery edits its items like a loaded
/// one, and a load that has not added its items yet starts again. Nothing outside it starts, restarts, sorts or
/// clears a load.
/// </summary>
public class GalleryCoordinator : IDisposable
{
    /// <summary>
    /// How many files on each side of the current image a load reads before it adds the items.
    /// </summary>
    private const int NeighborsEachSide = 20;

    /// <summary>
    /// How many files a load reads in each batch after that.
    /// </summary>
    private const int BatchSize = 20;

    private readonly TabViewModel _tab;
    private readonly Thumbnails _thumbnails;
    private readonly IDisposable _shownSubscription;

    private readonly Lock _queueLock = new();

    /// <summary>
    /// Every change to the items, the loading state and <see cref="_files"/> runs here, one at a time and in the order
    /// it came. Only a load waits for it, off the UI thread: the gallery view copies each change to the UI thread
    /// synchronously, so a caller on the UI thread that waited here could wait on itself.
    /// </summary>
    private Task _queue = Task.CompletedTask;

    /// <summary>
    /// The file list the items follow. It outlives the tab's iterator, which a Single Image disposes.
    /// </summary>
    private IReadOnlyList<FileInfo> _files = [];

    private CancellationTokenSource? _cts;
    private bool _isShown;

    /// <summary>
    /// The thumbnail height the items were made for, at their load. Changed only on the queue.
    /// </summary>
    private uint _heldHeight;

    private readonly IDisposable _windowSubscription;

    /// <summary>
    /// Whether the file list is at or over <see cref="Config.Gallery.HideGalleryAtFileCount"/>. The gallery is hidden
    /// then and, unlike for crop and a Single Image, has no items: there is nothing to show (ADR-0011).
    /// </summary>
    private bool _isOverLimit;

    public GalleryCoordinator(TabViewModel tab, Thumbnails thumbnails)
    {
        _tab = tab;
        _thumbnails = thumbnails;
        _shownSubscription = tab.Gallery.Switcher.Mode
            .Select(mode => mode is not GalleryMode.Closed)
            .DistinctUntilChanged()
            .Subscribe(OnShownChanged, DebugHelper.LogError(nameof(GalleryCoordinator), nameof(OnShownChanged)));
        // Only entering another window asks again: a size changed in the same window keeps the items, as before.
        // Queued, so it runs after the gallery took the new window's look, which it does as the window is published
        _windowSubscription = tab.CurrentWindowSettings
            .Skip(1)
            .Subscribe(OnWindowEntered,
                DebugHelper.LogError(nameof(GalleryCoordinator), nameof(OnWindowEntered)));
    }

    /// <summary>
    /// Reads the details of one file. Tests replace it to record and pause the reads.
    /// </summary>
    internal Func<FileInfo, GalleryFileDetails?> ReadDetails { get; set; } = GalleryFileDetails.Read;

    private GalleryViewModel Gallery => _tab.Gallery;

    #region Following the file list

    // Changes made while a load builds its items, applied once they are in, so the load need not start again for each
    private readonly List<FileListChange> _pendingEdits = [];

    /// <summary>
    /// Applies one change to the tab's file list. The iterator calls this while it holds its list, so the changes queue
    /// in the order they were made and the items follow the list: a loading gallery edits its items like a loaded one,
    /// and a load that has not added its items yet applies the change once they are in, rather than starting again:
    /// an archive's pages are inserted one by one as they are extracted.
    /// </summary>
    internal void FilesChanged(FileListChange change)
    {
        // Published now, on the iterator's thread, so the gallery hides as the list arrives rather than after the
        // queue; the tab's position reaches the UI the same way
        var overLimit = IsOverLimit(change.Files.Count);
        Gallery.Switcher.SetOverLimit(overLimit);
        _ = Enqueue(() =>
        {
            var wasOverLimit = _isOverLimit;
            _isOverLimit = overLimit;
            if (change.Kind is FileListChangeKind.Listed)
            {
                Listed(change.Files, change.Index);
                return;
            }

            _files = change.Files;
            if (overLimit)
            {
                // Crossing the limit, as an archive's pages are inserted, drops the items; already over, there are none
                Drop();
                return;
            }

            if (wasOverLimit)
            {
                // Back under the limit, as a file is deleted: the gallery shows again and loads
                LoadIfShown(_tab.NavigationIndex.CurrentValue);
                return;
            }

            switch (Gallery.LoadingState)
            {
                case GalleryLoadingState.Starting:
                    _pendingEdits.Add(change);
                    break;
                case GalleryLoadingState.Loading:
                case GalleryLoadingState.Loaded:
                    Edit(change);
                    break;
            }
        });
    }

    /// <summary>
    /// Whether a list of <paramref name="count"/> files is at or over the file limit; a limit of 0 or less is none.
    /// </summary>
    private static bool IsOverLimit(int count)
    {
        var limit = Settings.Gallery.HideGalleryAtFileCount;
        return limit > 0 && count >= limit;
    }

    /// <summary>
    /// Runs <paramref name="work"/> on the queue, off the caller's thread, once the changes made so far are applied and
    /// before the next one: for a view that starts following a gallery that has items already.
    /// </summary>
    public void RunBetweenChanges(Action work) => _ = Enqueue(work);

    /// <summary>
    /// Completes once the changes queued so far are applied. For tests.
    /// </summary>
    internal Task Idle
    {
        get
        {
            lock (_queueLock)
            {
                return _queue;
            }
        }
    }

    private Task<bool> Enqueue(Action work) => Enqueue(() =>
    {
        work();
        return true;
    });

    /// <summary>
    /// Runs <paramref name="work"/> on the queue. Awaiting the task never throws: a failure is logged, and the result
    /// is the default.
    /// </summary>
    private Task<T?> Enqueue<T>(Func<T> work)
    {
        lock (_queueLock)
        {
            var task = _queue.ContinueWith<T?>(_ =>
            {
                try
                {
                    return work();
                }
                catch (Exception e)
                {
                    DebugHelper.LogDebug(nameof(GalleryCoordinator), nameof(Enqueue), e);
                    return default;
                }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            _queue = task;
            return task;
        }
    }

    private void Listed(IReadOnlyList<FileInfo> files, int currentIndex)
    {
        if (files.Count is 0)
        {
            // A new iterator starts empty before it lists its files, as after a Single Image. A tab never browses an
            // empty list: when its last file is deleted, the removal empties the items
            return;
        }

        var previous = _files;
        _files = files;
        if (_isOverLimit)
        {
            Drop();
            return;
        }

        if (SameOrder(previous, files))
        {
            LoadIfShown(currentIndex);
            return;
        }

        var hasItems = Gallery.LoadingState is GalleryLoadingState.Loading or GalleryLoadingState.Loaded;
        if (hasItems && SameFiles(previous, files))
        {
            // Sorted again: the items keep their thumbnails, and a load carries on reading their sizes
            SortItems(files);
            return;
        }

        Drop();
        LoadIfShown(currentIndex);
    }

    private void Edit(FileListChange change)
    {
        var items = Gallery.GalleryItems;
        switch (change.Kind)
        {
            case FileListChangeKind.Inserted when change.Index >= 0 && change.Index <= items.Count:
                var inserted = CreateItem(change.File!, null);
                items.Insert(change.Index, inserted);
                FillDetails(inserted, change.File!, change.Details);
                break;
            case FileListChangeKind.Removed when change.Index >= 0 && change.Index < items.Count:
                items.RemoveAt(change.Index);
                break;
            case FileListChangeKind.Replaced:
                Replace(change.Index, change.File!, change.Details);
                break;
            case FileListChangeKind.Relocated when change.Index >= 0 && change.Index < items.Count:
                Relocate(change.Index, change.File!);
                break;
        }
    }

    /// <summary>
    /// Builds the item at <paramref name="index"/> again, for a file whose contents changed, so its thumbnail loads
    /// again when it is shown.
    /// </summary>
    private void Replace(int index, FileInfo file, FileDetailsSource? details)
    {
        var items = Gallery.GalleryItems;
        if (index < 0 || index >= items.Count)
        {
            return;
        }

        var item = CreateItem(file, null);
        items[index] = item;
        FillDetails(item, file, details);
    }

    /// <summary>
    /// Points the item at <paramref name="index"/> to <paramref name="file"/>, the same file in a renamed folder. It
    /// keeps its image's size and its thumbnail, as the file itself did not change.
    /// </summary>
    private void Relocate(int index, FileInfo file)
    {
        var old = Gallery.GalleryItems[index];
        var item = CreateItem(file, old.Details);
        item.Image.Value = old.Image.Value;
        if (old.IsMotionPhotoChecked)
        {
            item.IsMotionPhoto.Value = old.IsMotionPhoto.Value;
            item.IsMotionPhotoChecked = true;
        }

        item.TileHeightShown = old.TileHeightShown;
        _thumbnails.Relocate(_tab.Id, old.FileInfo!.FullName, file.FullName);
        // A tile-sized bitmap must never be kept in the tab's store as a small thumbnail
        if (old.TileHeightShown is 0 && old.Image.Value is { } thumbnail)
        {
            _thumbnails.Keep(_tab.Id, file.FullName, thumbnail, old.ThumbnailHeight);
        }
        Gallery.GalleryItems[index] = item;
    }

    /// <summary>
    /// Reads the details of a changed file, off the caller's thread, and writes them onto its item. The item is in
    /// place already, so the items keep matching the list. A file that cannot be read counts as read and stays square.
    /// </summary>
    private void FillDetails(GalleryItemViewModel item, FileInfo file, FileDetailsSource? source)
    {
        _ = Task.Run(async () =>
        {
            var details = source is null
                ? ReadDetails(file)
                : await source.GetAsync().ConfigureAwait(false);
            _ = Enqueue(() =>
            {
                item.SetDetails(details ?? GalleryFileDetails.Unreadable);
                Gallery.RaiseSizesChanged();
            });
        }, _cts.Token);
    }

    private void SortItems(IReadOnlyList<FileInfo> files)
    {
        var order = new Dictionary<string, int>(files.Count, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < files.Count; i++)
        {
            order.TryAdd(files[i].FullName, i);
        }

        Gallery.GalleryItems.Sort(Comparer<GalleryItemViewModel>.Create((x, y) =>
            Position(x).CompareTo(Position(y))));
        return;

        int Position(GalleryItemViewModel item) =>
            item.FileInfo is { } file && order.TryGetValue(file.FullName, out var index) ? index : int.MaxValue;
    }

    private static bool SameOrder(IReadOnlyList<FileInfo> a, IReadOnlyList<FileInfo> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            if (!string.Equals(a[i].FullName, b[i].FullName, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        return true;
    }

    private static bool SameFiles(IReadOnlyList<FileInfo> a, IReadOnlyList<FileInfo> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        var paths = new HashSet<string>(a.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var file in a)
        {
            paths.Add(file.FullName);
        }
        foreach (var file in b)
        {
            if (!paths.Contains(file.FullName))
            {
                return false;
            }
        }
        return paths.Count == b.Count;
    }

    #endregion

    #region Loading

    /// <summary>
    /// For a tab that entered another window: when that window's look needs taller thumbnails than the items were
    /// made for, the items are made again at the new height, once, so the thumbnails are asked for again rather than
    /// shown stretched. Items that need no taller thumbnail are kept (ADR-0010).
    /// </summary>
    private void AskAgainIfTaller()
    {
        if (Gallery.LoadingState is GalleryLoadingState.NotLoaded || ThumbnailHeight() <= _heldHeight)
        {
            // Without items, the next load asks at the new height anyway
            return;
        }

        Drop();
        LoadIfShown(_tab.NavigationIndex.CurrentValue);
    }

    private void OnWindowEntered(WindowSettings? settings) => _ = Enqueue(AskAgainIfTaller);

    private void OnShownChanged(bool isShown) => _ = Enqueue(() =>
    {
        _isShown = isShown;
        LoadIfShown(_tab.NavigationIndex.CurrentValue);
    });

    /// <summary>
    /// Starts a load when the gallery is shown, under the file limit, and has files but no items yet.
    /// </summary>
    private void LoadIfShown(int currentIndex)
    {
        if (_isShown && !_isOverLimit && Gallery.LoadingState is GalleryLoadingState.NotLoaded && _files.Count > 0)
        {
            StartLoad(currentIndex);
        }
    }

    /// <summary>
    /// Forgets the items and their thumbnails, for a list they no longer match.
    /// </summary>
    private void Drop()
    {
        Cancel();
        _pendingEdits.Clear();
        Gallery.LoadingState = GalleryLoadingState.NotLoaded;
        if (Gallery.GalleryItems.Count > 0)
        {
            Gallery.GalleryItems.Clear();
        }
        _thumbnails.Release(_tab.Id);
    }

    /// <summary>
    /// Loads the items of <see cref="_files"/> again from the start, off the caller's thread.
    /// </summary>
    /// <param name="currentIndex">The index of the current image, which the load reads the sizes around first.</param>
    private void StartLoad(int currentIndex)
    {
        Cancel();
        _pendingEdits.Clear();
        if (Gallery.GalleryItems.Count > 0)
        {
            Gallery.GalleryItems.Clear();
        }

        var cts = new CancellationTokenSource();
        _cts = cts;
        Gallery.LoadingState = GalleryLoadingState.Starting;
        var files = _files;
        // Taken now, as a restart can dispose the source before the thread pool runs the load
        var ct = cts.Token;
        var height = ThumbnailHeight();
        _heldHeight = height;
        _ = Task.Run(() => LoadAsync(files, currentIndex, height, ct), ct);
    }

    /// <summary>
    /// Makes an item for every file and adds them all at once, then reads the files' details onto them: first those
    /// around the current image, before the items are shared, then the rest in batches, nearest the current image
    /// first.
    /// </summary>
    private async Task LoadAsync(IReadOnlyList<FileInfo> files, int currentIndex, uint maxHeight, CancellationToken ct)
    {
        try
        {
            var parallelOptions = new ParallelOptions
            {
                CancellationToken = ct,
                MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1)
            };

            // The array keeps the items in the files' order
            var items = new GalleryItemViewModel[files.Count];
            Parallel.For(0, items.Length, parallelOptions, i =>
            {
                items[i] = CreateItem(files[i], null, maxHeight);
            });

            // The current image and the surrounding files come first. Nothing else sees these items yet, so their
            // details need no queue. Files are read one at a time: ImageMagick serializes its reads, so reading in
            // parallel only queues them behind each other
            var center = Math.Clamp(currentIndex, 0, Math.Max(0, files.Count - 1));
            var start = Math.Max(0, center - NeighborsEachSide);
            var end = Math.Min(files.Count, center + NeighborsEachSide + 1);
            for (var i = start; i < end; i++)
            {
                ct.ThrowIfCancellationRequested();
                items[i].SetDetails(ReadDetails(files[i]) ?? GalleryFileDetails.Unreadable);
            }

            // Cancellation happens on the queue too, so a change that started the load again owns the items
            await Enqueue(() =>
            {
                if (ct.IsCancellationRequested)
                {
                    return;
                }

                Gallery.GalleryItems.AddRange(items);
                Gallery.LoadingState = GalleryLoadingState.Loading;
                // The changes made while the items were built, in their order, so the items follow the list
                foreach (var change in _pendingEdits)
                {
                    Edit(change);
                }
                _pendingEdits.Clear();
            }).ConfigureAwait(false);

            while (true)
            {
                ct.ThrowIfCancellationRequested();

                // Chosen on the queue, from the items as they are then, so navigation and edits steer the next batch
                var batch = await Enqueue(() => NextUnread(BatchSize)).ConfigureAwait(false);
                if (batch is null)
                {
                    // Choosing the batch threw, and the queue logged it. The items still waiting stay square, and
                    // the state stays Loading
                    return;
                }

                if (batch.Length is 0)
                {
                    break;
                }

                // Read the batch's details one at a time; the array keeps them in the batch's order
                var details = new GalleryFileDetails[batch.Length];
                for (var i = 0; i < batch.Length; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    details[i] = ReadDetails(batch[i].FileInfo!) ?? GalleryFileDetails.Unreadable;
                }

                await Enqueue(() =>
                {
                    if (ct.IsCancellationRequested)
                    {
                        return;
                    }

                    for (var i = 0; i < batch.Length; i++)
                    {
                        // A changed file's details come from FillDetails, which reads the file once it is ready, so
                        // its write wins in either order. Only an item still without details takes this batch's read
                        if (batch[i].Details is null)
                        {
                            batch[i].SetDetails(details[i]);
                        }
                    }
                    Gallery.RaiseSizesChanged();
                }).ConfigureAwait(false);
            }

            await Enqueue(() =>
            {
                if (!ct.IsCancellationRequested)
                {
                    Gallery.LoadingState = GalleryLoadingState.Loaded;
                }
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Whatever canceled the load set the items and the state
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(GalleryCoordinator), nameof(LoadAsync), e);
        }
    }

    /// <summary>
    /// The next <paramref name="count"/> items whose details are not read yet, nearest the current image first. It
    /// walks outward from the current image, one item after it and then one before it, until it has enough or has
    /// passed both ends of the list, so near an end the other side makes up the difference.
    /// </summary>
    private GalleryItemViewModel[] NextUnread(int count)
    {
        // Only the queue changes the items, and this runs on it, so the count holds while it walks
        var items = Gallery.GalleryItems;
        var total = items.Count;
        if (total is 0)
        {
            return [];
        }

        var center = Math.Clamp(_tab.NavigationIndex.CurrentValue, 0, total - 1);
        var batch = new List<GalleryItemViewModel>(count);
        for (var distance = 0; batch.Count < count; distance++)
        {
            var after = center + distance;
            var before = center - distance;
            if (after >= total && before < 0)
            {
                break;
            }

            if (after < total && items[after] is { Details: null } unreadAfter)
            {
                batch.Add(unreadAfter);
            }
            if (distance > 0 && before >= 0 && batch.Count < count && items[before] is { Details: null } unreadBefore)
            {
                batch.Add(unreadBefore);
            }
        }
        return [.. batch];
    }

    private void Cancel()
    {
        if (_cts is null)
        {
            return;
        }

        _cts.Cancel();
        _cts.Dispose();
        _cts = null;
    }

    private GalleryItemViewModel CreateItem(FileInfo file, GalleryFileDetails? details) =>
        CreateItem(file, details, ThumbnailHeight());

    /// <summary>
    /// The one way to make a gallery item: its file's details now, and its thumbnail when the item is shown.
    /// </summary>
    private GalleryItemViewModel CreateItem(FileInfo file, GalleryFileDetails? details, double maxHeight)
    {
        var item = new GalleryItemViewModel { FileInfo = file, Coordinator = this, ThumbnailHeight = (uint)maxHeight };
        // The size text comes with the details, so an item whose details aren't read yet shows no size rather than 0 x 0
        if (details is not null)
        {
            item.SetDetails(details);
        }

        return item;
    }

    /// <summary>
    /// Loads <paramref name="item"/>'s thumbnail when the item is shown, which the tab then keeps. The motion photo
    /// badge is detected along with it, once, while the badges are shown and the item is still in view.
    /// </summary>
    /// <param name="cancellationToken">Cancelled when the item scrolls out of view.</param>
    /// <returns>The thumbnail, or null when the file gives none or the request was cancelled.</returns>
    internal async ValueTask<object?> LoadThumbnailAsync(GalleryItemViewModel item, CancellationToken cancellationToken)
    {
        // Items that scroll out of view cancel while they wait for their turn, so the decoding goes to what is visible
        var request = _thumbnails.GetAsync(item.FileInfo!, item.ThumbnailHeight, _tab.Id, cancellationToken);
        if (request.IsCompleted)
        {
            // A kept thumbnail, which comes back at once, on the caller's thread: an item never checked, such as one
            // that scrolled out before its check, is checked off it
            var kept = await request.ConfigureAwait(false);
            DetectMotionPhotoInBackground(item, cancellationToken);
            return kept;
        }

        var thumbnail = await request.ConfigureAwait(false);

        // Off the UI thread now
        DetectMotionPhoto(item, cancellationToken);
        return thumbnail;
    }

    /// <summary>
    /// Whether <paramref name="item"/>'s motion photo badge is still to be detected: the badges are shown, the item is
    /// in view and it was not checked before. Detection reads the file again up to three times, so it is skipped
    /// otherwise.
    /// </summary>
    private static bool ShouldDetectMotionPhoto(GalleryItemViewModel item, CancellationToken cancellationToken) =>
        Settings.Gallery.ShowMotionPhotoBadges && !cancellationToken.IsCancellationRequested &&
        !item.IsMotionPhotoChecked;

    /// <summary>
    /// Detects <paramref name="item"/>'s motion photo badge off the caller's thread, if it is still to be detected, for
    /// an item that is shown without loading its thumbnail: one that shows a kept thumbnail, or one already shown
    /// when the badges are turned on.
    /// </summary>
    /// <param name="cancellationToken">Cancelled when the item scrolls out of view.</param>
    internal static void DetectMotionPhotoInBackground(GalleryItemViewModel item, CancellationToken cancellationToken)
    {
        if (ShouldDetectMotionPhoto(item, cancellationToken))
        {
            _ = Task.Run(() => DetectMotionPhoto(item, cancellationToken), CancellationToken.None);
        }
    }

    // Off the UI thread
    private static void DetectMotionPhoto(GalleryItemViewModel item, CancellationToken cancellationToken)
    {
        if (!ShouldDetectMotionPhoto(item, cancellationToken))
        {
            return;
        }

        item.IsMotionPhoto.Value = MotionPhotoDetector.TryDetect(
            item.FileInfo!, xmpPacket: null, fastMode: true) is not null;
        item.IsMotionPhotoChecked = true;
    }

    /// <summary>
    /// The thumbnail kept for <paramref name="item"/>'s file, a Tile Thumbnail before a small one.
    /// </summary>
    internal bool TryGetKeptThumbnail(GalleryItemViewModel item, out object? thumbnail, out uint tileHeight) =>
        _thumbnails.TryGetKept(item.FileInfo!, out thumbnail, out tileHeight);

    /// <summary>
    /// Loads <paramref name="item"/>'s Tile Thumbnail made at <paramref name="height"/>.
    /// </summary>
    /// <returns>The thumbnail, or null when the file gives none or the request was cancelled.</returns>
    internal ValueTask<object?> LoadTileThumbnailAsync(GalleryItemViewModel item, uint height,
        CancellationToken cancellationToken) =>
        _thumbnails.GetTileAsync(item.FileInfo!, height, cancellationToken);

    // The height of the look of the window the tab is in
    private uint ThumbnailHeight() => Gallery.Look.CurrentValue.ThumbnailHeight;

    #endregion

    public async ValueTask ToggleGalleryAndLoadItem(int index)
    {
        var gallery = Gallery;
        gallery.SelectedGalleryItemIndex.Value = -1;
        if (gallery.IsGalleryExpanded.Value)
        {
            gallery.Switcher.ToggleExpanded();
        }

        await _tab.ImageIterator.SkipToIndexAsync(index, _tab.GetTabCancellation())
            .ConfigureAwait(false);
    }

    public void Dispose()
    {
        _shownSubscription.Dispose();
        _windowSubscription.Dispose();
        _ = Enqueue(Cancel);
        GC.SuppressFinalize(this);
    }
}
