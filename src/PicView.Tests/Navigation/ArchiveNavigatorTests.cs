using System.IO.Compression;
using PicView.Core.ViewModels;

namespace PicView.Tests.Navigation;

[Collection("Sequential")]
public class ArchiveNavigatorTests : TabFixture
{
    [Fact]
    public async Task NextAndPreviousArchive_ShowTheNeighboringArchivesPage()
    {
        ComposeServices();
        CreateArchive("a.zip", "first.jpg");
        CreateArchive("b.zip", "second.jpg");
        var window = CreateStartedWindow();
        var tabs = window.WindowTabs;
        var tab = tabs.ActiveTab.Value;
        try
        {
            await OpenAsync(tab, "a.zip");
            AssertPage(tab, "a.zip", "first.jpg");

            await tabs.NextArchive();
            AssertPage(tab, "b.zip", "second.jpg");

            await tabs.PrevArchive();
            AssertPage(tab, "a.zip", "first.jpg");
        }
        finally
        {
            await CloseAsync(window);
        }
    }

    [Fact]
    public async Task Dispose_OneOfTwoTabsWithOpenArchives_DeletesOnlyItsOwnExtraction()
    {
        ComposeServices();
        CreateArchive("a.zip", "first.jpg");
        CreateArchive("b.zip", "second.jpg");
        var window = CreateStartedWindow();
        var first = window.WindowTabs.ActiveTab.Value;
        var second = window.WindowTabs.CreateTab();
        var archives = first.Archives;
        try
        {
            await OpenAsync(first, "a.zip");
            await OpenAsync(second, "b.zip");
            AssertPage(first, "a.zip", "first.jpg");
            AssertPage(second, "b.zip", "second.jpg");
            var folder = archives.OpenFolder;
            Assert.True(Directory.Exists(folder));
            Assert.NotEqual(folder, second.Archives.OpenFolder, StringComparer.Ordinal);

            window.WindowTabs.CloseTab(first);

            Assert.True(first.IsDisposed);
            Assert.False(archives.HasOpenArchive);
            Assert.False(Directory.Exists(folder));
            AssertPage(second, "b.zip", "second.jpg");
        }
        finally
        {
            archives.Cleanup();
            await CloseAsync(window);
        }
    }

    private void CreateArchive(string name, string page)
    {
        Directory.CreateDirectory(_folder);
        using var zip = ZipFile.Open(PathOf(name), ZipArchiveMode.Create);
        using var entry = zip.CreateEntry(page).Open();
        entry.Write([0xff, 0xd8, 0xff]);
    }

    private void AssertPage(TabViewModel tab, string archive, string entry)
    {
        Assert.Equal(PathOf(archive), tab.Archives.OpenArchive);
        var file = Assert.IsType<FileInfo>(tab.Model.FileInfo);
        Assert.True(File.Exists(file.FullName));
        Assert.Equal(entry, tab.Archives.EntryOf(file.FullName));
    }
}
