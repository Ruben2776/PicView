using PicView.Core.FileSorting;
using PicView.Core.Navigation;

namespace PicView.Core.Navigation.Interfaces;

/// <summary>
/// Defines the contract for navigating a collection of files within a specific context (Tab).
/// </summary>
public interface IImageIterator : IDisposable
{
    public string? CurrentDirectory { get; }

    /// <summary>
    /// The files being iterated. The iterator is the only writer: change the list through <see cref="Initialize"/>,
    /// <see cref="Insert"/>, <see cref="InsertMissing"/>, <see cref="Remove"/>, <see cref="Replace"/>,
    /// <see cref="Move"/> and <see cref="Resort"/>, which keep <see cref="CurrentIndex"/> on the same file and tell the cache and the gallery.
    /// Each change publishes a new snapshot.
    /// </summary>
    IReadOnlyList<FileInfo> Files { get; }

    /// <summary>
    /// Gets the current position in the file list. The iterator tells its tab this position and the count of its
    /// files whenever either changes, and the tab derives whether Next and Prev run from them (ADR-0017).
    /// </summary>
    int CurrentIndex { get; }
    
    int SecondaryCurrentIndex { get; }

    /// <summary>
    /// Gets a value indicating if the last navigation action was backwards.
    /// </summary>
    bool IsReversed { get; }

    /// <summary>
    /// The ordering <see cref="Files"/> is in: the one it was listed with, or last re-sorted by. Inserts and renames
    /// place a file by it, whatever the tab's window says by then, until <see cref="Resort"/> changes it.
    /// </summary>
    FileOrdering Ordering { get; }

    /// <summary>
    /// The file list and the ordering it is in, read together, so a re-sort between the two cannot give a list in one
    /// order with the name of another. A Load of another tab takes its listing from this (ADR-0049).
    /// </summary>
    (IReadOnlyList<FileInfo> Files, FileOrdering Ordering) Snapshot();

    /// <summary>
    /// Initializes the iterator with a new list of files and a starting position.
    /// </summary>
    /// <param name="ordering">The ordering <paramref name="files"/> are in, which the caller listed them with; null for
    /// the tab's ordering now.</param>
    void Initialize(IReadOnlyList<FileInfo> files, int initialIndex = 0, FileOrdering? ordering = null);

    /// <summary>
    /// Inserts <paramref name="file"/> at its place in <see cref="Ordering"/>, keeping <see cref="CurrentIndex"/> on the
    /// same file; in a random order, at the end. A file the list has already is listed once: its entry is replaced
    /// instead, as when a file is created over one in the list.
    /// </summary>
    /// <param name="details">The file's details, for the gallery, when the caller has them.</param>
    /// <returns>The position of the file.</returns>
    int Insert(FileInfo file, FileDetailsSource? details = null);

    /// <summary>
    /// Inserts the files at <paramref name="paths"/> that the list does not have yet, each at its place in
    /// <see cref="Ordering"/> as <see cref="Insert"/> does. It inserts them all under one lock, so a Next waiting for the list to change finds
    /// them together, and steps to the file right after the shown one. Only while the list is the files of
    /// <paramref name="folder"/>: a tab that browses another folder by then keeps its list. A file that is gone is left
    /// out. A tab's Archive Openings list each page through it as it is written (ADR-0013).
    /// </summary>
    /// <returns>How many files it inserted.</returns>
    int InsertMissing(IReadOnlyCollection<string> paths, string folder);

    /// <summary>
    /// Removes the file at <paramref name="path"/>, keeping <see cref="CurrentIndex"/> on the same file. When the
    /// current file itself is removed, <see cref="CurrentIndex"/> stays at its position (clamped to the list), and
    /// navigating from there is the caller's choice.
    /// </summary>
    /// <returns>The position the file was removed from, or -1 if it was not in the list.</returns>
    int Remove(string path);

    /// <summary>
    /// Replaces the entry with the same path as <paramref name="file"/>, e.g., to refresh its size after a change.
    /// </summary>
    /// <param name="details">The file's new details, for the gallery, when the caller has them.</param>
    /// <returns>The position of the file, or -1 if it was not in the list.</returns>
    int Replace(FileInfo file, FileDetailsSource? details = null);

