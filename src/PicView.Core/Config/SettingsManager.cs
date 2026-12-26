using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using PicView.Core.Config.ConfigFileManagement;
using PicView.Core.DebugTools;
using PicView.Core.FileHandling;
using PicView.Core.Gallery;
using PicView.Core.Localization;

namespace PicView.Core.Config;

[JsonSourceGenerationOptions(AllowTrailingCommas = true, WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal partial class SettingsGenerationContext : JsonSerializerContext;

/// <summary>
/// Provides functionality to manage loading, saving, and modifying application settings.
/// </summary>
public static class SettingsManager
{
    /// <summary>
    /// Gets the path of the settings file in the config folder in use.
    /// </summary>
    /// <remarks>
    /// The path is computed from <see cref="ConfigFolders.Current" /> on every read, so it follows a folder switch.
    /// The file does not have to exist.
    /// </remarks>
    public static string CurrentSettingsPath => (Configuration ??= new SettingsConfiguration()).FilePath;

    /// <summary>
    /// Gets or sets the current application settings instance, which stores all configurable
    /// values for the application's behavior, appearance, and functionality.
    /// </summary>
    /// <remarks>
    /// This property can be used to retrieve or assign settings related to application preferences,
    /// such as UI, theme, sorting, scaling, and startup configurations. The associated settings
    /// are loaded via <see cref="SettingsManager.LoadSettings"/> or set to defaults using
    /// <see cref="SettingsManager.SetDefaults"/>. Changes to the settings can be saved using
    /// <see cref="SettingsManager.SaveSettingsAsync"/>.
    /// </remarks>
    public static AppSettings? Settings { get; private set; }

    /// <summary>
    /// The settings version of the loaded settings file, before <see cref="EnsureSettings"/> migrated it to
    /// <see cref="SettingsConfiguration.CurrentSettingsVersion"/>. Other config files, such as the keybindings,
    /// use it to migrate themselves. It is the current version when no settings file was loaded.
    /// </summary>
    public static double LoadedSettingsVersion { get; private set; } = SettingsConfiguration.CurrentSettingsVersion;

    private static SettingsConfiguration? Configuration { get; set; }

    /// <summary>
    /// Whether the settings file was in <see cref="ConfigFolders.Current" /> when the settings were loaded or last
    /// saved. When it was, and it is gone now, another instance moved it.
    /// </summary>
    private static volatile bool _settingsFileLoaded;

    /// <summary>
    /// Loads application settings synchronously from a file or initializes them to default if loading fails.
    /// </summary>
    /// <returns>
    /// True if a config file was present and loaded. False if not and reverted to default settings. 
    /// </returns>
    /// <exception cref="JsonException">Thrown if deserialization of the settings file fails.</exception>
    public static bool LoadSettings()
    {
        try
        {
            Configuration ??= new SettingsConfiguration();
            _settingsFileLoaded = false;
            ConfigFolders.ResolveAtStartup();
            if (!OperatingSystem.IsLinux())
            {
                ConfigFolders.AdoptMissingFiles();
            }

            var info = new FileInfo(Configuration.FilePath);
            var exists = info.Exists && info.Length > 0;
            if (exists)
            {
                var bytes = File.ReadAllBytes(info.FullName);
                var settings = JsonSerializer.Deserialize<AppSettings>(
                    bytes, SettingsGenerationContext.Default.AppSettings);
                LoadedSettingsVersion = settings.Version;
                Settings = EnsureSettings(settings);
            }
            else
            {
                // Fallback to defaults if no user config found
                Settings = GetDefaults();
            }

            if (OperatingSystem.IsLinux())
            {
                KeepInUserFolder(Settings.StartUp!.ConfigLocation);
            }

            if (!exists)
            {
                return false;
            }
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(SettingsManager), nameof(LoadSettings), ex);
            SetDefaults();
            return false;
        }

        _settingsFileLoaded = true;
        return true;
    }

    /// <summary>
    /// In Auto mode on Linux, moves what an older version or the installer left in the program's folder to the user's.
    /// Once the settings are read, since only they tell the mode, and before any other config file is.
    /// </summary>
    private static void KeepInUserFolder(ConfigLocation mode)
    {
        if (mode is ConfigLocation.Auto)
        {
            ConfigFolders.MoveToUserFolder(ConfigFolders.LocalDirectory, ConfigFolders.RoamingDirectory);
            // The user's folder now, unless the settings could not be moved there
            ConfigFolders.ResolveAtStartup();
        }

        ConfigFolders.AdoptMissingFiles();
    }

    /// <summary>
    /// Asynchronously saves the current application settings to the appropriate file location.
    /// </summary>
    /// <returns>
    /// Whether the settings were successfully saved.
    /// </returns>
    /// <remarks>
    /// If the mode is Portable or Roaming and its folder is not the one in use, the settings are written into
    /// the mode's folder and every other config file is moved there.
    /// <para>
    /// If another instance switched the folder, the settings file is gone from the folder in use and is in the other
    /// one. The save then follows it there and takes over that file's mode, instead of writing the old folder back.
    /// Every config file path is computed from <see cref="ConfigFolders.Current" />, so the saves that run after this
    /// one (the keymap and file history, which <c>SharedFiles.SaveAsync</c> saves after the settings) follow too.
    /// Saves that ran before it, such as a window's size saved when the window closed or favorites saved when they
    /// changed, have already been written into the old folder and are not moved.
    /// </para>
    /// </remarks>
    public static async ValueTask<bool> SaveSettingsAsync()
    {
        if (Settings == null)
        {
            return false;
        }

        Configuration ??= new SettingsConfiguration();
        await ConfigFolders.Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            FollowSettingsMovedByAnotherInstance();

            var mode = Settings.StartUp?.ConfigLocation ?? ConfigLocation.Auto;
            if (mode is not (ConfigLocation.Portable or ConfigLocation.Roaming))
            {
                return await SaveSettingsUnlockedAsync().ConfigureAwait(false);
            }

            var target = ConfigFolders.FolderFor(mode);
            var from = ConfigFolders.Current;
            if (ConfigFolders.IsSame(target, from) ||
                (mode == ConfigLocation.Portable && !FileHelper.IsDirectoryWritable(target)))
            {
                return await SaveSettingsUnlockedAsync().ConfigureAwait(false);
            }

            ConfigFolders.SetCurrent(target);
            if (!await SaveSettingsUnlockedAsync().ConfigureAwait(false))
            {
                ConfigFolders.SetCurrent(from);
                return false;
            }

            await ConfigFolders.MoveAllAsync(from, target, includeSettings: false).ConfigureAwait(false);
            DeleteSettingsFile(from);
            return true;

        }
        finally
        {
            ConfigFolders.Gate.Release();
        }
    }

    /// <summary>
    /// Switches the config location mode, saves it, and moves every config file into the mode's folder.
    /// </summary>
    /// <returns>What happened. <see cref="ConfigLocationChange.PortableNotWritable" /> and
    /// <see cref="ConfigLocationChange.SaveFailed" /> leave the mode and the folder as they were.</returns>
    public static async Task<ConfigLocationChange> SetConfigLocationAsync(ConfigLocation mode)
    {
        // No await before Gate.WaitAsync: a caller that starts this before a save must reach the queue first
        if (Settings?.StartUp is null)
        {
            return ConfigLocationChange.SaveFailed;
        }

        if (OperatingSystem.IsMacOS() || Settings.StartUp.ConfigLocation == mode)
        {
            return ConfigLocationChange.Unchanged;
        }

        var target = ConfigFolders.FolderFor(mode);
        if (mode == ConfigLocation.Portable && !FileHelper.IsDirectoryWritable(target))
        {
            return ConfigLocationChange.PortableNotWritable;
        }

        Configuration ??= new SettingsConfiguration();
        await ConfigFolders.Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var oldMode = Settings.StartUp.ConfigLocation;
            var from = ConfigFolders.Current;
            var moving = !ConfigFolders.IsSame(target, from);

            Settings.StartUp.ConfigLocation = mode;
            if (moving)
            {
                ConfigFolders.SetCurrent(target);
            }

            if (!await SaveSettingsUnlockedAsync().ConfigureAwait(false))
            {
                Settings.StartUp.ConfigLocation = oldMode;
                ConfigFolders.SetCurrent(from);
                return ConfigLocationChange.SaveFailed;
            }

            var ok = true;
            if (!moving)
            {
                return ok ? ConfigLocationChange.Changed : ConfigLocationChange.MoveIncomplete;
            }

            ok = await ConfigFolders.MoveAllAsync(from, target, includeSettings: false).ConfigureAwait(false);
            DeleteSettingsFile(from);

            return ok ? ConfigLocationChange.Changed : ConfigLocationChange.MoveIncomplete;
        }
        finally
        {
            ConfigFolders.Gate.Release();
        }
    }

    /// <summary>
    /// Writes the settings. The caller must hold <see cref="ConfigFolders.Gate" />.
    /// </summary>
    private static async Task<bool> SaveSettingsUnlockedAsync()
    {
        var saved = await ConfigFileManager.SaveUnlockedAsync(Configuration ??= new SettingsConfiguration(), Settings,
            typeof(AppSettings), SettingsGenerationContext.Default).ConfigureAwait(false);
        if (saved)
        {
            _settingsFileLoaded = true;
        }

        return saved;
    }

    /// <summary>
    /// When the settings file was in the folder in use but another instance has since moved it to the other folder,
    /// makes the other folder <see cref="ConfigFolders.Current" /> and takes over the mode written in that file.
    /// Moves nothing. The caller must hold <see cref="ConfigFolders.Gate" />.
    /// </summary>
    private static void FollowSettingsMovedByAnotherInstance()
    {
        if (!_settingsFileLoaded || OperatingSystem.IsMacOS() || Settings?.StartUp is null)
        {
            return;
        }

        try
        {
            if (File.Exists(Path.Combine(ConfigFolders.Current, ConfigFolders.SettingsFileName)))
            {
                return;
            }

            var other = ConfigFolders.OtherFolder;
            var otherSettings = Path.Combine(other, ConfigFolders.SettingsFileName);
            if (!HasContent(otherSettings))
            {
                return;
            }

            ConfigFolders.SetCurrent(other);
            try
            {
                var bytes = File.ReadAllBytes(otherSettings);
                var settings = JsonSerializer.Deserialize(bytes, SettingsGenerationContext.Default.AppSettings);
                if (settings?.StartUp is { } startUp)
                {
                    Settings.StartUp.ConfigLocation = startUp.ConfigLocation;
                }
            }
            catch (Exception ex)
            {
                // Keep the mode in memory
                DebugHelper.LogDebug(nameof(SettingsManager), nameof(FollowSettingsMovedByAnotherInstance), ex);
            }
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(SettingsManager), nameof(FollowSettingsMovedByAnotherInstance), ex);
        }
    }

    private static void DeleteSettingsFile(string directory)
    {
        try
        {
            var path = Path.Combine(directory, ConfigFolders.SettingsFileName);
            AtomicFile.DeleteLeftover(path);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(SettingsManager), nameof(DeleteSettingsFile), ex);
        }
    }

    /// <summary>
    /// Sets the application's settings to their default values.
    /// </summary>
    public static void SetDefaults()
    {
        Settings = GetDefaults();
        _settingsFileLoaded = false;
        ComparisonConfig.UseDefaultsIfLoaded();
    }

    /// <summary>
    /// Initializes and returns an instance of the default application settings.
    /// </summary>
    /// <returns>
    /// An <see cref="AppSettings"/> object populated with default values.
    /// </returns>
    public static AppSettings GetDefaults()
    {
        var settings = new AppSettings
        {
            UIProperties = GetDefaultUIProperties(),
            Gallery = new Gallery(),
            ImageScaling = new ImageScaling(),
            Sorting = new Sorting(),
            Theme = new Theme(),
            WindowProperties = new WindowProperties(),
            Zoom = GetDefaultZoom(),
            StartUp = new StartUp(),
            Navigation = new Navigation(),
            Animation = new AnimationSettings(),
            Version = SettingsConfiguration.CurrentSettingsVersion
        };

        // Get the default culture from the OS
        settings.UIProperties.UserLanguage = CultureInfo.CurrentCulture.Name;

        return settings;
    }

    public static UIProperties GetDefaultUIProperties()
    {
        UIProperties uiProperties;
        if (OperatingSystem.IsMacOS())
        {
            uiProperties = new UIProperties
            {
                IsTaskbarProgressEnabled = false,
                OpeningMode = OpeningMode.SameWindow
            };
        }
        else
        {
            if (OperatingSystem.IsLinux())
            {
                uiProperties = new UIProperties
                {
                    BgColorChoice = 3
                };
            }
            else
            {
                uiProperties = new UIProperties();
            }
            
        }

        return uiProperties;
    }

    public static Zoom GetDefaultZoom()
    {
        Zoom zoom;
        if (OperatingSystem.IsMacOS())
        {
            // A Mac is most likely a MacBook, whose touchpad scrolls at a touch, so scrolling does not change the image
            zoom = new Zoom
            {
                ZoomSpeed = 0.15,
                IsUsingTouchPad = true
            };
        }
        else
        {
            zoom = new Zoom();
        }

        return zoom;
    }

    /// <summary>
    /// Resets the application's settings to their default values, keeping the config location mode.
    /// </summary>
    /// <remarks>
    /// In Auto mode, when the other folder has no settings file and the folder in use is the one Auto picks for a
    /// first run, the settings file is deleted, so the next start behaves like a first run. Otherwise the defaults are
    /// written, with the mode kept and the language detected from the system, because a deleted file would lose the
    /// mode, let a stale copy in the other folder win, or make the next start pick the other folder and leave the
    /// other config files behind.
    /// </remarks>
    public static async Task ResetDefaultsAsync()
    {
        var mode = Settings?.StartUp?.ConfigLocation ?? ConfigLocation.Auto;
        SetDefaults();
        ComparisonConfig.ResetDefaults();
        // A deleted file makes the next start a first run, which matches it too
        Settings!.Theme!.UseSystemAccent = true;

        if (mode == ConfigLocation.Auto &&
            !HasContent(Path.Combine(ConfigFolders.OtherFolder, ConfigFolders.SettingsFileName)) &&
            ConfigFolders.IsSame(ConfigFolders.Current, ConfigFolders.FolderFor(ConfigLocation.Auto)))
        {
            try
            {
                var path = (Configuration ??= new SettingsConfiguration()).FilePath;
                AtomicFile.DeleteLeftover(path);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception ex)
            {
                DebugHelper.LogDebug(nameof(SettingsManager), nameof(ResetDefaultsAsync), ex);
            }

            return;
        }

        Settings!.StartUp!.ConfigLocation = mode;
        Settings.UIProperties!.UserLanguage = TranslationManager.DetermineCorrectLanguage();
        await SaveSettingsAsync().ConfigureAwait(false);
    }

    private static bool HasContent(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    public static AppSettings EnsureSettings(AppSettings existingSettings)
    {
        existingSettings.UIProperties ??= GetDefaultUIProperties();
        existingSettings.Gallery ??= new Gallery();
        if (existingSettings.Gallery.ExpandedGalleryItemSize is < GalleryDefaults.MinExpandedGalleryItemHeight
            or > GalleryDefaults.MaxExpandedGalleryItemHeight)
        {
            existingSettings.Gallery.ExpandedGalleryItemSize = GalleryDefaults.DefaultExpandedGalleryHeight;
        }

        if (existingSettings.Gallery.DockedGalleryItemSize is < GalleryDefaults.MinDockedGalleryItemHeight
            or > GalleryDefaults.MaxDockedGalleryItemHeight)
        {
            existingSettings.Gallery.DockedGalleryItemSize = GalleryDefaults.DefaultDockedGalleryHeight;
        }

        existingSettings.Gallery.ItemSpacing = GalleryDefaults.AcceptedItemSpacing(existingSettings.Gallery.ItemSpacing);
        existingSettings.Gallery.LineSpacing = GalleryDefaults.AcceptedLineSpacing(existingSettings.Gallery.LineSpacing);
        
        if (existingSettings.Version < 3.0)
        {
            if (existingSettings.Version < 2.0)
            {
                existingSettings.Gallery.DockPosition = GalleryDockPosition.Bottom;
            }
            // Fill and None stretch mode existed in older version
            // and were deleted in 5.1.0, so we reset them to default
            existingSettings.Gallery.ExpandedGalleryStretchMode = GalleryStretchMode.Uniform;
            existingSettings.Gallery.DockedGalleryStretchMode = GalleryStretchMode.UniformToFill;
        }

        existingSettings.StartUp ??= new StartUp();
        if (existingSettings.Version < 3.2)
        {
            // The boolean of 3.1 became an Opening Mode
            if (existingSettings.UIProperties.OpenInSameWindow is { } openInSameWindow)
            {
                existingSettings.UIProperties.OpeningMode =
                    openInSameWindow ? OpeningMode.SameWindow : OpeningMode.NewWindow;
                existingSettings.UIProperties.OpenInSameWindow = null;
            }
        }

        // A hand-edited number that is not an Opening Mode or a startup behavior loads as the default
        if (!Enum.IsDefined(existingSettings.UIProperties.OpeningMode))
        {
            existingSettings.UIProperties.OpeningMode = GetDefaultUIProperties().OpeningMode;
        }

        if (!Enum.IsDefined(existingSettings.StartUp.Behavior))
        {
            existingSettings.StartUp.Behavior = StartUpBehavior.None;
        }

        // A hand-edited number that is not a double-click behavior loads as Reset zoom
        if (existingSettings.UIProperties.DoubleClickBehavior is < 0 or > 3)
        {
            existingSettings.UIProperties.DoubleClickBehavior = 1;
        }

        // The dock position once had a Closed value (0) that doubled as "not docked"; whether the gallery starts
        // docked is IsGalleryDocked alone now
        if (existingSettings.Gallery.DockPosition is not (GalleryDockPosition.Bottom or GalleryDockPosition.Top
            or GalleryDockPosition.Left or GalleryDockPosition.Right))
        {
            existingSettings.Gallery.DockPosition = GalleryDockPosition.Bottom;
        }

        // A stored number that is not a display mode loads as Grid
        existingSettings.Gallery.ExpandedGalleryDisplayMode =
            GalleryDisplayModes.Validate(existingSettings.Gallery.ExpandedGalleryDisplayMode);

        // A hand-edited number that is not a titlebar style loads as Standard
        if (!Enum.IsDefined(existingSettings.UIProperties.TitlebarStyle))
        {
            existingSettings.UIProperties.TitlebarStyle = TitlebarStyle.Standard;
        }

        existingSettings.Theme ??= new Theme();
        existingSettings.Sorting ??= new Sorting();
        existingSettings.ImageScaling ??= new ImageScaling();
        existingSettings.WindowProperties ??= new WindowProperties();
        existingSettings.Zoom ??= GetDefaultZoom();
        existingSettings.Navigation ??= new Navigation();
        existingSettings.Animation ??= new AnimationSettings();

        existingSettings.Version = SettingsConfiguration.CurrentSettingsVersion;
        return existingSettings;
    }
}