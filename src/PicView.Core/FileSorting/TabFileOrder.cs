using PicView.Core.DebugTools;
using PicView.Core.FileHandling;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Navigation.Interfaces;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Core.FileSorting;

/// <summary>
/// A tab's share of the File Order: the Listed Directory it records, and its files kept in that directory's order. It
/// sorts them again in memory when the order changes, coalescing requests that come while it sorts, reads their dates
/// in a Date order and sorts again by them, and follows the Date rule when Follow System Sorting changes. Reached as
/// <see cref="TabViewModel.Order"/>, beside the tab's Load and its Archive Openings.
/// </summary>
public sealed class TabFileOrder : IDisposable
{
    private readonly TabViewModel _tab;

    internal TabFileOrder(TabViewModel tab) => _tab = tab;

    #region Listed Directory

    private readonly ReactiveProperty<string?> _listedDirectory = new(null);
    private readonly Lock _listedGate = new();

    /// <summary>
    /// The Listed Directory: the directory the tab's Load listed its files from, or the archive it opened, by the name
    /// <see cref="DirectoryOrders"/> keeps its File Order under. Null for a tab that lists nothing. Only the tab's
    /// Load and its folder changes set it, with the list.
    /// </summary>
    public ReadOnlyReactiveProperty<string?> ListedDirectory => _listedDirectory;

    /// <summary>
    /// Whether the files of the Listed Directory were listed with its subfolders' files, as Include Subdirectories
    /// was when the Load listed them.
    /// </summary>
    internal bool IsListedWithSubdirectories { get; private set; }

    /// <summary>
    /// Records the directory the tab's files were listed from, which the tab shares its File Order with every other
    /// tab that lists it. Null for a tab that lists nothing any more.
    /// </summary>
    /// <param name="carried">The order a directory no tab listed starts with, as a renamed folder keeps its own;
    /// the Default File Order otherwise.</param>
    /// <param name="withSubdirectories">Whether the files were listed with the subfolders' files; null keeps what
    /// the tab had, as a renamed folder is not listed again.</param>
    internal void Record(string? directory, FileOrder? carried = null, bool? withSubdirectories = null)
    {
        // One at a time: a superseded Load past its last check, the Load after it and a folder rename can each come
        // here, and what the tab is recorded under must be what it says it lists
        lock (_listedGate)
        {
            if (withSubdirectories is { } listedWith)
            {
                IsListedWithSubdirectories = listedWith;
            }

            var previous = _listedDirectory.CurrentValue;
            if (_tab.Services?.Orders is not { } orders)
            {
                _listedDirectory.Value = DirectoryOrders.KeyOf(directory);
                return;
            }

            // A tab closed while its Load listed lists nothing, so the directory is not kept for it
            if (directory is null || _tab.IsDisposed)
            {
                orders.Leave(_tab, previous);
                _listedDirectory.Value = null;
                return;
            }

            _listedDirectory.Value = orders.Enter(_tab, directory, previous, carried);
        }
    }

    /// <summary>
    /// The ordering the tab lists with now: the File Order of its Listed Directory (the Default File Order for a tab
    /// that lists nothing) with its platform's name comparison (ordinal for a tab without services).
    /// </summary>
    internal FileOrdering Ordering => OrderingFor(_listedDirectory.CurrentValue);

    /// <summary>
    /// The ordering a Load of the tab lists <paramref name="directory"/> with: that directory's File Order with the
    /// platform's name comparison and the dates read under the Date rule in effect, as every listing has it.
    /// </summary>
    internal FileOrdering OrderingFor(string? directory) =>
        _tab.Services?.DirectoryListing.OrderingFor(directory) ??
        // The record may not be loaded yet for a tab without services, which compares names ordinally and has no dates
        new FileOrdering(FileOrder.FromAppSettings(Settings), string.CompareOrdinal, null,
            DateRule.For(null).Fallback);

    #endregion

    #region Re-sort

    // One run at a time, which runs again while it was asked for again meanwhile
    private readonly Lock _resortGate = new();
    private Task _resorting = Task.CompletedTask;
    private bool _isResortRunning;
    private bool _isResortRequested;
    private bool _isReshuffleRequested;
    private bool _isPairCheckRequested;
    private bool _isRedateRequested;

    // Ends with the next request, so a run that shows a pair hears it while the pair decodes
    private TaskCompletionSource _askedAgain = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// The re-sort that runs now, or the last one, which ends once the tab's files are in its directory's File Order.
    /// Their dates may still be read after it, and sort them again; <see cref="Settled"/> waits for those too.
    /// </summary>
    internal Task Sorted
    {
        get
        {
            lock (_resortGate)
            {
                return _resorting;
            }
        }
    }

    /// <summary>
    /// Ends once the tab's files are in their directory's File Order, with their dates read in a Date order and any
    /// re-sort those dates asked for done: the order the tab keeps until something changes it again.
    /// </summary>
    internal Task Settled => SettleAsync();

