using System.Globalization;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using PicView.Core.Config;
using PicView.Core.Config.ConfigFileManagement;
using PicView.Core.Favorites;
using PicView.Core.FileHandling;
using PicView.Core.Keybindings;

namespace PicView.Tests.Config;

[Collection("Sequential")]
public class ConfigLocationSwitchTests : IDisposable
{
    private readonly string _root;
    private readonly string _local;
    private readonly string _roaming;
    private readonly string _unwritable;

    public ConfigLocationSwitchTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"PicView_ConfigLocationSwitch_{Guid.NewGuid():N}");
        _local = Path.Combine(_root, "local");
        _roaming = Path.Combine(_root, "roaming");
        Directory.CreateDirectory(_local);
        Directory.CreateDirectory(_roaming);

        var blocker = Path.Combine(_root, "blocker");
        File.WriteAllText(blocker, "x");
        _unwritable = Path.Combine(blocker, "Config");

        ConfigFolders.UseRoots(_local, _roaming);
        KeybindingFunctions.ResetConfiguration();
        FavoritesManager.Initialize();
        SetDefaults();

        Seed(_local);
        Directory.CreateDirectory(Path.Combine(_local, "Languages"));
        File.WriteAllText(Path.Combine(_local, "Languages", "en.json"), "{\"lang\":\"en\"}");
        ConfigFolders.SetCurrent(_local);
        LoadSettings();
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        // Loading moved them to the user's folder, while most tests here switch away from the program's
        ClearFiles(_roaming);
        Seed(_local);
        ConfigFolders.SetCurrent(_local);
    }

    /// <summary>
    /// Loads the settings from the folder Auto keeps them in: the program's, or on Linux the user's.
    /// </summary>
    private string LoadAuto()
    {
        LoadSettings();
        var folder = OperatingSystem.IsLinux() ? _roaming : _local;
        Assert.Equal(folder, ConfigFolders.Current);
        return folder;
    }

    /// <summary>
    /// Keeps the settings in the program's folder as they load, which takes Portable on Linux.
    /// </summary>
    private void StayInProgramFolder()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var settings = GetDefaults();
        settings.StartUp!.ConfigLocation = ConfigLocation.Portable;
        File.WriteAllText(Path.Combine(_local, ConfigFolders.SettingsFileName),
            JsonSerializer.Serialize(settings, SettingsGenerationContext.Default.AppSettings));
    }

    public void Dispose()
    {
        ConfigFolders.ResetRoots();
        KeybindingFunctions.ResetConfiguration();
        SetDefaults();
        try
        {
            Directory.Delete(_root, true);
        }
        catch
        {
            // Best effort cleanup
        }
    }

    private static string ContentFor(string name) => $"{{\"n\":\"{name}\"}}";

    private static void Seed(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var name in ConfigFolders.KnownFileNames)
        {
            var content = string.Equals(name, ConfigFolders.SettingsFileName, StringComparison.Ordinal)
                ? JsonSerializer.Serialize(GetDefaults(), SettingsGenerationContext.Default.AppSettings)
                : ContentFor(name);
            File.WriteAllText(Path.Combine(dir, name), content);
        }
    }

    private static IEnumerable<string> OtherKnownFiles()
    {
        foreach (var name in ConfigFolders.KnownFileNames)
        {
            if (!string.Equals(name, ConfigFolders.SettingsFileName, StringComparison.Ordinal))
            {
                yield return name;
            }
        }
    }

    private static ConfigLocation ReadMode(string dir)
    {
        var bytes = File.ReadAllBytes(Path.Combine(dir, ConfigFolders.SettingsFileName));
        var settings = JsonSerializer.Deserialize(bytes, SettingsGenerationContext.Default.AppSettings);
        return settings!.StartUp!.ConfigLocation;
    }

    [Fact]
    public void AdoptMissingFiles_NoOtherFolder_CreatesNothing()
    {
        var current = Path.Combine(_root, "new");
        ConfigFolders.AdoptMissingFiles(Path.Combine(_root, "absent"), current);
        Assert.False(Directory.Exists(current));
    }

    [Fact]
    public void AdoptMissingFiles_CopiesOnlyMissingOrEmptyKnownFiles_AndKeepsTheOriginals()
    {
        File.WriteAllText(Path.Combine(_roaming, "FileHistory.json"), "current");
        File.WriteAllText(Path.Combine(_roaming, "Favorites.json"), "");
        File.WriteAllText(Path.Combine(_local, "CropWindow.json"), "");
        File.WriteAllText(Path.Combine(_local, "unknown.json"), "unknown");

        ConfigFolders.AdoptMissingFiles(_local, _roaming);

        Assert.Equal("current", File.ReadAllText(Path.Combine(_roaming, "FileHistory.json")));
        Assert.Equal(ContentFor("Favorites.json"), File.ReadAllText(Path.Combine(_roaming, "Favorites.json")));
        Assert.Equal(ContentFor("keybindings.json"), File.ReadAllText(Path.Combine(_roaming, "keybindings.json")));
        Assert.True(File.Exists(Path.Combine(_local, "keybindings.json")));
        Assert.False(File.Exists(Path.Combine(_roaming, "CropWindow.json")));
        Assert.False(File.Exists(Path.Combine(_roaming, "unknown.json")));
        Assert.False(File.Exists(Path.Combine(_roaming, ConfigFolders.SettingsFileName)));
    }

    [Fact]
    public async Task SetConfigLocationAsync_Roaming_MovesEveryKnownFile()
    {
        if (OperatingSystem.IsMacOS()) { return; }

        var result = await SetConfigLocationAsync(ConfigLocation.Roaming);

        Assert.Equal(ConfigLocationChange.Changed, result);
        foreach (var name in OtherKnownFiles())
        {
            Assert.Equal(ContentFor(name), File.ReadAllText(Path.Combine(_roaming, name)));
            Assert.False(File.Exists(Path.Combine(_local, name)), name);
        }

        Assert.Equal(ConfigLocation.Roaming, ReadMode(_roaming));
        Assert.False(File.Exists(Path.Combine(_local, ConfigFolders.SettingsFileName)));
        Assert.Equal("{\"lang\":\"en\"}", File.ReadAllText(Path.Combine(_local, "Languages", "en.json")));
        Assert.Equal(_roaming, ConfigFolders.Current);
    }

    /// <summary>
    /// Nothing saves into the old folder again, so what a crash left there would stay for good, with the file history
    /// in it.
    /// </summary>
    [Fact]
    public async Task SetConfigLocationAsync_TemporaryFilesLeftByACrash_AreDeletedAndNotMoved()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        foreach (var name in ConfigFolders.KnownFileNames)
        {
            File.WriteAllText(AtomicFile.TempPathFor(Path.Combine(_local, name)), "{\"cut off\":");
        }

        // A crash during the first save of a file leaves no file beside it
        File.Delete(Path.Combine(_local, "PrintWindow.json"));

        Assert.Equal(ConfigLocationChange.Changed, await SetConfigLocationAsync(ConfigLocation.Roaming));

        Assert.Empty(Directory.GetFiles(_local));
        Assert.Equal(
            ConfigFolders.KnownFileNames.Where(name => name is not "PrintWindow.json").Order(StringComparer.Ordinal),
            Directory.GetFiles(_roaming).Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task SetConfigLocationAsync_SameFolder_StillWritesMode()
    {
        if (OperatingSystem.IsMacOS()) { return; }

        var result = await SetConfigLocationAsync(ConfigLocation.Portable);

        Assert.Equal(ConfigLocationChange.Changed, result);
        Assert.Empty(Directory.GetFiles(_roaming));
        foreach (var name in OtherKnownFiles())
        {
            Assert.Equal(ContentFor(name), File.ReadAllText(Path.Combine(_local, name)));
        }

        Assert.Equal(ConfigLocation.Portable, ReadMode(_local));
        Assert.Equal(_local, ConfigFolders.Current);
    }

    [Fact]
    public async Task SetConfigLocationAsync_PortableNotWritable_RefusesAndChangesNothing()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        ConfigFolders.UseRoots(_unwritable, _roaming);
        Seed(_roaming);
        ConfigFolders.SetCurrent(_roaming);
        Settings!.StartUp!.ConfigLocation = ConfigLocation.Roaming;

        var result = await SetConfigLocationAsync(ConfigLocation.Portable);

        Assert.Equal(ConfigLocationChange.PortableNotWritable, result);
        Assert.Equal(ConfigLocation.Roaming, Settings.StartUp.ConfigLocation);
        Assert.Equal(_roaming, ConfigFolders.Current);
        foreach (var name in OtherKnownFiles())
        {
            Assert.Equal(ContentFor(name), File.ReadAllText(Path.Combine(_roaming, name)));
        }

        Assert.Equal(ConfigLocation.Auto, ReadMode(_roaming));
    }

    [Fact]
    public async Task SetConfigLocationAsync_SettingsWriteFails_RollsBack()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        Directory.CreateDirectory(Path.Combine(_roaming, ConfigFolders.SettingsFileName));

        var result = await SetConfigLocationAsync(ConfigLocation.Roaming);

        Assert.Equal(ConfigLocationChange.SaveFailed, result);
        Assert.Equal(ConfigLocation.Auto, Settings!.StartUp!.ConfigLocation);
        Assert.Equal(_local, ConfigFolders.Current);
        foreach (var name in ConfigFolders.KnownFileNames)
        {
            Assert.True(File.Exists(Path.Combine(_local, name)), name);
        }
    }

    [Fact]
    public async Task SetConfigLocationAsync_EmptySourceFile_DoesNotOverwriteTarget()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        File.WriteAllText(Path.Combine(_local, "Favorites.json"), "");
        File.WriteAllText(Path.Combine(_roaming, "Favorites.json"), "[1]");

        await SetConfigLocationAsync(ConfigLocation.Roaming);

        Assert.Equal("[1]", File.ReadAllText(Path.Combine(_roaming, "Favorites.json")));
    }

    [Fact]
    public async Task SetConfigLocationAsync_MoveFails_ReturnsMoveIncompleteAndUsesNewFolder()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        Assert.SkipWhen(OperatingSystem.IsLinux(), "Linux does not stop others from using a file that is open");

        ConfigLocationChange result;
        using (new FileStream(Path.Combine(_local, "FileHistory.json"), FileMode.Open, FileAccess.Read,
                   FileShare.None))
        {
            result = await SetConfigLocationAsync(ConfigLocation.Roaming);
        }

        Assert.Equal(ConfigLocationChange.MoveIncomplete, result);
        Assert.Equal(_roaming, ConfigFolders.Current);
        Assert.True(File.Exists(Path.Combine(_roaming, ConfigFolders.SettingsFileName)));
    }

    [Fact]
    public async Task SetConfigLocationAsync_SaveQueuedBehindSwitch_LandsInNewFolder()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        FavoritesManager.Initialize();
        var favoriteFolder = Path.Combine(_root, "favorite");
        Directory.CreateDirectory(favoriteFolder);
        await FavoritesManager.AddAsync(favoriteFolder);

        await ConfigFolders.Gate.WaitAsync(TestContext.Current.CancellationToken);
        Task<ConfigLocationChange> sw;
        Task fav;
        bool queued;
        try
        {
            // Both are started while the gate is held, so the switch is first in the queue
            sw = SetConfigLocationAsync(ConfigLocation.Roaming);
            fav = FavoritesManager.SaveToFileAsync();
            queued = !(sw.IsCompleted || fav.IsCompleted);
        }
        finally
        {
            ConfigFolders.Gate.Release();
        }

        await Task.WhenAll(sw, fav);
        Assert.True(queued);

        Assert.Contains("favorite", File.ReadAllText(Path.Combine(_roaming, "Favorites.json")));
        Assert.False(File.Exists(Path.Combine(_local, "Favorites.json")));
    }

    [Fact]
    public async Task SaveSettingsAsync_ModeDisagreesWithFolder_MovesToMatch()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        var settings = GetDefaults();
        settings.StartUp!.ConfigLocation = ConfigLocation.Roaming;
        File.WriteAllText(Path.Combine(_local, ConfigFolders.SettingsFileName),
            JsonSerializer.Serialize(settings, SettingsGenerationContext.Default.AppSettings));
        LoadSettings();
        Assert.Equal(_local, ConfigFolders.Current);

        Assert.True(await SaveSettingsAsync());

        foreach (var name in ConfigFolders.KnownFileNames)
        {
            Assert.True(File.Exists(Path.Combine(_roaming, name)), name);
            Assert.False(File.Exists(Path.Combine(_local, name)), name);
        }

        Assert.Equal(_roaming, ConfigFolders.Current);
    }

    private static Task<bool> SaveResizeAsync() => ConfigFileManager.SaveAsync(new ResizeWindowConfig(),
        new ResizeWindowConfig.ResizeWindowProperties(), typeof(ResizeWindowConfig.ResizeWindowProperties),
        RememberedWindowGenerationContext.Default);

    /// <summary>
    /// Denies the current user creating files and folders in <paramref name="directory" />, so it is not writable
    /// while the files in it can still be moved out. Dispose the result to allow it again.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static IDisposable DenyCreatingFiles(string directory)
    {
        var info = new DirectoryInfo(directory);
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,
            FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories, AccessControlType.Deny);
        var security = info.GetAccessControl();
        security.AddAccessRule(rule);
        info.SetAccessControl(security);
        return new Restore(() =>
        {
            var current = info.GetAccessControl();
            current.RemoveAccessRule(rule);
            info.SetAccessControl(current);
        });
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }

    [Fact]
    public async Task SaveAsync_AutoAndTargetUnwritable_FallsBackAndMovesEverything()
    {
        if (!OperatingSystem.IsWindows()) { return; }
        Assert.Equal(ConfigLocation.Auto, Settings!.StartUp!.ConfigLocation);
        // A new file has to be created, which the deny rule blocks; the seeded files stay in _local
        File.Delete(Path.Combine(_local, "ResizeWindow.json"));

        bool saved;
        using (DenyCreatingFiles(_local))
        {
            Assert.False(FileHelper.IsDirectoryWritable(_local));
            saved = await SaveResizeAsync();
        }

        Assert.True(saved);
        Assert.Equal(_roaming, ConfigFolders.Current);
        Assert.True(File.Exists(Path.Combine(_roaming, "ResizeWindow.json")));
        Assert.True(File.Exists(Path.Combine(_roaming, "keybindings.json")));
        Assert.True(File.Exists(Path.Combine(_roaming, ConfigFolders.SettingsFileName)));
        Assert.False(File.Exists(Path.Combine(_local, "keybindings.json")));
    }

    /// <summary>
    /// A file that is there could still be written into, but not without the risk of cutting it off, so the save moves
    /// the config files as it does for a file that is not there yet.
    /// </summary>
    [Fact]
    public async Task SaveAsync_AutoAndFolderUnwritableWithTheFileThere_FallsBackAndMovesEverything()
    {
        if (!OperatingSystem.IsWindows()) { return; }
        Assert.Equal(ConfigLocation.Auto, Settings!.StartUp!.ConfigLocation);

        bool saved;
        using (DenyCreatingFiles(_local))
        {
            Assert.False(FileHelper.IsDirectoryWritable(_local));
            saved = await SaveResizeAsync();
        }

        Assert.True(saved);
        Assert.Equal(_roaming, ConfigFolders.Current);
        Assert.NotEqual(ContentFor("ResizeWindow.json"),
            File.ReadAllText(Path.Combine(_roaming, "ResizeWindow.json")));
        Assert.Equal(ContentFor("keybindings.json"), File.ReadAllText(Path.Combine(_roaming, "keybindings.json")));
        Assert.Empty(Directory.GetFiles(_local));
        Assert.Equal(ConfigFolders.KnownFileNames.Count, Directory.GetFiles(_roaming).Length);
    }

    [Fact]
    public async Task SaveAsync_AutoFallbackRetryFailsAfterMove_KeepsNewFolder()
    {
        // The files were moved, so the new folder is where they are now; going back would point at an empty folder
        if (!OperatingSystem.IsWindows()) { return; }
        File.Delete(Path.Combine(_local, "ResizeWindow.json"));
        Directory.CreateDirectory(Path.Combine(_roaming, "ResizeWindow.json"));

        bool saved;
        using (DenyCreatingFiles(_local))
        {
            saved = await SaveResizeAsync();
        }

        Assert.False(saved);
        Assert.Equal(_roaming, ConfigFolders.Current);
        Assert.True(File.Exists(Path.Combine(_roaming, "keybindings.json")));
        Assert.True(File.Exists(Path.Combine(_roaming, ConfigFolders.SettingsFileName)));
    }

    [Fact]
    public async Task SaveAsync_AutoFallbackMovesNothingAndRetryFails_RestoresFolder()
    {
        if (!OperatingSystem.IsWindows()) { return; }
        // The roaming folder cannot be created, so nothing moves and the files stay in _local
        ConfigFolders.UseRoots(_local, _unwritable);
        ConfigFolders.SetCurrent(_local);
        File.Delete(Path.Combine(_local, "ResizeWindow.json"));

        bool saved;
        using (DenyCreatingFiles(_local))
        {
            saved = await SaveResizeAsync();
        }

        Assert.False(saved);
        Assert.Equal(_local, ConfigFolders.Current);
        Assert.True(File.Exists(Path.Combine(_local, "keybindings.json")));
    }

    [Fact]
    public async Task SaveAsync_AutoAndTransientWriteFailure_DoesNotMove()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        Assert.Equal(ConfigLocation.Auto, Settings!.StartUp!.ConfigLocation);
        var resizePath = Path.Combine(_local, "ResizeWindow.json");
        File.Delete(resizePath);
        Directory.CreateDirectory(resizePath);

        Assert.False(await SaveResizeAsync());

        Assert.Equal(_local, ConfigFolders.Current);
        Assert.True(File.Exists(Path.Combine(_local, "keybindings.json")));
        Assert.Empty(Directory.GetFiles(_roaming));
    }

    [Fact]
    public async Task SaveAsync_AutoInRoamingAndTransientWriteFailure_DoesNotMoveToLocal()
    {
        // Auto picks the writable local folder, so a failure in roaming must not be taken as roaming being unusable
        if (OperatingSystem.IsMacOS()) { return; }
        foreach (var file in Directory.GetFiles(_local))
        {
            File.Delete(file);
        }

        Seed(_roaming);
        ConfigFolders.SetCurrent(_roaming);
        var resizePath = Path.Combine(_roaming, "ResizeWindow.json");
        File.Delete(resizePath);
        Directory.CreateDirectory(resizePath);

        Assert.False(await SaveResizeAsync());

        Assert.Equal(_roaming, ConfigFolders.Current);
        Assert.True(File.Exists(Path.Combine(_roaming, "keybindings.json")));
        Assert.Empty(Directory.GetFiles(_local));
    }

    [Fact]
    public async Task ResetDefaultsAsync_RoamingMode_KeepsModeAndLanguageAfterReload()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
            var defaultLooping = GetDefaults().UIProperties!.Looping;

            Assert.Equal(ConfigLocationChange.Changed, await SetConfigLocationAsync(ConfigLocation.Roaming));
            Settings!.UIProperties!.Looping = !defaultLooping;
            Settings.UIProperties.UserLanguage = "en";
            Assert.True(await SaveSettingsAsync());

            await ResetDefaultsAsync();
            LoadSettings();

            Assert.Equal(ConfigLocation.Roaming, Settings!.StartUp!.ConfigLocation);
            Assert.Equal(defaultLooping, Settings.UIProperties!.Looping);
            Assert.StartsWith("de", Settings.UIProperties.UserLanguage);
            Assert.Equal(_roaming, ConfigFolders.Current);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }

    [Fact]
    public async Task ResetDefaultsAsync_RoamingMode_FollowsTheSystemThemeAndAccentAfterReload()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        Assert.Equal(ConfigLocationChange.Changed, await SetConfigLocationAsync(ConfigLocation.Roaming));
        Settings!.Theme!.UseSystemTheme = false;
        Settings.Theme.UseSystemAccent = false;
        Assert.True(await SaveSettingsAsync());

        await ResetDefaultsAsync();
        LoadSettings();

        Assert.True(Settings!.Theme!.UseSystemTheme);
        Assert.True(Settings.Theme.UseSystemAccent);
    }

    [Fact]
    public async Task ResetDefaultsAsync_AutoMode_DeletesSettingsFile()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        var folder = LoadAuto();

        await ResetDefaultsAsync();

        Assert.False(File.Exists(Path.Combine(folder, ConfigFolders.SettingsFileName)));
    }

    [Fact]
    public async Task ResetDefaultsAsync_AutoModeWithATemporaryFileLeftByACrash_DeletesItToo()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        var folder = LoadAuto();
        var settings = Path.Combine(folder, ConfigFolders.SettingsFileName);
        File.Copy(settings, AtomicFile.TempPathFor(settings));

        await ResetDefaultsAsync();

        Assert.DoesNotContain(Directory.GetFiles(folder),
            file => Path.GetFileName(file).StartsWith(ConfigFolders.SettingsFileName, StringComparison.Ordinal));
        Assert.False(LoadSettings());
    }

    [Fact]
    public async Task ResetDefaultsAsync_AutoModeWithStaleOtherCopy_WritesDefaultsInsteadOfDeleting()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        var folder = LoadAuto();
        var stale = Path.Combine(ConfigFolders.OtherFolder, ConfigFolders.SettingsFileName);
        File.WriteAllText(stale, JsonSerializer.Serialize(GetDefaults(), SettingsGenerationContext.Default.AppSettings));
        File.SetLastWriteTimeUtc(stale, DateTime.UtcNow.AddDays(-1));
        File.SetLastWriteTimeUtc(Path.Combine(folder, ConfigFolders.SettingsFileName), DateTime.UtcNow.AddHours(-1));

        await ResetDefaultsAsync();

        Assert.True(File.Exists(Path.Combine(folder, ConfigFolders.SettingsFileName)));
        Assert.Equal(folder, ConfigFolders.ResolveAtStartup());
    }

    [Fact]
    public async Task ResetDefaultsAsync_AutoModeInRoamingWithLocalWritable_WritesDefaultsInsteadOfDeleting()
    {
        // Auto picks the writable local folder for a new file, so deleting the roaming one would strand the rest
        if (OperatingSystem.IsMacOS()) { return; }
        Assert.SkipWhen(OperatingSystem.IsLinux(), "On Linux Auto picks the roaming folder for a new file too");
        ClearFiles(_local);
        Seed(_roaming);
        LoadSettings();
        Assert.Equal(_roaming, ConfigFolders.Current);

        await ResetDefaultsAsync();

        Assert.True(File.Exists(Path.Combine(_roaming, ConfigFolders.SettingsFileName)));
        Assert.Equal(_roaming, ConfigFolders.ResolveAtStartup());
    }

    private static void ClearFiles(string dir)
    {
        foreach (var file in Directory.GetFiles(dir))
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void LoadSettings_SettingsOnlyInRoamingAndOtherFilesLocal_AdoptsMissingFiles()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        ClearFiles(_local);
        File.WriteAllText(Path.Combine(_roaming, ConfigFolders.SettingsFileName),
            JsonSerializer.Serialize(GetDefaults(), SettingsGenerationContext.Default.AppSettings));
        File.WriteAllText(Path.Combine(_local, "keybindings.json"), ContentFor("keybindings.json"));
        File.WriteAllText(Path.Combine(_local, "Favorites.json"), ContentFor("Favorites.json"));
        // An empty copy in the folder in use is replaced too
        File.WriteAllText(Path.Combine(_roaming, "FileHistory.json"), "");
        File.WriteAllText(Path.Combine(_local, "FileHistory.json"), ContentFor("FileHistory.json"));

        Assert.True(LoadSettings());

        Assert.Equal(_roaming, ConfigFolders.Current);
        foreach (var name in new[] { "keybindings.json", "Favorites.json", "FileHistory.json" })
        {
            Assert.Equal(ContentFor(name), File.ReadAllText(Path.Combine(_roaming, name)));
            // Linux moves them, since Auto never goes back to the program's folder there
            Assert.Equal(!OperatingSystem.IsLinux(), File.Exists(Path.Combine(_local, name)));
        }

        Assert.False(File.Exists(Path.Combine(_roaming, "ResizeWindow.json")));
    }

    [Fact]
    public void LoadSettings_FileInBothFolders_KeepsCurrentCopy()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        File.WriteAllText(Path.Combine(_roaming, "keybindings.json"), "{\"other\":1}");
        StayInProgramFolder();

        LoadSettings();

        Assert.Equal(_local, ConfigFolders.Current);
        Assert.Equal(ContentFor("keybindings.json"), File.ReadAllText(Path.Combine(_local, "keybindings.json")));
        Assert.Equal("{\"other\":1}", File.ReadAllText(Path.Combine(_roaming, "keybindings.json")));
    }

    [Fact]
    public void LoadSettings_OtherCopyEmpty_DoesNotAdopt()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        File.Delete(Path.Combine(_local, "Favorites.json"));
        File.WriteAllText(Path.Combine(_roaming, "Favorites.json"), "");
        StayInProgramFolder();

        LoadSettings();

        Assert.Equal(_local, ConfigFolders.Current);
        Assert.False(File.Exists(Path.Combine(_local, "Favorites.json")));
        Assert.True(File.Exists(Path.Combine(_roaming, "Favorites.json")));
    }

    [Fact]
    public async Task SaveSettingsAsync_SettingsFileMovedByAnotherInstance_FollowsToOtherFolder()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        Assert.Equal(_local, ConfigFolders.Current);

        // Another instance switched to Roaming: its settings file is in roaming and the local one is gone
        var other = GetDefaults();
        other.StartUp!.ConfigLocation = ConfigLocation.Roaming;
        File.WriteAllText(Path.Combine(_roaming, ConfigFolders.SettingsFileName),
            JsonSerializer.Serialize(other, SettingsGenerationContext.Default.AppSettings));
        File.Delete(Path.Combine(_local, ConfigFolders.SettingsFileName));

        Assert.True(await SaveSettingsAsync());

        Assert.Equal(_roaming, ConfigFolders.Current);
        Assert.Equal(ConfigLocation.Roaming, Settings!.StartUp!.ConfigLocation);
        Assert.Equal(ConfigLocation.Roaming, ReadMode(_roaming));
        Assert.False(File.Exists(Path.Combine(_local, ConfigFolders.SettingsFileName)));
    }

    [Fact]
    public void AppSettings_ConfigLocationRoaming_SerializesAsNumber()
    {
        var settings = GetDefaults();
        settings.StartUp!.ConfigLocation = ConfigLocation.Roaming;

        var json = JsonSerializer.Serialize(settings, SettingsGenerationContext.Default.AppSettings);

        Assert.Contains("\"ConfigLocation\": 2", json);
    }
}
