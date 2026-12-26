#if LINUX
using PicView.Core.FileAssociations;
using PicView.Core.Linux.FileAssociations;

namespace PicView.Tests.PlatformTests;

public sealed class LinuxFileAssociationServiceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("PicViewAssociations").FullName;
    private readonly string _config;
    private readonly string _data;
    private readonly string _systemConfig;
    private readonly List<string> _madeDefault = [];

    public LinuxFileAssociationServiceTests()
    {
        SetDefaults();
        _config = Directory.CreateDirectory(Path.Combine(_folder, "config")).FullName;
        _systemConfig = Directory.CreateDirectory(Path.Combine(_folder, "etc")).FullName;
        _data = Directory.CreateDirectory(Path.Combine(_folder, "data")).FullName;
        Directory.CreateDirectory(Path.Combine(_data, "mime"));
        File.WriteAllText(Path.Combine(_data, "mime", "globs2"), """
            50:image/jpeg:*.jpg
            50:image/jpeg:*.jpeg
            50:image/jpeg:*.jpe
            50:image/jpeg:*.jfif
            50:image/png:*.png
            50:image/x-canon-cr2:*.cr2
            50:image/x-canon-cr3:*.cr3
            50:application/vnd.comicbook+zip:*.cbz
            """);
    }

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void IsAvailable_OnlyWithTheDesktopEntryInstalled()
    {
        var service = Create();
        Assert.False(service.IsAvailable);

        Install();

        Assert.True(service.IsAvailable);
    }

    [Fact]
    public void FileTypes_ListsWhatTheSystemHasATypeFor_WithTheSameTypeOnce()
    {
        WriteList(_config, "image/png=picview.desktop");

        var items = Create().FileTypes().SelectMany(group => group.FileTypes).ToArray();

        Assert.Equal([".jpg, .jpeg, .jpe, .jfif", ".png", ".cr2, .cr3", ".cbz"], items.Select(item => item.Extension));
        Assert.Equal("Joint Photographic Experts Group", items[0].Description);
        Assert.Equal([null, true, null, null], items.Select(item => item.IsSelected.Value));
    }

    [Fact]
    public void FileTypes_OnlySomeOfAnEntrysTypesArePicViews_IsLeftUnticked()
    {
        WriteList(_config, "image/x-canon-cr2=picview.desktop");

        var canon = Create().FileTypes().SelectMany(group => group.FileTypes)
            .Single(item => item.Extensions.Contains(".cr2"));

        Assert.Null(canon.IsSelected.Value);
    }

    [Fact]
    public async Task IsFileAssociated_AnEarlierListNamesAnotherApp_IsNot()
    {
        WriteList(_systemConfig, "image/png=picview.desktop", "image/jpeg=picview.desktop");
        WriteList(_config, "image/png=org.gnome.Loupe.desktop");
        var service = Create();

        Assert.False(await service.IsFileAssociated(".png"));
        Assert.True(await service.IsFileAssociated("jpg"));
        Assert.False(await service.IsFileAssociated(".unknown"));
    }

    [Fact]
    public async Task IsFileAssociated_TheDesktopsOwnList_ComesFirst()
    {
        WriteList(_config, "image/png=picview.desktop");
        WriteNamedList(_config, "gnome-mimeapps.list", "image/png=org.gnome.Loupe.desktop");

        Assert.False(await Create("ubuntu:GNOME").IsFileAssociated(".png"));
        Assert.True(await Create("KDE").IsFileAssociated(".png"));
    }

    [Fact]
    public async Task Register_MakesPicViewTheDefaultOnce()
    {
        var service = Create();

        Assert.True(await service.RegisterFileAssociation(".jpg", "JPEG"));
        Assert.True(await service.RegisterFileAssociation(".jpeg", "JPEG"));
        Assert.False(await service.RegisterFileAssociation(".unknown", "Unknown"));

        Assert.Equal(["image/jpeg"], _madeDefault);
    }

    [Fact]
    public async Task Unregister_LeavesEverythingElseInTheList()
    {
        var list = WriteList(_config, "image/png=picview.desktop;org.gnome.Loupe.desktop;", "image/jpeg=picview.desktop",
            "text/plain=org.gnome.TextEditor.desktop", "", "[Added Associations]", "image/png=picview.desktop;");
        var system = WriteList(_systemConfig, "image/png=picview.desktop");
        var systemText = File.ReadAllText(system);

        Assert.True(await Create().UnregisterFileAssociation(".png"));

        Assert.Equal("[Default Applications]\nimage/png=org.gnome.Loupe.desktop;\nimage/jpeg=picview.desktop\n" +
                     "text/plain=org.gnome.TextEditor.desktop\n\n[Added Associations]\nimage/png=picview.desktop;\n",
            File.ReadAllText(list));
        Assert.Equal(systemText, File.ReadAllText(system));
    }

    [Fact]
    public async Task Unregister_NoList_MakesNone()
    {
        Assert.True(await Create().UnregisterFileAssociation(".png"));

        Assert.Empty(Directory.GetFileSystemEntries(_config));
    }

    [Fact]
    public async Task Unregister_ALinkedList_ChangesTheFileAndKeepsTheLink()
    {
        var target = Path.Combine(_folder, "dotfiles.list");
        File.WriteAllText(target, "[Default Applications]\nimage/png=picview.desktop\n");
        var link = Path.Combine(_config, "mimeapps.list");
        File.CreateSymbolicLink(link, target);

        await Create().UnregisterFileAssociation(".png");

        Assert.Equal("[Default Applications]\n", File.ReadAllText(target));
        Assert.NotNull(new FileInfo(link).LinkTarget);
    }

    private LinuxFileAssociationService Create(string desktop = "") =>
        new([_config, _systemConfig], [_data], desktop, type =>
        {
            _madeDefault.Add(type);
            WriteList(_config, [.. _madeDefault.Select(made => $"{made}=picview.desktop")]);
            return true;
        });

    private void Install()
    {
        var applications = Directory.CreateDirectory(Path.Combine(_data, "applications")).FullName;
        File.WriteAllText(Path.Combine(applications, "picview.desktop"), "[Desktop Entry]\n");
    }

    private static string WriteList(string folder, params string[] lines) =>
        WriteNamedList(folder, "mimeapps.list", lines);

    private static string WriteNamedList(string folder, string name, params string[] lines)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, $"[Default Applications]\n{string.Join('\n', lines)}\n");
        return path;
    }
}
#endif