    private async Task SettleAsync()
    {
        while (true)
        {
            var sorting = Sorted;
            var reading = Volatile.Read(ref _readingDates);
            await sorting.ConfigureAwait(false);
            await reading.ConfigureAwait(false);
            // A re-sort reads the dates of a new Date order, and a read sorts again by them, so wait until neither
            // started another
            if (ReferenceEquals(sorting, Sorted) && ReferenceEquals(reading, Volatile.Read(ref _readingDates)))
            {
                return;
            }
        }
    }

    /// <summary>
    /// Sorts the files the tab browses into its directory's File Order in memory, off the caller's thread, keeping the
    /// Shown File; with a pair shown, the pair at its new place is shown, without a Load. A tab without files changes
    /// nothing, as its next load lists in that order. A tab showing a Single Image sorts its files and shows nothing
    /// again. Asked again while a re-sort runs, that run sorts once more without waiting for a pair it shows to decode,
    /// so any number of changes meanwhile end in the latest order.
    /// </summary>
    /// <param name="reshuffle">Whether files already in a Random order are shuffled again.</param>
    /// <returns>The run, which ends once the files are in the order.</returns>
    internal Task ResortAsync(bool reshuffle = false) => Request(reshuffle, checksPair: false, redate: false);

    /// <param name="checksPair">Whether a shown pair that is not the one the list gives its shown file is shown again
    /// even when the files are in the order already, as after a load showed a pair it chose before a re-sort.</param>
    /// <param name="redate">Whether files in a Date order are sorted again though the order is the same, as their
    /// dates have been read since.</param>
    private Task Request(bool reshuffle, bool checksPair, bool redate)
    {
        lock (_resortGate)
        {
            _isResortRequested = true;
            _isReshuffleRequested |= reshuffle;
            _isPairCheckRequested |= checksPair;
            _isRedateRequested |= redate;
            _askedAgain.TrySetResult();
            if (!_isResortRunning)
            {
                _isResortRunning = true;
                _resorting = Task.Run(RunResortsAsync);
            }

            return _resorting;
        }
    }

