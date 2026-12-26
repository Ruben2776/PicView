#if LINUX
using PicView.Core.FileAssociations;
using PicView.Core.Linux.FileAssociation;

namespace PicView.Tests.PlatformTests;

[Collection("Sequential")]
public class LinuxFileAssociationTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), $"PicView.LinuxFileAssociationTests.{Guid.NewGuid():N}");

    private readonly string _dataHome;
    private readonly string _configHome;
    private readonly string _dataDirs;
    private readonly string _configDirs;

    private readonly string? _originalDataHome;
    private readonly string? _originalConfigHome;
    private readonly string? _originalDataDirs;
    private readonly string? _originalConfigDirs;

    public LinuxFileAssociationTests()
    {
        _dataHome = Path.Combine(_directory, "data");
        _configHome = Path.Combine(_directory, "config");
        _dataDirs = Path.Combine(_directory, "system-data");
        _configDirs = Path.Combine(_directory, "system-config");
        Directory.CreateDirectory(_dataHome);
        Directory.CreateDirectory(_configHome);
        Directory.CreateDirectory(_dataDirs);
        Directory.CreateDirectory(_configDirs);

        _originalDataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        _originalConfigHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        _originalDataDirs = Environment.GetEnvironmentVariable("XDG_DATA_DIRS");
        _originalConfigDirs = Environment.GetEnvironmentVariable("XDG_CONFIG_DIRS");
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", _dataHome);
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", _configHome);
        Environment.SetEnvironmentVariable("XDG_DATA_DIRS", _dataDirs);
        Environment.SetEnvironmentVariable("XDG_CONFIG_DIRS", _configDirs);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", _originalDataHome);
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", _originalConfigHome);
        Environment.SetEnvironmentVariable("XDG_DATA_DIRS", _originalDataDirs);
        Environment.SetEnvironmentVariable("XDG_CONFIG_DIRS", _originalConfigDirs);
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (Exception)
        {
            // Leftover temp files should not fail the test run.
        }
    }

    private string DesktopEntryPath() => Path.Combine(_dataHome, "applications", "picview.desktop");

    private string MimeAppsPath() => Path.Combine(_configHome, "mimeapps.list");

    private string SystemDesktopEntryPath() => Path.Combine(_dataDirs, "applications", "picview.desktop");

    [Theory]
    [InlineData(".png", "image/png")]
    [InlineData("png", "image/png")]
    [InlineData("PNG", "image/png")]
    [InlineData(".JPG", "image/jpeg")]
    [InlineData(".svgz", "image/svg+xml-compressed")]
    [InlineData(".cr2", "image/x-canon-cr2")]
    [InlineData(".cb7", "application/x-cb7")]
    public void TryGetMimeType_NormalizesCaseAndLeadingDot(string extension, string expected)
    {
        Assert.True(LinuxFileAssociation.TryGetMimeType(extension, out var mimeType));
        Assert.Equal(expected, mimeType);
    }

    [Theory]
    [InlineData(".unknown")]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("   ")]
    public void TryGetMimeType_RejectsUnsupportedExtensions(string extension)
    {
        Assert.False(LinuxFileAssociation.TryGetMimeType(extension, out _));
    }

    [Theory]
    [InlineData("/opt/picview/PicView", "/opt/picview/PicView")]
    [InlineData("/home/user/My Apps/PicView", "\"/home/user/My Apps/PicView\"")]
    [InlineData("/opt/Pic$View\"x", "\"/opt/Pic\\$View\\\"x\"")]
    [InlineData("/opt/100%view", "/opt/100%%view")]
    [InlineData("/opt/a b$c", "\"/opt/a b\\$c\"")]
    public void QuoteExecArgument_QuotesAndEscapesReservedCharacters(string argument, string expected)
    {
        Assert.Equal(expected, LinuxFileAssociation.QuoteExecArgument(argument));
    }

    [Fact]
    public void Register_WritesDesktopEntryAndMimeAppsList()
    {
        Assert.True(LinuxFileAssociation.Register(".png", "Portable Network Graphics"));

        var desktopEntry = File.ReadAllLines(DesktopEntryPath());
        Assert.Contains("[Desktop Entry]", desktopEntry);
        Assert.Contains("Type=Application", desktopEntry);
        Assert.Contains("Name=PicView", desktopEntry);
        Assert.Contains(desktopEntry,
            line => line.StartsWith("Exec=", StringComparison.Ordinal) && line.EndsWith(" %F", StringComparison.Ordinal));
        Assert.Contains("MimeType=image/png;", desktopEntry);

        var mimeApps = File.ReadAllLines(MimeAppsPath());
        Assert.Contains("[Default Applications]", mimeApps);
        Assert.Contains("[Added Associations]", mimeApps);
        Assert.Equal(2, mimeApps.Count(line => line == "image/png=picview.desktop;"));

        Assert.True(LinuxFileAssociation.IsAssociated(".png"));
        Assert.False(LinuxFileAssociation.IsAssociated(".jpg"));
    }

    [Fact]
    public void Register_IsIdempotentAndAccumulatesMimeTypes()
    {
        Assert.True(LinuxFileAssociation.Register(".png", "PNG"));
        Assert.True(LinuxFileAssociation.Register(".jpg", "JPEG"));
        Assert.True(LinuxFileAssociation.Register(".png", "PNG"));

        var desktopEntry = File.ReadAllLines(DesktopEntryPath());
        var mimeLine = Assert.Single(desktopEntry, line => line.StartsWith("MimeType=", StringComparison.Ordinal));
        Assert.Equal("MimeType=image/png;image/jpeg;", mimeLine);

        var mimeApps = File.ReadAllLines(MimeAppsPath());
        Assert.Equal(2, mimeApps.Count(line => line == "image/png=picview.desktop;"));
        Assert.Equal(2, mimeApps.Count(line => line == "image/jpeg=picview.desktop;"));
        Assert.True(LinuxFileAssociation.IsAssociated(".jpg"));
    }

    [Fact]
    public void RegisterAndUnregister_PreserveOtherMimeAppsEntries()
    {
        File.WriteAllText(MimeAppsPath(), """
            [Default Applications]
            image/png=eog.desktop;gimp.desktop;
            text/plain=gedit.desktop;

            [Added Associations]
            image/png=eog.desktop;
            text/plain=gedit.desktop;

            [Removed Associations]
            image/png=blocked.desktop;
            """.Replace("\r\n", "\n", StringComparison.Ordinal));

        Assert.True(LinuxFileAssociation.Register("png", "PNG"));

        var lines = File.ReadAllLines(MimeAppsPath());
        Assert.Contains("image/png=picview.desktop;eog.desktop;gimp.desktop;", lines);
        Assert.Contains("image/png=picview.desktop;eog.desktop;", lines);
        Assert.Contains("image/png=blocked.desktop;", lines);
        Assert.Equal(2, lines.Count(line => line.StartsWith("text/plain=", StringComparison.Ordinal)));

        Assert.True(LinuxFileAssociation.Unregister(".png"));

        lines = File.ReadAllLines(MimeAppsPath());
        Assert.Contains("image/png=eog.desktop;gimp.desktop;", lines);
        Assert.Contains("image/png=eog.desktop;", lines);
        Assert.Contains("image/png=blocked.desktop;", lines);
        Assert.Equal(2, lines.Count(line => line.StartsWith("text/plain=", StringComparison.Ordinal)));
        Assert.DoesNotContain(lines, line => line.Contains("picview.desktop", StringComparison.OrdinalIgnoreCase));
        Assert.False(LinuxFileAssociation.IsAssociated("png"));
    }

    [Fact]
    public void Register_UsesInstalledDesktopEntryAsTemplateAndLeavesItUntouched()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SystemDesktopEntryPath())!);
        var systemEntry = """
            [Desktop Entry]
            Type=Application
            Name=PicView
            Exec=/opt/picview/PicView %F
            Icon=picview
            Terminal=false
            Categories=Graphics;Viewer;Photography;
            MimeType=image/jpeg;image/png;

            [Desktop Action next]
            Name=Next
            Exec=/opt/picview/PicView --next %f
            """.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        File.WriteAllText(SystemDesktopEntryPath(), systemEntry);

        Assert.True(LinuxFileAssociation.Register(".webp", "WebP"));

        var userEntry = File.ReadAllLines(DesktopEntryPath());
        Assert.Contains("MimeType=image/jpeg;image/png;image/webp;", userEntry);
        Assert.Contains("Exec=/opt/picview/PicView %F", userEntry);
        Assert.Contains("Categories=Graphics;Viewer;Photography;", userEntry);
        Assert.Contains("[Desktop Action next]", userEntry);
        Assert.Equal(systemEntry, File.ReadAllText(SystemDesktopEntryPath()));

        Assert.True(LinuxFileAssociation.Unregister(".webp"));
        userEntry = File.ReadAllLines(DesktopEntryPath());
        Assert.Contains("MimeType=image/jpeg;image/png;", userEntry);
        Assert.Contains("Exec=/opt/picview/PicView %F", userEntry);
        Assert.Contains("[Desktop Action next]", userEntry);
        Assert.Equal(systemEntry, File.ReadAllText(SystemDesktopEntryPath()));
    }

    [Fact]
    public void Unregister_RemovesTypeDeclaredOnlyInInstalledEntryThroughUserOverride()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SystemDesktopEntryPath())!);
        var systemEntry = """
            [Desktop Entry]
            Type=Application
            Name=PicView
            Exec=/opt/picview/PicView %F
            MimeType=image/jpeg;image/png;
            """.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        File.WriteAllText(SystemDesktopEntryPath(), systemEntry);

        Assert.True(LinuxFileAssociation.Unregister(".png"));

        var userEntry = File.ReadAllLines(DesktopEntryPath());
        Assert.Contains("MimeType=image/jpeg;", userEntry);
        Assert.Contains("Exec=/opt/picview/PicView %F", userEntry);
        Assert.Equal(systemEntry, File.ReadAllText(SystemDesktopEntryPath()));
        Assert.False(LinuxFileAssociation.IsAssociated(".png"));
    }

    [Fact]
    public void Unregister_DropsMimeTypeKeyWhenNoTypesRemain()
    {
        Assert.True(LinuxFileAssociation.Register(".png", "PNG"));
        Assert.True(LinuxFileAssociation.Unregister(".png"));

        var desktopEntry = File.ReadAllLines(DesktopEntryPath());
        Assert.DoesNotContain(desktopEntry, line => line.StartsWith("MimeType=", StringComparison.Ordinal));
        Assert.Contains("Name=PicView", desktopEntry);

        var mimeApps = File.ReadAllLines(MimeAppsPath());
        Assert.DoesNotContain(mimeApps, line => line.Contains("image/png", StringComparison.Ordinal));
    }

    [Fact]
    public void Register_AddsMimeTypeKeyToExistingUserDesktopEntry()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DesktopEntryPath())!);
        File.WriteAllText(DesktopEntryPath(), """
            [Desktop Entry]
            Type=Application
            Name=PicView
            Exec=/home/user/PicView %F
            Icon=picview

            [Desktop Action open]
            Name=Open
            Exec=/home/user/PicView %f
            """.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n");

        Assert.True(LinuxFileAssociation.Register(".qoi", "Quite OK Image"));

        var desktopEntry = File.ReadAllLines(DesktopEntryPath());
        var mimeIndex = Array.FindIndex(desktopEntry, line => line.StartsWith("MimeType=", StringComparison.Ordinal));
        var actionIndex = Array.FindIndex(desktopEntry, line => line == "[Desktop Action open]");
        Assert.True(mimeIndex > 0);
        Assert.Equal("MimeType=image/qoi;", desktopEntry[mimeIndex]);
        Assert.True(actionIndex > mimeIndex, "MimeType must be added to the [Desktop Entry] group, not the action group");
        Assert.Contains("Exec=/home/user/PicView %F", desktopEntry);
    }

    [Fact]
    public void IsAssociated_FollowsTheDefaultApplicationOrder()
    {
        File.WriteAllText(MimeAppsPath(), "[Default Applications]\nimage/png=eog.desktop;\n");
        Assert.False(LinuxFileAssociation.IsAssociated(".png"));

        File.WriteAllText(MimeAppsPath(), "[Default Applications]\nimage/png=picview.desktop;eog.desktop;\n");
        Assert.True(LinuxFileAssociation.IsAssociated(".png"));

        File.WriteAllText(MimeAppsPath(), "[Default Applications]\nimage/png=eog.desktop;picview.desktop;\n");
        Assert.False(LinuxFileAssociation.IsAssociated(".png"));
    }

    [Fact]
    public void IsAssociated_ReadsSystemMimeAppsWhenUserFileHasNoEntry()
    {
        var systemConfigFile = Path.Combine(_configDirs, "mimeapps.list");
        File.WriteAllText(systemConfigFile, "[Default Applications]\nimage/webp=picview.desktop;\n");
        Assert.True(LinuxFileAssociation.IsAssociated(".webp"));

        // A user-level default for the same type takes precedence
        File.WriteAllText(MimeAppsPath(), "[Default Applications]\nimage/webp=eog.desktop;\n");
        Assert.False(LinuxFileAssociation.IsAssociated(".webp"));
    }

    [Fact]
    public void UnsupportedExtension_ReturnsFalseAndWritesNothing()
    {
        Assert.False(LinuxFileAssociation.Register(".not-an-image", "Unknown"));
        Assert.False(File.Exists(DesktopEntryPath()));
        Assert.False(File.Exists(MimeAppsPath()));
        Assert.False(LinuxFileAssociation.Unregister(".not-an-image"));
        Assert.False(LinuxFileAssociation.IsAssociated(".not-an-image"));
    }

    [Fact]
    public async Task Service_RegistersChecksAndUnregistersAssociation()
    {
        IFileAssociationService service = new LinuxFileAssociationService();

        Assert.False(await service.IsFileAssociated("gif"));
        Assert.True(await service.RegisterFileAssociation(".gif", "Graphics Interchange Format"));
        Assert.True(await service.IsFileAssociated(".gif"));
        Assert.Contains("MimeType=image/gif;", File.ReadAllLines(DesktopEntryPath()));

        Assert.True(await service.UnregisterFileAssociation("gif"));
        Assert.False(await service.IsFileAssociated(".gif"));
    }
}
#endif
