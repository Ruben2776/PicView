using PicView.Core.Config;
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
    /// <param name="globalSettings">The access to the settings every tab follows; a test hands in one whose factory
    /// makes settings with a fake save. Null means settings that save through <see cref="SettingsSave"/>, made once
    /// activated.</param>
    /// <param name="saveSettings">Saves the App Settings; null means <see cref="SettingsManager.SaveSettingsAsync"/>.
    /// A test hands in one that writes no file.</param>
    public CoreViewModel(
        IPlatformSpecificService? platformSpecificService,
        Func<FileInfo, CoreViewModel, ImageModel> imageLoader,
        GlobalSettingsAccess? globalSettings = null,
        Func<ValueTask<bool>>? saveSettings = null)
    {
        SettingsSave = new CoalescedSave(saveSettings ?? SaveSettingsAsync);
        PlatformService = platformSpecificService;
        // One closure for the life of the app, not one per load.
        SharedCache = new SharedImageCache(file => imageLoader(file, this));
        // Makes no settings: they are made once the first image has rendered (ADR-0005, ADR-0034)
        AppSettings = globalSettings ?? new GlobalSettingsAccess(() => new GlobalSettingsViewModel(SettingsSave));
        GallerySettings = new GallerySharedSettingsViewModel(SettingsSave);
        Writer = new ShownFileWriter(tab => tab.ParentWindowContext?.Effects);
    }

    /// <summary>For a loader that does not need the view model, as most tests have.</summary>
    public CoreViewModel(
        IPlatformSpecificService? platformSpecificService,
        Func<FileInfo, ImageModel> imageLoader,
        GlobalSettingsAccess? globalSettings = null,
        Func<ValueTask<bool>>? saveSettings = null)
        : this(platformSpecificService, (file, _) => imageLoader(file), globalSettings, saveSettings)
    {
    }

    // Shared Services
    /// <summary>The one coalesced save that the writers of the App Settings share.</summary>
    public CoalescedSave SettingsSave { get; }

    public IPlatformSpecificService? PlatformService { get; }
    public SharedImageCache SharedCache { get; }

    /// <summary>Writes the image a tab shows; every writer of it goes through this.</summary>
    public ShownFileWriter Writer { get; }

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
        AppSettings.CanFollowSystemSorting = services.Orders.CanFollow;
    }

    // --- Globally Shared State ---
    public TranslationViewModel Translation { get; } = new();
    /// <summary>
    /// The one access to the settings every tab follows, for the process. Its settings are null until activated;
    /// reading them never makes them.
    /// </summary>
    public GlobalSettingsAccess AppSettings { get; }

    /// <summary>
    /// The published settings, null until activated, for the Settings and Keybindings windows, which bind to this
    /// view model and activate the settings before they open. Reading it makes nothing.
    /// </summary>
    public GlobalSettingsViewModel? GlobalSettings => AppSettings.Current;
    /// <summary>The gallery settings every tab follows; a test hands in a save that writes no file.</summary>
    public GallerySharedSettingsViewModel GallerySettings { get; }
    public KeybindingsViewModel? Keybindings { get; set; }
    public SettingsViewModel? SettingsViewModel { get; set; } // Single settings window
    public AboutViewModel? AboutView { get; set; } // Single about window
    public BatchResizeViewModel? BatchResize { get; set; }
    public FileAssociationsViewModel? AssociationsViewModel { get; set; }
    
    // --- Overview models ---
    public MainWindowOverviewViewModel MainWindows { get; } = new();
}