    /// <summary>
    /// Moves the file at <paramref name="oldPath"/> to <paramref name="newFile"/>'s place in <see cref="Ordering"/>,
    /// e.g., after a rename; in a random order it keeps its position. Inserts <paramref name="newFile"/> even if
    /// <paramref name="oldPath"/> was not in the list. <see cref="CurrentIndex"/> follows the current file, under its
    /// new name if it was the one moved.
    /// </summary>
    /// <param name="details">The file's details, for the gallery, when the caller has them.</param>
    /// <returns>The position removed from (-1 if none) and the position inserted at.</returns>
    (int Removed, int Inserted) Move(string oldPath, FileInfo newFile, FileDetailsSource? details = null);

    /// <summary>
    /// Sorts the list by a new ordering, keeping the position on the same file (and its Side-by-Side partner rule), and
    /// reports it as a Listed change. Does nothing when the order is the one the list already has, unless it is Random.
    /// It reads nothing from the disk but what the ordering compares, and loads nothing.
    /// </summary>
    /// <param name="again">Whether the files are sorted even when the list is in this order by name already, as when
    /// what the order compares has changed under it: the Date field, once dates are read.</param>
    void Resort(FileOrdering ordering, bool again = false);

    /// <summary>
    /// Gives the files in the folder <paramref name="oldFolder"/> their paths under <paramref name="newFolder"/>, after
    /// the folder was renamed. The files keep their positions, as the sort orders never compare folders.
    /// </summary>
    /// <returns>The positions of the files that moved.</returns>
    int[] RenameFolder(string oldFolder, string newFolder);

    /// <summary>
    /// Asynchronously navigates the image collection based on the specified navigation direction and skip amount.
    /// </summary>
    /// <param name="to">The direction to navigate, represented by the <see cref="NavigateTo"/> enumeration.</param>
    /// <param name="skipAmount">The amount of images to skip, represented by the <see cref="SkipAmount"/> enumeration.</param>
    /// <param name="ct">The cancellation token source to monitor for task cancellation requests.</param>
    ValueTask NavigateAsync(NavigateTo to, SkipAmount skipAmount, CancellationTokenSource ct);

    /// <summary>
    /// Shows the current image again. With <paramref name="clearCache"/>, the shown file and its Side-by-Side partner are decoded again first.
    /// </summary>
    ValueTask ReloadAsync(bool clearCache = true);

    /// <summary>
    /// Decodes the files the tab shows again, as after the color transform changed, and swaps them in once all are
    /// ready (<see cref="ViewModels.TabViewModel.ShowRedecoded"/>). Unlike <see cref="ReloadAsync"/>, the old images
    /// stay until then: no Loading, no Stand-in, and the view is not reset. The cache must have dropped them first.
    /// </summary>
    ValueTask RedecodeAsync();

    /// <summary>
    /// Shows what the tab shows at <paramref name="index"/>: the image there, or with Side-by-Side on, the pair that holds
    /// it, so the last image shows with the one before it (ADR-0024).
    /// </summary>
    ValueTask IterateToIndexAsync(int index, CancellationTokenSource ct);

    /// <summary>
    /// Checks if the target index is cached before iterating. If not cached, clears cache first.
    /// </summary>
    ValueTask SkipToIndexAsync(int index, CancellationTokenSource ct);

    ValueTask NavigateByIncrementsAsync(SkipAmount skipAmount, bool forwards, CancellationTokenSource ct);

    /// <summary>
    /// Handles continuous navigation (e.g., holding down a key) at a set interval.
    /// </summary>
    ValueTask RepeatNavigateAsync(NavigateTo to, TimeSpan repeatInterval, CancellationTokenSource ct);
    
    /// <summary>
    /// Stops the continuous navigation started by <see cref="RepeatNavigateAsync"/>.
    /// </summary>
    void StopRepeatedNavigation();

    /// <summary>
    /// Notifies the iterator that a new file has been added to the file list.
    /// </summary>
    void NotifyFileAdded();

    /// <summary>
    /// Waits for <paramref name="path"/> to join the file list, as when the folder watcher adds a file just
    /// created in the folder.
    /// </summary>
    /// <returns>Whether the file is in the list, false when it did not join within <paramref name="timeout"/>.</returns>
    ValueTask<bool> WaitForFileAsync(string path, TimeSpan timeout, CancellationToken ct);
}