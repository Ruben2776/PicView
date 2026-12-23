#if LINUX
using PicView.Core.Linux.AppLaunching;

namespace PicView.Tests.PlatformTests;

public class LinuxDesktopEntryTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"PicView.DesktopEntryTests.{Guid.NewGuid():N}");

    public LinuxDesktopEntryTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private string WriteDesktopFile(string directory, string name, string contents)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, contents.Replace("\r\n", "\n", StringComparison.Ordinal));
        return path;
    }

    [Fact]
    public void TryLoad_ParsesRequiredKeysAndMimeTypes()
    {
        var path = WriteDesktopFile(_directory, "gimp.desktop", """
            [Desktop Entry]
            Type=Application
            Name=GNU Image Manipulation Program
            Name[zh_CN]=GIMP 图像编辑器
            Exec=gimp-2.10 %U
            Icon=gimp
            Terminal=false
            NoDisplay=false
            MimeType=image/png;image/jpeg;image/webp;
            Categories=Graphics;
            """);

        Assert.True(DesktopEntry.TryLoad(path, out var entry));
        Assert.Equal("GNU Image Manipulation Program", entry.Name);
        Assert.Equal("gimp-2.10 %U", entry.Exec);
        Assert.Equal("gimp", entry.Icon);
        Assert.Equal(["image/png", "image/jpeg", "image/webp"], entry.MimeTypes);
        Assert.False(entry.NoDisplay);
        Assert.False(entry.Hidden);
        Assert.False(entry.Terminal);
        Assert.Equal(path, entry.DesktopFilePath);
    }

    [Fact]
    public void Parse_IgnoresOtherGroupsAndLocalizedKeys()
    {
        var entry = DesktopEntry.Parse("/apps/viewer.desktop", """
            [Desktop Action Edit]
            Name=Edit
            Exec=viewer --edit %f

            [Desktop Entry]
            Type=Application
            Name=Viewer
            Name[de]=Betrachter
            Exec=viewer %f
            MimeType=image/png;

            [Desktop Action View]
            Exec=viewer --view
            """.Split('\n'));

        Assert.NotNull(entry);
        Assert.Equal("Viewer", entry!.Name);
        Assert.Equal("viewer %f", entry.Exec);
        Assert.Equal(["image/png"], entry.MimeTypes);
    }

    [Fact]
    public void Parse_RejectsNonApplicationOrIncompleteEntries()
    {
        Assert.Null(DesktopEntry.Parse("/apps/link.desktop", ["[Desktop Entry]", "Type=Link", "Name=Link", "Exec=true"]));
        Assert.Null(DesktopEntry.Parse("/apps/noexec.desktop", ["[Desktop Entry]", "Type=Application", "Name=No Exec"]));
        Assert.Null(DesktopEntry.Parse("/apps/noname.desktop", ["[Desktop Entry]", "Type=Application", "Exec=true"]));
        Assert.Null(DesktopEntry.Parse("/apps/wronggroup.desktop", ["[Desktop Action Open]", "Type=Application", "Name=Open", "Exec=true"]));
    }

    [Fact]
    public void Parse_UnescapesValueSequences()
    {
        var entry = DesktopEntry.Parse("/apps/esc.desktop", ["[Desktop Entry]", "Type=Application", @"Name=Line\nBreak", @"Exec=app %f", "NoDisplay=true"]);

        Assert.NotNull(entry);
        Assert.Equal("Line\nBreak", entry!.Name);
        Assert.True(entry.NoDisplay);
    }

    [Fact]
    public void GetLaunchArguments_ReplacesSingleFileFieldCode()
    {
        var path = WriteDesktopFile(_directory, "viewer.desktop", """
            [Desktop Entry]
            Type=Application
            Name=Viewer
            Exec=viewer --new-window %f
            MimeType=image/png;
            """);

        Assert.True(DesktopEntry.TryLoad(path, out var entry));
        Assert.Equal(["viewer", "--new-window", "/tmp/my image.png"], entry.GetLaunchArguments("/tmp/my image.png"));
    }

    [Fact]
    public void GetLaunchArguments_HandlesQuotedExecutableAndEmbeddedFieldCodes()
    {
        var path = WriteDesktopFile(_directory, "quoted.desktop", """
            [Desktop Entry]
            Type=Application
            Name=Quoted
            Exec="/opt/My App/run" --open=%f --name="%c" --file="%k" 100%%
            MimeType=image/png;
            """);

        Assert.True(DesktopEntry.TryLoad(path, out var entry));
        var arguments = entry.GetLaunchArguments("/tmp/a.png");

        Assert.Equal(["/opt/My App/run", "--open=/tmp/a.png", "--name=Quoted", $"--file={path}", "100%"], arguments);
    }

    [Fact]
    public void GetLaunchArguments_ExpandsIconAndRemovesUnknownCodes()
    {
        var path = WriteDesktopFile(_directory, "icon.desktop", """
            [Desktop Entry]
            Type=Application
            Name=Icon App
            Icon=icon-app
            Exec=icon-app %i %d %u
            MimeType=image/png;
            """);

        Assert.True(DesktopEntry.TryLoad(path, out var entry));
        Assert.Equal(["icon-app", "--icon", "icon-app", "/tmp/a.png"], entry.GetLaunchArguments("/tmp/a.png"));
    }

    [Fact]
    public void GetLaunchArguments_WithoutFileCode_DoesNotAppendPath()
    {
        var entry = DesktopEntry.Parse("/apps/launcher.desktop", ["[Desktop Entry]", "Type=Application", "Name=Launcher", "Exec=launcher --flag"]);
        Assert.NotNull(entry);
        Assert.Equal(["launcher", "--flag"], entry!.GetLaunchArguments("/tmp/a.png"));
    }

    [Fact]
    public void GetApplicationsForMime_FiltersHiddenAndUnrelatedEntriesAndSortsByName()
    {
        var userDir = Path.Combine(_directory, "user");
        var systemDir = Path.Combine(_directory, "system");
        var first = WriteDesktopFile(userDir, "zebra.desktop", """
            [Desktop Entry]
            Type=Application
            Name=Zebra Viewer
            Exec=zebra %f
            MimeType=image/png;
            """);
        WriteDesktopFile(userDir, "alpha.desktop", """
            [Desktop Entry]
            Type=Application
            Name=Alpha Viewer
            Exec=alpha %f
            MimeType=image/png;image/jpeg;
            """);
        WriteDesktopFile(userDir, "hidden.desktop", """
            [Desktop Entry]
            Type=Application
            Name=Hidden Viewer
            Exec=hidden %f
            MimeType=image/png;
            NoDisplay=true
            """);
        WriteDesktopFile(userDir, "terminal.desktop", """
            [Desktop Entry]
            Type=Application
            Name=Terminal Viewer
            Exec=terminal %f
            MimeType=image/png;
            Terminal=true
            """);
        WriteDesktopFile(userDir, "picview.desktop", """
            [Desktop Entry]
            Type=Application
            Name=PicView
            Exec=picview %f
            MimeType=image/png;
            """);
        WriteDesktopFile(systemDir, "only-png.desktop", """
            [Desktop Entry]
            Type=Application
            Name=System PNG
            Exec=sys %f
            MimeType=image/png;
            """);
        // Same desktop file id as the user entry: the user directory must win
        WriteDesktopFile(systemDir, "zebra.desktop", """
            [Desktop Entry]
            Type=Application
            Name=Overridden Zebra
            Exec=old %f
            MimeType=image/png;
            """);

        var applications = AssociatedApplications.GetApplicationsForMime("image/png", [userDir, systemDir]);

        Assert.Equal(["Alpha Viewer", "System PNG", "Zebra Viewer"], applications.Select(app => app.Name));
        Assert.Equal(first, applications[2].DesktopFilePath);
    }

    [Fact]
    public void GetApplicationsForMime_UsesCaseInsensitiveMimeMatching()
    {
        var dir = Path.Combine(_directory, "apps");
        WriteDesktopFile(dir, "viewer.desktop", """
            [Desktop Entry]
            Type=Application
            Name=Viewer
            Exec=viewer %f
            MimeType=IMAGE/PNG;
            """);

        var applications = AssociatedApplications.GetApplicationsForMime("image/png", [dir]);

        Assert.Single(applications);
    }

    [Theory]
    [InlineData("photo.jpg", "image/jpeg")]
    [InlineData("photo.JPEG", "image/jpeg")]
    [InlineData("photo.png", "image/png")]
    [InlineData("photo.apng", "image/apng")]
    [InlineData("photo.webp", "image/webp")]
    [InlineData("photo.unknown", null)]
    public void GetMimeTypeFromExtension_MapsCommonImageFormats(string fileName, string? expected)
    {
        Assert.Equal(expected, AssociatedApplications.GetMimeTypeFromExtension(fileName));
        Assert.Equal(expected, AssociatedApplications.GetMimeTypeFromExtension($"/tmp/{fileName}"));
    }
}
#endif