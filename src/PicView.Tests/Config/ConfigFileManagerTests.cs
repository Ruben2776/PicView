using PicView.Core.Config;
using PicView.Core.Config.ConfigFileManagement;
using PicView.Core.Favorites;
using PicView.Core.FileHandling;
using PicView.Core.Keybindings;

namespace PicView.Tests.Config;

[Collection("Sequential")]
public class ConfigFileManagerTests : IDisposable
{
    private readonly string _root;
    private readonly string _local;
    private readonly string _roaming;

    public ConfigFileManagerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"PicView_ConfigFileManager_{Guid.NewGuid():N}");
        _local = Path.Combine(_root, "local");
        _roaming = Path.Combine(_root, "roaming");
        Directory.CreateDirectory(_local);
        Directory.CreateDirectory(_roaming);

        ConfigFolders.UseRoots(_local, _roaming);
        KeybindingFunctions.ResetConfiguration();
        FavoritesManager.Initialize();
        SetDefaults();
        ConfigFolders.SetCurrent(_local);
    }

    public void Dispose()
    {
        ConfigFolders.ResetRoots();
        KeybindingFunctions.ResetConfiguration();
        try
        {
            Directory.Delete(_root, true);
        }
        catch
        {
            // Best effort cleanup
        }
    }

    private static Task<bool> SaveResizeAsync() => ConfigFileManager.SaveAsync(new ResizeWindowConfig(),
        new ResizeWindowConfig.ResizeWindowProperties(), typeof(ResizeWindowConfig.ResizeWindowProperties),
        RememberedWindowGenerationContext.Default);

    [Fact]
    public async Task SaveAsync_WritesIntoCurrentFolder()
    {
        Assert.True(await SaveResizeAsync());

        Assert.True(File.Exists(Path.Combine(_local, "ResizeWindow.json")));
    }

    [Fact]
    public async Task SaveAsync_CurrentFolderMissing_CreatesIt()
    {
        var missing = Path.Combine(_root, "new");
        ConfigFolders.SetCurrent(missing);

        Assert.True(await SaveResizeAsync());

        Assert.True(File.Exists(Path.Combine(missing, "ResizeWindow.json")));
    }

    [Fact]
    public async Task SaveAsync_RoamingModeAndTargetUnwritable_ReturnsFalseAndKeepsFolder()
    {
        Settings!.StartUp.ConfigLocation = ConfigLocation.Roaming;
        Directory.CreateDirectory(Path.Combine(_local, "ResizeWindow.json"));

        Assert.False(await SaveResizeAsync());

        Assert.Equal(_local, ConfigFolders.Current);
    }

    /// <summary>
    /// The old file keeps its contents under its other name only when the save replaces it. A save that writes into
    /// the old file cuts it off first, and a crash at that moment leaves it cut off.
    /// </summary>
    [Fact]
    public async Task SaveAsync_ExistingFile_IsReplacedRatherThanWrittenInto()
    {
        var path = Path.Combine(_local, "ResizeWindow.json");
        var otherName = Path.Combine(_root, "other name.json");
        File.WriteAllText(path, "old");
        File.CreateHardLink(otherName, path);

        Assert.True(await SaveResizeAsync());

        Assert.StartsWith("{", File.ReadAllText(path));
        Assert.Equal("old", File.ReadAllText(otherName));
        Assert.Equal([path], Directory.GetFiles(_local));
    }

    /// <inheritdoc cref="SaveAsync_ExistingFile_IsReplacedRatherThanWrittenInto" />
    [Fact]
    public async Task WriteTextAsync_ExistingFile_IsReplacedRatherThanWrittenInto()
    {
        var path = Path.Combine(_local, "keybindings.json");
        var otherName = Path.Combine(_root, "other name.json");
        File.WriteAllText(path, "old");
        File.CreateHardLink(otherName, path);

        Assert.True(await ConfigFileManager.WriteTextAsync(new ConfigFile("keybindings.json"), "{}"));

        Assert.Equal("{}", File.ReadAllText(path));
        Assert.Equal("old", File.ReadAllText(otherName));
        Assert.Equal([path], Directory.GetFiles(_local));
    }

    [Fact]
    public async Task SaveAsync_AutoAndFileStaysLocked_ReturnsFalseAndMovesNothing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace a file that is open elsewhere");
        Assert.Equal(ConfigLocation.Auto, Settings!.StartUp!.ConfigLocation);
        var path = Path.Combine(_local, "ResizeWindow.json");
        File.WriteAllText(path, "old");

        await using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(await SaveResizeAsync());
        }

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal(_local, ConfigFolders.Current);
        Assert.Equal([path], Directory.GetFiles(_local));
        Assert.Empty(Directory.GetFiles(_roaming));
    }

    [Fact]
    public async Task LoadSettings_OnlyATemporaryFileLeftByACrash_IsAFirstRunAndTheNextSaveClearsIt()
    {
        var folder = ConfigFolders.FolderFor(ConfigLocation.Auto);
        var path = Path.Combine(folder, ConfigFolders.SettingsFileName);
        File.WriteAllText(AtomicFile.TempPathFor(path), "{\"cut off\":");

        Assert.False(LoadSettings());
        Assert.True(await SaveSettingsAsync());

        Assert.Equal([path], Directory.GetFiles(folder));
        Assert.True(LoadSettings());
    }

    [Fact]
    public void LoadSettings_NoFileAnywhere_CreatesNoFile()
    {
        Assert.False(LoadSettings());

        Assert.Empty(Directory.GetFiles(_local));
        Assert.Empty(Directory.GetFiles(_roaming));
    }

    [Fact]
    public async Task KeybindingsSave_UsesCurrentFolder()
    {
        await KeybindingFunctions.SaveKeyBindingsFile("{}");

        Assert.True(File.Exists(Path.Combine(_local, "keybindings.json")));
    }

    [Fact]
    public void FilePath_AfterSetCurrent_FollowsNewFolder()
    {
        ConfigFolders.SetCurrent(_roaming);

        Assert.Equal(Path.Combine(_roaming, "UserSettings.json"), new SettingsConfiguration().FilePath);
    }
}
