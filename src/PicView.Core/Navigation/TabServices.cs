using PicView.Core.FileSorting;
using PicView.Core.IPlatform;
using PicView.Core.Navigation.Interfaces;
using PicView.Core.Thumbnailing;
using PicView.Core.ViewModels;

namespace PicView.Core.Navigation;

/// <summary>
/// The services every tab loads and navigates with, composed once at App Start and handed to each tab when it is
/// created, and the settings every tab follows (ADR-0020).
/// </summary>
public sealed record TabServices(
    SharedImageCache Cache,
    Thumbnails Thumbnails,
    IFileWatcherService Watcher,
    IImageModelLoader ImageLoader,
    IPlatformSpecificService Platform,
    GlobalSettingsViewModel GlobalSettings)
{
    /// <summary>
    /// The File Order of each Listed Directory, which the tabs made with these services share.
    /// </summary>
    public DirectoryOrders Orders { get; init; } = new();

    /// <summary>
    /// The dates read from the file manager, which the Date field of a File Order sorts by while following it
    /// (ADR-0051).
    /// </summary>
    public FileDates Dates { get; init; } = new();

    /// <summary>
    /// The EXIF dates taken, with the creation time as fallback, which the Date field of a File Order sorts by while
    /// not following the file manager (ADR-0052).
    /// </summary>
    public FileDates TakenDates { get; init; } = new();

    /// <summary>
    /// Lists a directory in its File Order, the same way for every tab, App Start and Batch Resize. Made from these
    /// services each time, since it holds no state of its own, so a copy of them made with <c>with</c> lists with its
    /// own parts.
    /// </summary>
    public DirectoryListing DirectoryListing =>
        // A test's services may lack a platform, as the Load allows
        new(Orders, Dates, TakenDates, Platform is { } platform ? platform.CompareStrings : string.CompareOrdinal,
            Watcher);
}
