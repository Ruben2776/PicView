using PicView.Core.Icc;
using PicView.Core.IPlatform;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Navigation.Interfaces;
using PicView.Core.Saving;
using PicView.Core.Thumbnailing;

namespace PicView.Core.ViewModels;

public class CoreViewModel
{
    /// <param name="platformSpecificService">The platform's services.</param>
    /// <param name="imageLoader">
    /// Loads an <see cref="ImageModel"/> for the <see cref="SharedCache"/>, given this view model, so decoders that
    /// need it (such as the shell decoder) don't have to look it up.
    /// </param>
    /// <param name="globalSettings">The settings every tab follows; a test hands in one with a fake save.</param>
    /// <param name="saveGallerySettings">Saves the gallery settings; a test hands in one that writes no file.</param>
    /// <param name="isSrgbEquivalent">
    /// Whether a target profile is effectively sRGB, so <see cref="ColorManagement"/> needs no conversion for it. Null
    /// counts no profile as sRGB.
    /// </param>
    public CoreViewModel(
        IPlatformSpecificService? platformSpecificService,
        Func<FileInfo, CoreViewModel, ImageModel> imageLoader,
        GlobalSettingsViewModel? globalSettings = null,
        Func<ValueTask<bool>>? saveGallerySettings = null,
        Func<IccProfile, bool>? isSrgbEquivalent = null)
    {
        PlatformService = platformSpecificService;
        // One closure for the life of the app, not one per load.
        SharedCache = new SharedImageCache(file => imageLoader(file, this));
        GlobalSettings = globalSettings ?? new GlobalSettingsViewModel();
        GallerySettings = new GallerySharedSettingsViewModel(saveGallerySettings);
        Writer = new ShownFileWriter(() => Effects);
        ColorManagement = new ColorManagementService(GlobalSettings, platformSpecificService,
            isSrgbEquivalent ?? (static _ => false), ReloadAllAsync);
    }

    /// <summary>For a loader that does not need the view model, as most tests have.</summary>
    public CoreViewModel(
        IPlatformSpecificService? platformSpecificService,
        Func<FileInfo, ImageModel> imageLoader,
        GlobalSettingsViewModel? globalSettings = null,
        Func<ValueTask<bool>>? saveGallerySettings = null,
        Func<IccProfile, bool>? isSrgbEquivalent = null)
        : this(platformSpecificService, (file, _) => imageLoader(file), globalSettings, saveGallerySettings,
            isSrgbEquivalent)
    {
    }

    // Shared Services
    public IPlatformSpecificService? PlatformService { get; }
    public SharedImageCache SharedCache { get; }

    /// <summary>Writes the image a tab shows; every writer of it goes through this.</summary>
    public ShownFileWriter Writer { get; }

    /// <summary>
    /// The effective color transform, which reloads every tab of every Main Window when it changes.
    /// </summary>
    public ColorManagementService ColorManagement { get; }

    /// <summary>
    /// Decodes again what every tab of every Main Window shows, after the color transform changed: every cached image
    /// is dropped first, so preloading refills the neighbors in the new colors too.
    /// </summary>
    internal async ValueTask ReloadAllAsync()
    {
        SharedCache.InvalidateAll();
        // Listed before the first await, on the caller's thread, as the windows and tabs change on the UI thread
        var iterators = new List<IImageIterator>();
        foreach (var window in MainWindows.MainWindows)
        {
            foreach (var tab in window.WindowTabs.Tabs.Value)
            {
                // A tab that never browsed files, such as a New Tab, has nothing to reload
                if (tab.ImageIterator is { Files.Count: > 0 } iterator)
                {
                    iterators.Add(iterator);
                }
            }
        }

        foreach (var iterator in iterators)
        {
            await iterator.ReloadAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The services every tab of every Main Window is created with, set once. Null until
    /// <see cref="InitializeNavigation"/> has run.
    /// </summary>
    public TabServices? Services { get; private set; }
    public INavigationService? SharedNavigationService { get; private set; }
    public Thumbnails? SharedThumbnails => Services?.Thumbnails;
    public IFileWatcherService? SharedFileWatcher => Services?.Watcher;

    /// <summary>
    /// Lists a directory as every tab lists it (ADR-0053): from the services, or before they are composed, with the
    /// Default File Order, the platform's name comparison and no dates read.
    /// </summary>
    public FileSorting.DirectoryListing DirectoryListing => Services?.DirectoryListing ??
        new FileSorting.DirectoryListing(new FileSorting.DirectoryOrders(), new FileSorting.FileDates(),
            new FileSorting.FileDates(),
            PlatformService is { } platform ? platform.CompareStrings : string.CompareOrdinal);

    /// <summary>
    /// Keeps the services every Main Window and tab shares, composed once at App Start. Later calls do nothing.
    /// </summary>
    public void InitializeNavigation(TabServices services, INavigationService navigation)
    {
        if (Services is not null)
        {
            return;
        }

        Services = services;
        SharedNavigationService = navigation;
        GlobalSettings.CanFollowSystemSorting = services.Orders.CanFollow;
    }

    // --- Globally Shared State ---
    public TranslationViewModel Translation { get; } = new();
    /// <summary>The settings every tab follows; a test hands in one with a fake save.</summary>
    public GlobalSettingsViewModel GlobalSettings { get; }
    /// <summary>The gallery settings every tab follows; a test hands in a save that writes no file.</summary>
    public GallerySharedSettingsViewModel GallerySettings { get; }
    public KeybindingsViewModel? Keybindings { get; set; }
    public SettingsViewModel? SettingsViewModel { get; set; } // Single settings window
    public AboutViewModel? AboutView { get; set; } // Single about window
    public EffectsViewModel? Effects { get; set; }
    public BatchResizeViewModel? BatchResize { get; set; }
    public FileAssociationsViewModel? AssociationsViewModel { get; set; }
    
    // --- Overview models ---
    public MainWindowOverviewViewModel MainWindows { get; } = new();
}