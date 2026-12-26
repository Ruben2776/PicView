using System.Text.Json;
using PicView.Core.Config;
using PicView.Core.Config.ConfigFileManagement;
using PicView.Core.Favorites;
using PicView.Core.FileHandling;
using PicView.Core.Keybindings;

namespace PicView.Tests.Config;

[Collection("Sequential")]
public class ConfigFoldersTests : IDisposable
{
    private readonly string _root;
    private readonly string _local;
    private readonly string _roaming;
    private readonly string _unwritable;

    public ConfigFoldersTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"PicView_ConfigFolders_{Guid.NewGuid():N}");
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
    }

    public void Dispose()
    {
        ConfigFolders.ResetRoots();
        try
        {
            Directory.Delete(_root, true);
        }
        catch
        {
            // Best effort cleanup
        }
    }

    private static void Seed(string dir, string name, string content, DateTime writeUtc)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name);
        File.WriteAllText(path, content);
        File.SetLastWriteTimeUtc(path, writeUtc);
    }

    [Fact]
    public void ResolveAtStartup_OnlyLocalHasSettings_ReturnsLocal()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        Seed(_local, ConfigFolders.SettingsFileName, "{}", DateTime.UtcNow);

        Assert.Equal(_local, ConfigFolders.ResolveAtStartup());
        Assert.Equal(_local, ConfigFolders.Current);
    }

    [Fact]
    public void ResolveAtStartup_OnlyRoamingHasSettings_ReturnsRoaming()
    {
        Seed(_roaming, ConfigFolders.SettingsFileName, "{}", DateTime.UtcNow);

        Assert.Equal(_roaming, ConfigFolders.ResolveAtStartup());
    }

    [Fact]
    public void ResolveAtStartup_BothHaveSettings_NewerWins()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        Seed(_local, ConfigFolders.SettingsFileName, "{}", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Seed(_roaming, ConfigFolders.SettingsFileName, "{}", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(_roaming, ConfigFolders.ResolveAtStartup());

        Seed(_local, ConfigFolders.SettingsFileName, "{}", new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(_local, ConfigFolders.ResolveAtStartup());
    }

    [Fact]
    public void ResolveAtStartup_NewerFileIsEmpty_OlderNonEmptyWins()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        Seed(_local, ConfigFolders.SettingsFileName, "{}", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Seed(_roaming, ConfigFolders.SettingsFileName, "", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.Equal(_local, ConfigFolders.ResolveAtStartup());
    }

    [Fact]
    public void ResolveAtStartup_NeitherHasSettings_LocalWritable_ReturnsLocal()
    {
        if (OperatingSystem.IsMacOS()) { return; }

        // On Linux a new install keeps its settings in the user's folder, also where the program's can be written
        Assert.Equal(OperatingSystem.IsLinux() ? _roaming : _local, ConfigFolders.ResolveAtStartup());
    }

    [Fact]
    public void ResolveAtStartup_NeitherHasSettings_LocalNotWritable_ReturnsRoaming()
    {
        ConfigFolders.UseRoots(_unwritable, _roaming);

        Assert.Equal(_roaming, ConfigFolders.ResolveAtStartup());
    }

    [Fact]
    public void ResolveAtStartup_DoesNotCreateAnyFile()
    {
        ConfigFolders.ResolveAtStartup();

        Assert.Empty(Directory.EnumerateFiles(_local, "*", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFiles(_roaming, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void IsDirectoryWritable_WritableFolder_LeavesNoFileBehind()
    {
        var dir = Path.Combine(_root, "probe");

        Assert.True(FileHelper.IsDirectoryWritable(dir));
        Assert.Empty(Directory.EnumerateFileSystemEntries(dir));
    }

    [Fact]
    public void IsDirectoryWritable_PathUnderAFile_ReturnsFalse()
    {
        Assert.False(FileHelper.IsDirectoryWritable(_unwritable));
    }

    [Fact]
    public void FolderFor_Portable_ReturnsLocalEvenIfNotWritable()
    {
        if (OperatingSystem.IsMacOS()) { return; }
        ConfigFolders.UseRoots(_unwritable, _roaming);

        Assert.Equal(_unwritable, ConfigFolders.FolderFor(ConfigLocation.Portable));
    }

    private const string OnlyLinux = "Only Linux keeps Auto's settings in the user's folder";

    private void SeedLocalSettings(ConfigLocation mode, DateTime writeUtc)
    {
        var settings = GetDefaults();
        settings.StartUp!.ConfigLocation = mode;
        settings.WindowProperties!.Width = 1234;
        Seed(_local, ConfigFolders.SettingsFileName,
            JsonSerializer.Serialize(settings, SettingsGenerationContext.Default.AppSettings), writeUtc);
    }

    [Fact]
    public void LoadSettings_NewInstallOnLinux_UsesTheUserFolder()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), OnlyLinux);

        Assert.False(LoadSettings());

        Assert.Equal(_roaming, ConfigFolders.Current);
        Assert.Equal(_roaming, ConfigFolders.FolderFor(ConfigLocation.Auto));
    }

    [Fact]
    public void LoadSettings_AutoInTheProgramFolderOnLinux_MovesEverythingToTheUserFolder()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), OnlyLinux);
        var written = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        SeedLocalSettings(ConfigLocation.Auto, written);
        Seed(_local, "FileHistory.json", "history", written);
        Seed(_local, "Favorites.json.tmp", "[\"cut o", written);

        Assert.True(LoadSettings());

        Assert.Equal(1234, Settings!.WindowProperties!.Width);
        Assert.Equal(_roaming, ConfigFolders.Current);
        Assert.Equal("history", File.ReadAllText(Path.Combine(_roaming, "FileHistory.json")));
        Assert.True(File.Exists(Path.Combine(_roaming, ConfigFolders.SettingsFileName)));
        Assert.Empty(Directory.GetFiles(_local));
        Assert.True(LoadSettings());
        Assert.Equal(1234, Settings!.WindowProperties!.Width);
    }

    [Fact]
    public void LoadSettings_PortableOnLinux_StaysInTheProgramFolder()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), OnlyLinux);
        SeedLocalSettings(ConfigLocation.Portable, DateTime.UtcNow);
        Seed(_local, "FileHistory.json", "history", DateTime.UtcNow);

        Assert.True(LoadSettings());

        Assert.Equal(_local, ConfigFolders.Current);
        Assert.Empty(Directory.GetFiles(_roaming));
        Assert.Equal("history", File.ReadAllText(Path.Combine(_local, "FileHistory.json")));
    }

    [Fact]
    public async Task LoadSettings_ReadOnlyProgramFolderOnLinux_CopiesAndKeepsWorking()
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Skip(OnlyLinux);
            return;
        }

        SeedLocalSettings(ConfigLocation.Auto, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var mode = File.GetUnixFileMode(_local);
        File.SetUnixFileMode(_local, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Assert.SkipWhen(FileHelper.IsDirectoryWritable(_local), "The administrator may write everywhere");

            Assert.True(LoadSettings());
            Assert.Equal(1234, Settings!.WindowProperties!.Width);
            Settings.WindowProperties.Width = 4321;
            Assert.True(await SaveSettingsAsync());

            Assert.True(LoadSettings());
            Assert.Equal(4321, Settings!.WindowProperties!.Width);
            Assert.Equal(_roaming, ConfigFolders.Current);
        }
        finally
        {
            File.SetUnixFileMode(_local, mode);
        }
    }

    [Theory]
    [InlineData(null, 0, "program")]
    [InlineData("user", -1, "program")]
    [InlineData("", 1, "program")]
    [InlineData("user", 1, "user")]
    [InlineData("user", 0, "user")]
    public void MoveToUserFolder_KeepsTheNewerFile(string? existing, int daysNewer, string expected)
    {
        var written = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        Seed(_local, "FileHistory.json", "program", written);
        if (existing is not null)
        {
            Seed(_roaming, "FileHistory.json", existing, written.AddDays(daysNewer));
        }

        ConfigFolders.MoveToUserFolder(_local, _roaming);

        Assert.Equal(expected, File.ReadAllText(Path.Combine(_roaming, "FileHistory.json")));
        // What was not moved stays where it was
        Assert.Equal(expected is "user", File.Exists(Path.Combine(_local, "FileHistory.json")));
        Assert.Equal(expected is "user" ? written.AddDays(daysNewer) : written,
            File.GetLastWriteTimeUtc(Path.Combine(_roaming, "FileHistory.json")));
    }

    [Fact]
    public void MoveToUserFolder_AnEmptyOrUnknownFile_IsLeftAlone()
    {
        Seed(_local, "FileHistory.json", "", DateTime.UtcNow);
        Seed(_local, "notes.json", "mine", DateTime.UtcNow);

        ConfigFolders.MoveToUserFolder(_local, _roaming);

        Assert.Empty(Directory.GetFiles(_roaming));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_local, "notes.json")));
    }

    [Fact]
    public void UserFolder_BeforeTheHomeHasAnySettings_IsStillInTheHome()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), OnlyLinux);
        var before = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        var home = Path.Combine(_root, "new-home", ".config");
        try
        {
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", home);

            Assert.Equal(Path.Combine(home, "Ruben2776", "PicView", "Config"), ConfigFolders.UserFolder());
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", before);
        }
    }

    [Fact]
    public void AppSettings_WithoutConfigLocation_DeserializesAsAuto()
    {
        var loaded = JsonSerializer.Deserialize("{}", SettingsGenerationContext.Default.AppSettings);

        var settings = EnsureSettings(loaded!);

        Assert.Equal(ConfigLocation.Auto, settings.StartUp!.ConfigLocation);
    }
}
