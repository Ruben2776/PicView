using PicView.Core.DebugTools;
using PicView.Core.Icc;
using PicView.Core.IPlatform;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Navigation.Interfaces;
using PicView.Core.Saving;
using PicView.Core.Thumbnailing;
using R3;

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
        // Heard on the thread that changed the transform, the UI thread in the app, before its reload starts. The
        // reload, which may run on the thread pool, never lists the windows' tabs itself
        ColorManagement.Current.Skip(1).Subscribe(this, static (_, core) => core.TakeReloadSnapshot());
        ColorSettings = new ColorSettingsViewModel(ColorManagement, GlobalSettings, Translation);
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

    /// <summary>What the color management settings show besides the settings themselves.</summary>
    public ColorSettingsViewModel ColorSettings { get; }

    // The tabs to reload, taken when the color transform last changed, with the iterator each browsed then
    private (TabViewModel Tab, IImageIterator Iterator)[] _reloadSnapshot = [];

    /// <summary>
    /// Takes the tabs of every Main Window that browse files, for the next <see cref="ReloadAllAsync"/>, replacing
    /// the ones taken before. Call on the thread the windows and tabs change on. A tab opened after it decodes with the
    /// new transform anyway. The tabs the user sees come first: the Active Main Window's selected tab, then the other
    /// windows' selected tabs, then the rest, each in window order.
    /// </summary>
    private void TakeReloadSnapshot()
    {
        var tabs = new List<(TabViewModel, IImageIterator)>();
        var active = MainWindows.ActiveWindow.Value;
        if (active is not null)
        {
            Add(active.WindowTabs.ActiveTab.Value);
        }

        foreach (var window in MainWindows.MainWindows)
        {
            if (!ReferenceEquals(window, active))
            {
                Add(window.WindowTabs.ActiveTab.Value);
            }
        }

        foreach (var window in MainWindows.MainWindows)
        {
            foreach (var tab in window.WindowTabs.Tabs.Value)
            {
                Add(tab);
            }
        }

        Volatile.Write(ref _reloadSnapshot, tabs.ToArray());

        void Add(TabViewModel tab)
        {
            // A tab that never browsed files, such as a New Tab, has nothing to reload
            if (tab.ImageIterator is { Files.Count: > 0 } iterator &&
                !tabs.Exists(taken => ReferenceEquals(taken.Item1, tab)))
            {
                tabs.Add((tab, iterator));
            }
        }
    }

    /// <summary>
    /// Decodes again what the tabs of the last snapshot show, after the color transform changed, in its order: every
    /// cached image is dropped first, so preloading refills the neighbors in the new colors too. A tab closed since the
    /// snapshot, or browsing other files with a new iterator, is skipped.
    /// </summary>
    internal async ValueTask ReloadAllAsync()
    {
        SharedCache.InvalidateAll();
        foreach (var (tab, iterator) in Volatile.Read(ref _reloadSnapshot))
        {
            if (tab.IsDisposed || !ReferenceEquals(tab.ImageIterator, iterator))
            {
                continue;
            }

            try
            {
                await iterator.RedecodeAsync().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                // A tab closed during its reload; the others still reload
                DebugHelper.LogDebug(nameof(CoreViewModel), nameof(ReloadAllAsync), e);
            }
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