    private async Task RunResortsAsync()
    {
        while (true)
        {
            bool reshuffle;
            bool checksPair;
            bool redate;
            lock (_resortGate)
            {
                if (!_isResortRequested || _tab.IsDisposed)
                {
                    _isResortRunning = false;
                    _isResortRequested = false;
                    _isReshuffleRequested = false;
                    _isPairCheckRequested = false;
                    _isRedateRequested = false;
                    return;
                }

                _isResortRequested = false;
                reshuffle = _isReshuffleRequested;
                _isReshuffleRequested = false;
                checksPair = _isPairCheckRequested;
                _isPairCheckRequested = false;
                redate = _isRedateRequested;
                _isRedateRequested = false;
                _askedAgain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            try
            {
                await ResortOnceAsync(reshuffle, checksPair, redate).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                DebugHelper.LogDebug(nameof(TabFileOrder), nameof(ResortAsync), e);
            }
        }
    }

    private async ValueTask ResortOnceAsync(bool reshuffle, bool checksPair, bool redate)
    {
        if (_tab.IsDisposed || _tab.ImageIterator is not { Files.Count: > 0 } iterator)
        {
            return;
        }

        var ordering = Ordering;
        var isShuffledAgain = reshuffle && ordering.Order.By is SortFilesBy.Random;
        var isDatedAgain = redate && ordering.Order.By is SortFilesBy.Date;
        if (ordering.Order == iterator.Ordering.Order && !isShuffledAgain && !isDatedAgain)
        {
            // In the order already, though a load may have shown a pair it chose before a re-sort it did not see
            if (checksPair && _tab.SingleImageType is SingleImageType.None && _tab.PairSettings().ShowsPair &&
                !IsShowingPairAt(iterator))
            {
                await ShowPairAsync(iterator).ConfigureAwait(false);
            }

            return;
        }

        iterator.Resort(ordering, isDatedAgain);
        if (!isDatedAgain)
        {
            // Sorted by Date now, perhaps, with dates not read yet
            ReadDates();
        }

        // A tab closed meanwhile has released its images, and a Single Image is shown instead of the files, with the
        // gallery hidden, so neither shows the files again nor preloads them
        if (_tab.IsDisposed || _tab.SingleImageType is not SingleImageType.None)
        {
            return;
        }

        if (_tab.PairSettings().ShowsPair && !IsShowingPairAt(iterator))
        {
            await ShowPairAsync(iterator).ConfigureAwait(false);
            return;
        }

        // Its neighbors in the new order, as a relist preloads them
        var files = iterator.Files;
        var index = iterator.CurrentIndex;
        if (_tab.Services is { } services && index >= 0 && index < files.Count)
        {
            services.Cache.Preload(_tab.Id, files[index], false, _tab.GetTabCancellation().Token);
        }
    }

    // As turning Side-by-Side on: the shown file is iterated to again, which shows the pair that holds it. A re-sort
    // asked for meanwhile does not wait for the pair to decode: this pair still shows when it is there, unless that
    // re-sort gave the shown file another one
    private async Task ShowPairAsync(IImageIterator iterator)
    {
        var showing = iterator.ReloadAsync(clearCache: false).AsTask();
        if (await Task.WhenAny(showing, _askedAgain.Task).ConfigureAwait(false) == showing)
        {
            await showing.ConfigureAwait(false);
        }
    }

    // Whether the tab shows the pair at the iterator's position, as its list gives it (ADR-0024). The secondary index
    // is not asked, as Initialize does not set it
    private bool IsShowingPairAt(IImageIterator iterator)
    {
        var files = iterator.Files;
        // A step whose target is current but whose pair has not shown yet leaves the old pair on screen, which a
        // re-sort can leave a pair of the list though the position names the target
        if (_tab.Model?.FileInfo is not { } shown || SideBySidePair.IndexOf(files, shown) is not { } primary ||
            primary != iterator.CurrentIndex)
        {
            return false;
        }

        var (expected, partner) = SideBySidePair.PairAt(primary, files.Count, true, _tab.PairSettings().Looping);
        if (expected != primary)
        {
            return false;
        }

        var beside = _tab.SecondaryModel?.FileInfo;
        return partner is { } index
            ? beside is not null &&
              string.Equals(files[index].FullName, beside.FullName, FilePaths.Comparison)
            : beside is null;
    }

    /// <summary>
    /// Sorts the files again when a load listed them in an order their directory no longer has, as when it was sorted,
    /// or first listed by a tab while the Default File Order changed, while the load listed, and reads their dates in a
    /// Date order. Called by the tab's Load after it gives the iterator a list and records the Listed Directory.
    /// </summary>
    /// <param name="showedPair">Whether the load showed what it listed, so a pair it showed is checked against the
    /// list, which a re-sort may have changed after the load chose the pair.</param>
    internal void Follow(bool showedPair = false)
    {
        if (_tab.ImageIterator is not { Files.Count: > 0 } iterator)
        {
            return;
        }

        if (iterator.Ordering.Order != Ordering.Order || (showedPair && _tab.PairSettings().ShowsPair))
        {
            _ = Request(reshuffle: false, checksPair: showedPair, redate: false);
        }

        ReadDates();
    }

    #endregion

    #region Dates

    private Task _readingDates = Task.CompletedTask;

    /// <summary>
    /// Reads the dates of the files the tab browses, when they are in a Date order, in the background: the dates the
    /// file manager shows while following it (ADR-0051), else the EXIF dates taken (ADR-0052). Sorts them again when
    /// the dates read put them in another order than the file system's dates did. Dates read before, by this tab or
    /// another, are not read again, so then the files are only checked. An archive's pages are not read: their dates
    /// are their entries'.
    /// </summary>
    private void ReadDates()
    {
        if (_tab.IsDisposed || _tab.Services?.DirectoryListing.DatesInEffect is not { CanRead: true } dates ||
            _tab.ImageIterator is not { Files.Count: > 0 } iterator ||
            iterator.Ordering.Order.By is not SortFilesBy.Date ||
            iterator.Files[0].DirectoryName is not { } folder || _tab.Archives.IsExtractionFolder(folder))
        {
            return;
        }

        var files = iterator.Files;
        var token = _tab.NavigationToken;
        Volatile.Write(ref _readingDates, Task.Run(async () =>
        {
            try
            {
                await dates.ReadAsync(files, token).ConfigureAwait(false);
                if (_tab.IsDisposed || _tab.ImageIterator is not { } current)
                {
                    return;
                }

                // With the dates read, not the ordering the list was made with, which may know of none
                var ordering = Ordering;
                if (ordering.Order.By is SortFilesBy.Date && !ordering.IsSorted(current.Files))
                {
                    await Request(reshuffle: false, checksPair: false, redate: true).ConfigureAwait(false);
                }
            }
            catch (Exception e)
            {
                DebugHelper.LogDebug(nameof(TabFileOrder), nameof(ReadDates), e);
            }
        }, token));
    }

    private IDisposable? _ruleSubscription;

    /// <summary>
    /// Follows the Date rule (ADR-0052): when following the file manager or not changes, files in a Date order are
    /// sorted by the dates known under the other rule, and the rest are read. Once; the tab's settings start it.
    /// </summary>
    internal void FollowDateRule(GlobalSettingsViewModel settings)
    {
        if (_ruleSubscription is not null || _tab.IsDisposed)
        {
            return;
        }

        _ruleSubscription = settings.IsFollowingSystemSorting.Skip(1).SubscribeAwait(this, static async (_, self, _) =>
        {
            if (self._tab.ImageIterator is { Files.Count: > 0, Ordering.Order.By: SortFilesBy.Date })
            {
                await self.Request(reshuffle: false, checksPair: false, redate: true).ConfigureAwait(false);
                self.ReadDates();
            }
        }, DebugHelper.LogError<TabFileOrder>(nameof(TabFileOrder), nameof(FollowDateRule)));
    }

    #endregion

    /// <summary>
    /// Leaves the Listed Directory, so its File Order goes with its last tab, and stops following the Date rule.
    /// </summary>
    public void Dispose()
    {
        Record(null);
        _ruleSubscription?.Dispose();
    }
}
