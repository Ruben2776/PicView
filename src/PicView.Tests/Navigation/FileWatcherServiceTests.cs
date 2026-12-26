using System.Collections.Concurrent;
using System.IO.Compression;
using ImageMagick;
using PicView.Core.ImageDecoding;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Navigation.Interfaces;
using PicView.Core.Navigation.Tiff;
using PicView.Core.Thumbnailing;
using PicView.Core.ViewModels;
using PicView.Tests.FileTests;
using PicView.Tests.Input;
using R3;

namespace PicView.Tests.Navigation;

/// <summary>
/// Pins how tabs follow the files in the folders they browse. Folder events are raised by hand through a fake
/// <see cref="IFolderEvents"/>, except in the one test that checks the watcher on disk.
/// </summary>
[Collection("Sequential")]
public class FileWatcherServiceTests : IDisposable
{
    private readonly FileWatcherService _service;
    private readonly FakeFolderEvents _folderEvents = new();
    private readonly SharedImageCache _cache;
    // Gives no thumbnails of its own, so a thumbnail it returns is one that is kept
    private readonly Thumbnails _thumbnails;
    private readonly string _testDirectory;

    // A test sets these to see the renames the watcher hands on before any tab follows them
    private Action<string, string>? _fileRenamed;
    private Action<string, string>? _folderRenamed;

    public FileWatcherServiceTests()
    {
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();

        // Ensure Settings are initialized for FileWatcherService usage
        SetDefaults();
        TranslationManager.LoadLanguage("en");

        _testDirectory = Path.Combine(Path.GetTempPath(), "PicViewTests_" + Guid.NewGuid());
        Directory.CreateDirectory(_testDirectory);

        _cache = new SharedImageCache(static f => new ImageModel { FileInfo = f });
        _thumbnails = TestTabServices.NoThumbnails(_cache);
        // Use default ordinal comparison for tests
        _service = new FileWatcherService(_cache, _thumbnails,
            _folderEvents,
            fileRenamed: (oldPath, newPath) => _fileRenamed?.Invoke(oldPath, newPath),
            folderRenamed: (oldFolder, newFolder) => _folderRenamed?.Invoke(oldFolder, newFolder));
    }

    [Fact]
    public void Watch_TwoTabsInOneFolder_StartsOneWatch()
    {
        Settings.Sorting.IncludeSubDirectories = true;
        var first = CreateTab(_testDirectory);
        var second = CreateTab(_testDirectory);

        _service.Watch(first);
        _service.Watch(second);

        var watch = Assert.Single(_folderEvents.Watches);
        Assert.Equal(_testDirectory, watch.Directory);
        Assert.True(watch.IncludesSubdirectories);
    }

    [Fact]
    public void Watch_TheSystemHasNoWatchLeft_LeavesTheFolderUnwatchedUntilItHas()
    {
        // As Linux, which gives all of a user's programs 128 together by default
        var tab = CreateTab(_testDirectory);
        _folderEvents.HasNoneLeft = true;

        _service.Watch(tab);
        var isWatchingWithout = _service.IsWatching(tab, _testDirectory);
        _folderEvents.HasNoneLeft = false;
        _service.Watch(tab);

        Assert.False(isWatchingWithout);
        Assert.True(_service.IsWatching(tab, _testDirectory));
    }

    [Fact]
    public void RestartWatches_TheSystemHasNoWatchLeft_StopsWatching()
    {
        var tab = CreateTab(_testDirectory);
        var watch = Watch(tab);
        _folderEvents.HasNoneLeft = true;

        _service.RestartWatches();

        Assert.True(watch.IsDisposed);
        Assert.False(_service.IsWatching(tab, _testDirectory));
    }

    [Fact]
    public void IsWatching_IsTrueOnlyForTheFolderTheTabWatches_UntilItStops()
    {
        var watching = CreateTab(_testDirectory);
        var other = CreateTab(_testDirectory);
        _service.Watch(watching);

        Assert.True(_service.IsWatching(watching, _testDirectory));
        Assert.True(_service.IsWatching(watching, _testDirectory + Path.DirectorySeparatorChar));
        Assert.True(_service.IsWatching(watching, OtherCase.Of(_testDirectory)));
        Assert.False(_service.IsWatching(other, _testDirectory));
        Assert.False(_service.IsWatching(watching, Path.Combine(_testDirectory, "sub")));
        Assert.False(_service.IsWatching(watching, ""));

        _service.Unwatch(watching);

        Assert.False(_service.IsWatching(watching, _testDirectory));
    }

    [Fact]
    public async Task Watch_ExtractionFolderOfTheTabsArchive_StartsNoWatch()
    {
        // The tab's Archive Openings list each page as it is written (ADR-0013), so the watcher leaves the folder alone
        var tab = CreateTab(_testDirectory);
        var source = Directory.CreateDirectory(Path.Combine(_testDirectory, "zip_source")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(source, "page.jpg"), [0xFF, 0xD8, 0xFF], TestContext.Current.CancellationToken);
        var zip = Path.Combine(_testDirectory, "pages.zip");
        ZipFile.CreateFromDirectory(source, zip);
        var opening = await tab.Archives.OpenAsync(zip, null, (_, _) => Task.FromResult(false), TestOrderings.ByName(),
            TestContext.Current.CancellationToken);

        try
        {
            _service.Watch(tab, opening!.Folder);

            Assert.Empty(_folderEvents.Watches);
        }
        finally
        {
            tab.Archives.Cleanup();
        }
    }

    [Fact]
    public void Unwatch_LastTabOfAFolder_StopsTheWatch()
    {
        var first = CreateTab(_testDirectory);
        var second = CreateTab(_testDirectory);
        _service.Watch(first);
        _service.Watch(second);
        var watch = Assert.Single(_folderEvents.Watches);

        _service.Unwatch(first);
        var afterFirst = watch.IsDisposed;
        _service.Unwatch(second);

        Assert.False(afterFirst, "Another tab still watches the folder");
        Assert.True(watch.IsDisposed);
    }

    [Fact]
    public void RestartWatches_AfterIncludeSubdirectoriesChanged_WatchesWithTheNewSetting()
    {
        Settings.Sorting.IncludeSubDirectories = false;
        var watch = Watch(CreateTab(_testDirectory));

        Settings.Sorting.IncludeSubDirectories = true;
        _service.RestartWatches();

        Assert.True(watch.IsDisposed);
        var restarted = _folderEvents.Watches[^1];
        Assert.NotSame(watch, restarted);
        Assert.Equal(_testDirectory, restarted.Directory);
        Assert.True(restarted.IncludesSubdirectories);
    }

    [Fact]
    public async Task RestartWatches_TabsStillFollowTheirFolders()
    {
        // Arrange
        var files = Files("a.jpg", "b.jpg");
        var first = CreateTab(_testDirectory, files, files[0]);
        var second = CreateTab(_testDirectory, files, files[1]);
        Watch(first);
        _service.Watch(second);

        // Act
        _service.RestartWatches();
        _folderEvents.Watches[^1].RaiseDeleted("a.jpg");

        // Assert
        await WaitUntilAsync(() => first.ImageIterator.Files.Count == 1 && second.ImageIterator.Files.Count == 1);
    }

    [Fact]
    public async Task OnFileCreated_UpdatesTabFiles()
    {
        // Arrange
        var existingFile = new FileInfo(Path.Combine(_testDirectory, "existing.jpg"));
        var tab = CreateTab(_testDirectory, [existingFile], existingFile);

        // Act
        Watch(tab).RaiseCreated("test.jpg");

        // Assert
        await WaitUntilAsync(() => tab.ImageIterator.Files.Count == 2);
        Assert.Contains(tab.ImageIterator.Files, f => f.Name == "test.jpg");
    }

    [Fact]
    public async Task OnFileCreated_WhenFileAlreadyInList_DoesNotDuplicate()
    {
        // Arrange: Tab already has this file in files list
        var existingFile = new FileInfo(Path.Combine(_testDirectory, "overwrite.jpg"));
        var tab = CreateTab(_testDirectory, [existingFile], existingFile);
        var watch = Watch(tab);

        // Act: Events of one kind are handled in order, so the second shows the first was handled
        watch.RaiseCreated("overwrite.jpg");
        watch.RaiseCreated("later.jpg");

        // Assert: No duplicates should be inserted
        await WaitUntilAsync(() => tab.ImageIterator.Files.Any(f => f.Name == "later.jpg"));
        Assert.Single(tab.ImageIterator.Files, f => f.FullName == existingFile.FullName);
    }

    [Fact]
    public async Task OnFileChanged_ForgetsTheStaleImage()
    {
        // Arrange: the file is on disk, so waiting for it to be ready ends at once
        var filePath = Path.Combine(_testDirectory, "change.jpg");
        await File.WriteAllTextAsync(filePath, "dummy content", TestContext.Current.CancellationToken);
        var file = new FileInfo(filePath);
        var tab = CreateTab(_testDirectory, [file], file);
        _cache.Put(tab.Id, file, new ImageModel { FileInfo = file });
        _thumbnails.Keep(tab.Id, filePath, new object(), 100);

        // Act
        Watch(tab).RaiseChanged("change.jpg");

        // Assert
        await WaitUntilAsync(() => !IsKept(filePath));
        Assert.Single(tab.ImageIterator.Files);
        Assert.False(_cache.TryGetReady(file, out _), "The stale image should no longer be served");
    }

    [Fact]
    public async Task OnFileChanged_ShownFile_FollowsSizeAndTitle_FiresFile()
    {
        // Arrange: a real image on disk, so its details can be read
        var filePath = Path.Combine(_testDirectory, "change.jpg");
        using (var image = new MagickImage(MagickColors.Red, 2, 3))
        {
            await image.WriteAsync(filePath, TestContext.Current.CancellationToken);
        }
        var file = new FileInfo(filePath);
        var tab = CreateTab(_testDirectory, [file], file);
        tab.ImageIterator!.Initialize([file], 0);
        tab.IsSelected = true;
        var changes = new ConcurrentQueue<ShownChange>();
        using var subscription = tab.Shown.Subscribe(changes.Enqueue);

        // Act
        Watch(tab).RaiseChanged("change.jpg");

        // Assert: the shown file's model, bindable and title follow, through the tab
        await WaitUntilAsync(() => changes.Contains(ShownChange.File));
        Assert.Equal(filePath, tab.FileInfo.Value?.FullName);
        Assert.Equal(2u, tab.Model.PixelWidth);
        Assert.Equal(3u, tab.Model.PixelHeight);
        Assert.Equal("change.jpg", tab.Titles.TabTitle);
    }

    [Fact]
    public async Task OnFileChanged_ShownFileStoredOnItsSide_FollowsTheUprightSize()
    {
        // Arrange: stored 2 wide and 3 tall, shown turned a quarter, so upright it is 3 wide and 2 tall
        var filePath = Path.Combine(_testDirectory, "turned.jpg");
        using (var image = new MagickImage(MagickColors.Red, 2, 3))
        {
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Orientation, (ushort)6);
            image.SetProfile(exif);
            image.Orientation = Orientation.RightTop;
            await image.WriteAsync(filePath, TestContext.Current.CancellationToken);
        }
        var file = new FileInfo(filePath);
        var tab = CreateTab(_testDirectory, [file], file);
        tab.ImageIterator!.Initialize([file], 0);
        tab.IsSelected = true;
        var changes = new ConcurrentQueue<ShownChange>();
        using var subscription = tab.Shown.Subscribe(changes.Enqueue);

        // Act
        Watch(tab).RaiseChanged("turned.jpg");

        // Assert: the model's size is the upright one, as the viewer sets it when it decodes the file
        await WaitUntilAsync(() => changes.Contains(ShownChange.File));
        Assert.Equal(3u, tab.Model.PixelWidth);
        Assert.Equal(2u, tab.Model.PixelHeight);
    }

    [Fact]
    public async Task OnFileChanged_UnshownFile_LeavesShownModelAlone()
    {
        // Arrange
        var files = Files("a.jpg", "b.jpg");
        foreach (var file in files)
        {
            await File.WriteAllTextAsync(file.FullName, "dummy content", TestContext.Current.CancellationToken);
        }
        var tab = CreateTab(_testDirectory, files, files[0]);
        var shown = tab.Model.FileInfo;
        var before = tab.ImageIterator!.Files[1];
        var changes = new ConcurrentQueue<ShownChange>();
        using var subscription = tab.Shown.Subscribe(changes.Enqueue);

        // Act
        Watch(tab).RaiseChanged("b.jpg");

        // Assert: the list has the changed file's new details, the shown model is untouched
        await WaitUntilAsync(() => !ReferenceEquals(before, tab.ImageIterator!.Files[1]));
        Assert.Same(shown, tab.Model.FileInfo);
        Assert.Empty(changes);
    }

    [Fact]
    public async Task OnFileDeleted_UpdatesTabFiles_AndForgetsTheImage()
    {
        // Arrange
        var files = Files("test1.jpg", "test2.jpg", "test3.jpg");
        var tab = CreateTab(_testDirectory, files, files[0]);
        _cache.Put(tab.Id, files[0], new ImageModel { FileInfo = files[0] });
        _thumbnails.Keep(tab.Id, files[0].FullName, new object(), 100);

        // Act
        Watch(tab).RaiseDeleted("test1.jpg");

        // Assert
        await WaitUntilAsync(() => tab.ImageIterator.Files.Count == 2);
        Assert.DoesNotContain(tab.ImageIterator.Files, f => f.FullName == files[0].FullName);
        Assert.False(_cache.TryGetReady(files[0], out _), "The stale image should no longer be served");
        Assert.False(IsKept(files[0].FullName), "The stale thumbnail should no longer be served");
    }

    [Fact]
    public async Task OnFileDeleted_TwoTabsInTheFolder_UpdatesBoth()
    {
        // Arrange
        var files = Files("test1.jpg", "test2.jpg", "test3.jpg");
        var first = CreateTab(_testDirectory, files, files[0]);
        var second = CreateTab(_testDirectory, files, files[2]);
        var watch = Watch(first);
        _service.Watch(second);

        // Act: Delete a file both tabs browse
        watch.RaiseDeleted("test2.jpg");

        // Assert
        await WaitUntilAsync(() => first.ImageIterator.Files.Count == 2 && second.ImageIterator.Files.Count == 2);
        Assert.DoesNotContain(first.ImageIterator.Files, f => f.Name == "test2.jpg");
        Assert.DoesNotContain(second.ImageIterator.Files, f => f.Name == "test2.jpg");
    }

    [Fact]
    public async Task OnFileDeleted_AfterTheFirstTabStopsWatching_UpdatesTheOtherTab()
    {
        // Arrange
        var files = Files("test1.jpg", "test2.jpg");
        var first = CreateTab(_testDirectory);
        var watch = Watch(first);
        var second = CreateTab(_testDirectory, files, files[0]);
        _service.Watch(second);

        // Act: The first tab moves on, then a file of the second tab is deleted
        _service.Unwatch(first);
        watch.RaiseDeleted("test2.jpg");

        // Assert
        await WaitUntilAsync(() => second.ImageIterator.Files.Count == 1);
        Assert.DoesNotContain(second.ImageIterator.Files, f => f.Name == "test2.jpg");
    }

    [Fact]
    public async Task OnFileRenamed_UpdatesTabFiles_AndModel()
    {
        // Arrange
        var files = Files("old.jpg");
        var newPath = Path.Combine(_testDirectory, "new.jpg");
        var tab = CreateTab(_testDirectory, files, files[0]);
        _cache.Put(tab.Id, files[0], new ImageModel { FileInfo = files[0] });
        _thumbnails.Keep(tab.Id, files[0].FullName, new object(), 100);

        // Act
        Watch(tab).RaiseRenamed("old.jpg", "new.jpg");

        // Assert
        await WaitUntilAsync(() => tab.Model.FileInfo?.FullName == newPath);
        Assert.Equal(newPath, Assert.Single(tab.ImageIterator.Files).FullName);
        Assert.False(_cache.TryGetReady(files[0], out _), "The stale image should no longer be served");
        Assert.False(IsKept(files[0].FullName), "The stale thumbnail should no longer be served");
    }

    [Fact]
    public async Task OnFileRenamed_ShownFile_KeepsItsPixelSize()
    {
        // Arrange
        var files = Files("old.jpg");
        var newPath = Path.Combine(_testDirectory, "new.jpg");
        var tab = CreateTab(_testDirectory, files, files[0]);
        tab.Model.PixelWidth = 400;
        tab.Model.PixelHeight = 300;

        // Act
        Watch(tab).RaiseRenamed("old.jpg", "new.jpg");

        // Assert: the same image under a new name keeps its size, which the title shows
        await WaitUntilAsync(() => tab.Model.FileInfo?.FullName == newPath);
        Assert.Equal(400u, tab.Model.PixelWidth);
        Assert.Equal(300u, tab.Model.PixelHeight);
    }

    [Fact]
    public async Task OnFileRenamed_ShownFile_FiresFileNotImage()
    {
        // Arrange: the same image under a new name is not a new image, so zoom and orientation must survive
        var files = Files("old.jpg");
        var newPath = Path.Combine(_testDirectory, "new.jpg");
        var tab = CreateTab(_testDirectory, files, files[0]);
        var image = new object();
        tab.Model.Image = image;
        var changes = new ConcurrentQueue<ShownChange>();
        using var subscription = tab.Shown.Subscribe(changes.Enqueue);

        // Act
        Watch(tab).RaiseRenamed("old.jpg", "new.jpg");

        // Assert
        await WaitUntilAsync(() => tab.Model.FileInfo?.FullName == newPath);
        Assert.Equal([ShownChange.File], changes);
        Assert.Same(image, tab.Model.Image);
        Assert.Equal(newPath, tab.FileInfo.Value?.FullName);
    }

    [Fact]
    public async Task OnFileRenamed_RenamesTheHistoryBeforeTheTabsFollow()
    {
        var files = Files("old.jpg");
        var tab = CreateTab(_testDirectory, files, files[0]);
        tab.Display(new ImageModel { FileInfo = files[0], Image = new object() });
        string? shownWhenRenamed = null;
        _fileRenamed = (oldPath, newPath) =>
        {
            shownWhenRenamed = tab.Model.FileInfo?.FullName;
            tab.ViewHistory.Rename(oldPath, newPath);
        };
        var newPath = Path.Combine(_testDirectory, "new.jpg");

        Watch(tab).RaiseRenamed("old.jpg", "new.jpg");

        await WaitUntilAsync(() => tab.Model.FileInfo?.FullName == newPath);
        Assert.Equal(files[0].FullName, shownWhenRenamed);
        Assert.Equal(newPath, Assert.Single(tab.ViewHistory.Entries).Path);
    }

    [Fact]
    public async Task OnFileRenamed_MultiPageTiff_KeepsTheTabOnTheEntryOfItsPage()
    {
        var files = Files("old.tif");
        var tab = CreateTab(_testDirectory, files, files[0]);
        object[] pages = [new(), new(), new()];
        tab.Display(new ImageModel
        {
            FileInfo = files[0],
            Image = pages[1],
            TiffNavigation = new TiffNavigationInfo { PageCount = pages.Length, CurrentPage = 1, Pages = pages }
        });
        _fileRenamed = (oldPath, newPath) => tab.ViewHistory.Rename(oldPath, newPath);
        var newPath = Path.Combine(_testDirectory, "new.tif");

        Watch(tab).RaiseRenamed("old.tif", "new.tif");

        // The tab shows the file again under its new name, at the same page, which is the entry it already has
        await WaitUntilAsync(() => tab.Model.FileInfo?.FullName == newPath);
        var entry = Assert.Single(tab.ViewHistory.Entries);
        Assert.Equal(newPath, entry.Path);
        Assert.Equal(1, entry.Page);
    }

    [Fact]
    public async Task OnArchiveRenamed_RenamesItsEntriesInTheHistory()
    {
        // An archive is not an image, so the watcher takes its rename for a folder's, which it hands on as both
        var files = Files("a.jpg");
        var tab = CreateTab(_testDirectory, files, files[0]);
        var oldPath = Path.Combine(_testDirectory, "old.zip");
        var newPath = Path.Combine(_testDirectory, "new.zip");
        tab.ViewHistory.Record(ViewHistoryEntry.ForArchivePage(oldPath, "1.jpg"));
        tab.ViewHistory.Record(ViewHistoryEntry.ForArchivePage(oldPath, "2.jpg"));
        (string Old, string New)? renamedFile = null;
        (string Old, string New)? renamedFolder = null;
        _fileRenamed = (oldFile, newFile) =>
        {
            renamedFile = (oldFile, newFile);
            tab.ViewHistory.Rename(oldFile, newFile);
        };
        _folderRenamed = (oldFolder, newFolder) => renamedFolder = (oldFolder, newFolder);

        Watch(tab).RaiseRenamed("old.zip", "new.zip");

        await WaitUntilAsync(() => renamedFolder is not null);
        Assert.Equal((oldPath, newPath), renamedFile);
        Assert.Equal((oldPath, newPath), renamedFolder);
        Assert.All(tab.ViewHistory.Entries, entry => Assert.Equal(newPath, entry.Path));
    }

    [Fact]
    public async Task OnArchiveReplacedThroughTempFile_KeepsItsEntriesInTheHistoryUnderItsName()
    {
        // A program that saves with ReplaceFile moves the original aside, renames the temp file to its name, and deletes
        // the original under the name it moved it to
        var files = Files("a.jpg");
        var tab = CreateTab(_testDirectory, files, files[0]);
        var archive = Path.Combine(_testDirectory, "a.zip");
        tab.ViewHistory.Record(ViewHistoryEntry.ForArchivePage(archive, "1.jpg"));
        tab.ViewHistory.Record(ViewHistoryEntry.ForArchivePage(archive, "2.jpg"));
        var renamedFiles = new List<string>();
        _fileRenamed = (oldFile, newFile) =>
        {
            renamedFiles.Add(newFile);
            tab.ViewHistory.Rename(oldFile, newFile);
        };
        string? lastRenamedFolder = null;
        _folderRenamed = (oldFolder, _) => lastRenamedFolder = oldFolder;
        var watch = Watch(tab);

        watch.RaiseRenamed("a.zip", "a.zip~RF1.TMP");
        watch.RaiseRenamed("a.zip~RF2.TMP", "a.zip");
        watch.RaiseDeleted("a.zip~RF1.TMP");

        // The events are handled in order, so the second rename handed on means the first one was handled
        await WaitUntilAsync(() => lastRenamedFolder == Path.Combine(_testDirectory, "a.zip~RF2.TMP"));
        Assert.All(tab.ViewHistory.Entries, entry => Assert.Equal(archive, entry.Path));
        Assert.Equal([archive], renamedFiles);
    }

    [Fact]
    public async Task OnFileReplacedThroughTempFile_KeepsTheFileOnceInItsPlace()
    {
        // Arrange: how Windows Explorer saves an edited property, with ReplaceFile
        var files = await FilesOnDiskAsync("a.jpg", "b.jpg");
        var tab = CreateTab(_testDirectory, files, files[0]);
        var before = tab.ImageIterator.Files[0];
        var watch = Watch(tab);

        // Act: the original moves aside, the temp file takes its name, and the backup is deleted
        watch.RaiseRenamed("a.jpg", "a.jpg~RF303ff78.TMP");
        watch.RaiseRenamed("a.jpg~RF1a2b.TMP", "a.jpg");
        watch.RaiseDeleted("a.jpg~RF303ff78.TMP");

        // Assert: the file's entry is replaced in its place, not added again
        await WaitUntilAsync(() => !ReferenceEquals(before, tab.ImageIterator.Files[0]));
        Assert.Equal(["a.jpg", "b.jpg"], tab.ImageIterator.Files.Select(file => file.Name));
    }

    [Fact]
    public async Task OnFileConvertedToAnotherFormat_KeepsTheFilesInOrder()
    {
        // Arrange: converting writes the new file, then deletes the original, while the new file is still being
        // written
        var files = await FilesOnDiskAsync("a.png", "c.jpg");
        var tab = CreateTab(_testDirectory, files, files[1]);
        var convertedPath = Path.Combine(_testDirectory, "b.jpg");
        await File.WriteAllBytesAsync(convertedPath, [], TestContext.Current.CancellationToken);
        var watch = Watch(tab);

        // Act: the original is deleted before the converted file can be read
        watch.RaiseCreated("b.jpg");
        await WaitUntilAsync(() => tab.ImageIterator.Files.Any(f => f.Name == "b.jpg"));
        watch.RaiseDeleted("a.png");
        await Task.Delay(100, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(convertedPath, "dummy content", TestContext.Current.CancellationToken);

        // Assert
        await WaitUntilAsync(() => tab.ImageIterator.Files.Count == 2);
        Assert.Equal(["b.jpg", "c.jpg"], tab.ImageIterator.Files.Select(file => file.Name));
    }

    [Fact]
    public void FileDetailsSource_AskedByTwoTabs_ReadsTheFileOnce()
    {
        var details = new FileDetailsSource(new FileInfo(Path.Combine(_testDirectory, "a.jpg")),
            waitUntilReady: false);

        var first = details.GetAsync(TestContext.Current.CancellationToken);
        var second = details.GetAsync(TestContext.Current.CancellationToken);

        Assert.Same(first, second);
    }

    [Fact]
    public async Task OnFileCreated_OnDisk_ReachesTheTab()
    {
        // Arrange: the watcher PicView uses, on a real folder
        using var service = new FileWatcherService(_cache,
            _thumbnails);
        var existingFile = new FileInfo(Path.Combine(_testDirectory, "existing.jpg"));
        var tab = new TabViewModel(null!, ServicesWith(_cache, service));
        tab.Model = new ImageModel { FileInfo = existingFile };
        tab.Initialize();
        tab.InitializeImageIterator([existingFile]);

        // Act
        var filePath = Path.Combine(_testDirectory, "test.jpg");
        await File.WriteAllTextAsync(filePath, "dummy content", TestContext.Current.CancellationToken);

        // Assert
        await WaitUntilAsync(() => tab.ImageIterator.Files.Any(f => f.FullName == filePath));
    }

    [Fact]
    public async Task OnFileDeleted_LastFile_MakesTheTabFresh()
    {
        // Arrange
        var actionRunner = new RecordingActionRunner();
        var files = await FilesOnDiskAsync("a.jpg", "b.jpg");
        var tab = CreateTab(_testDirectory, files, files[0], WindowWith(actionRunner));
        var watch = Watch(tab);

        // Act
        watch.RaiseDeleted("a.jpg");
        watch.RaiseDeleted("b.jpg");

        // Assert: it no longer browses the folder or shows its file, as a tab that never browsed files
        await WaitUntilAsync(() => tab.Model.FileInfo is null && tab.ViewKind.Value is TabViewKind.StartUpMenu);
        Assert.True(tab.IsFresh);
        Assert.Null(tab.ImageIterator);
        Assert.Null(tab.Model.FileInfo);
        Assert.Null(tab.FileInfo.Value);
        Assert.True(watch.IsDisposed, "A fresh tab follows no folder");
    }

    [Fact]
    public async Task OnFileDeleted_LastFile_ShowsTheStartUpMenuInEveryTabOfTheFolderOnly()
    {
        // Arrange: two tabs in the emptied folder, and the window's active tab in another folder
        var actionRunner = new RecordingActionRunner();
        var window = WindowWith(actionRunner);
        var files = Files("a.jpg");
        var first = CreateTab(_testDirectory, files, files[0], window);
        var second = CreateTab(_testDirectory, files, files[0], window);
        var otherDirectory = Path.Combine(_testDirectory, "other");
        var otherFiles = new List<FileInfo> { new(Path.Combine(otherDirectory, "x.jpg")) };
        var other = CreateTab(otherDirectory, otherFiles, otherFiles[0], window);
        var watch = Watch(first);
        _service.Watch(second);
        _service.Watch(other);

        // Act
        watch.RaiseDeleted("a.jpg");

        // Assert
        await WaitUntilAsync(() => first.Model.FileInfo is null && first.ViewKind.Value is TabViewKind.StartUpMenu &&
                                   second.Model.FileInfo is null && second.ViewKind.Value is TabViewKind.StartUpMenu);
        Assert.True(first.IsFresh);
        Assert.True(second.IsFresh);
        Assert.Single(other.ImageIterator!.Files);
    }

    [Fact]
    public async Task OnSubfolderDeleted_RemovesItsFiles()
    {
        // Arrange: browsing subdirectories, showing a file in the subfolder
        Settings.Sorting.IncludeSubDirectories = true;
        var files = Files("a.jpg", Path.Combine("sub", "b.jpg"), Path.Combine("sub", "c.jpg"), "d.jpg");
        var tab = CreateTab(_testDirectory, files, files[1]);

        // Act
        Watch(tab).RaiseDeleted("sub");

        // Assert
        await WaitUntilAsync(() => tab.ImageIterator!.Files.Count == 2);
        Assert.Equal(["a.jpg", "d.jpg"], tab.ImageIterator!.Files.Select(f => f.Name));
    }

    [Fact]
    public async Task OnSubfolderDeleted_OnDisk_SubfolderSentToTheRecycleBin_RemovesItsFiles()
    {
        // Arrange
        Settings.Sorting.IncludeSubDirectories = true;
        var subfolder = Path.Combine(_testDirectory, "sub");
        Directory.CreateDirectory(subfolder);
        var files = await FilesOnDiskAsync("a.jpg", Path.Combine("sub", "b.jpg"));
        using var service = new FileWatcherService(_cache,
            _thumbnails);
        var tab = new TabViewModel(null!, ServicesWith(_cache, service));
        tab.Model = new ImageModel { FileInfo = files[0] };
        tab.Initialize();
        tab.InitializeImageIterator(files);

        // Act: moved out of the watched folder, as the Recycle Bin does, so no event comes for its files
        var outside = Path.Combine(Path.GetTempPath(), "PicViewTests_Moved_" + Guid.NewGuid());
        Directory.Move(subfolder, outside);

        try
        {
            // Assert
            await WaitUntilAsync(() => tab.ImageIterator!.Files.Count == 1);
            Assert.Equal("a.jpg", tab.ImageIterator!.Files[0].Name);
        }
        finally
        {
            Directory.Delete(outside, true);
        }
    }

    [Fact]
    public async Task OnSubfolderRenamed_ItsFilesFollowIt()
    {
        // Arrange: browsing subdirectories, showing a file in the subfolder
        Settings.Sorting.IncludeSubDirectories = true;
        var files = Files("a.jpg", Path.Combine("sub", "b.jpg"), Path.Combine("sub", "c.jpg"));
        var tab = CreateTab(_testDirectory, files, files[1]);
        var renamed = Path.Combine(_testDirectory, "renamed");

        // Act
        Watch(tab).RaiseRenamed("sub", "renamed");

        // Assert: in the same order, still showing the same file
        await WaitUntilAsync(() => tab.ImageIterator!.Files[1].DirectoryName == renamed);
        Assert.Equal(
            [files[0].FullName, Path.Combine(renamed, "b.jpg"), Path.Combine(renamed, "c.jpg")],
            tab.ImageIterator!.Files.Select(f => f.FullName));
        Assert.Equal(Path.Combine(renamed, "b.jpg"), tab.Model.FileInfo?.FullName);
        Assert.Equal(Path.Combine(renamed, "b.jpg"), tab.FileInfo.Value?.FullName);
    }

    [Fact]
    public async Task OnSubfolderRenamed_RenamesTheHistoryBeforeTheTabsFollow()
    {
        Settings.Sorting.IncludeSubDirectories = true;
        // A file in the watched folder first, as the tab watches the folder of its first file
        var files = Files("a.jpg", Path.Combine("sub", "b.jpg"));
        var tab = CreateTab(_testDirectory, files, files[1]);
        string? shownWhenRenamed = null;
        _folderRenamed = (_, _) => shownWhenRenamed = tab.Model.FileInfo?.FullName;
        var renamed = Path.Combine(_testDirectory, "renamed");

        Watch(tab).RaiseRenamed("sub", "renamed");

        await WaitUntilAsync(() => tab.Model.FileInfo?.DirectoryName == renamed);
        Assert.Equal(files[1].FullName, shownWhenRenamed);
    }

    [Fact]
    public async Task OnSubfolderRenamed_AlsoRenamesItAsAFileBeforeTheTabsFollow()
    {
        // A folder named like an archive: the watcher cannot tell it from one, so the folder is handed on as a file too
        Settings.Sorting.IncludeSubDirectories = true;
        var files = Files("a.jpg", Path.Combine("old.zip", "b.jpg"));
        var tab = CreateTab(_testDirectory, files, files[1]);
        (string Old, string New)? renamedFile = null;
        string? shownWhenRenamed = null;
        _fileRenamed = (oldFile, newFile) =>
        {
            shownWhenRenamed = tab.Model.FileInfo?.FullName;
            renamedFile = (oldFile, newFile);
        };
        var oldFolder = Path.Combine(_testDirectory, "old.zip");
        var renamed = Path.Combine(_testDirectory, "new.zip");

        Watch(tab).RaiseRenamed("old.zip", "new.zip");

        // The tab still follows the folder, and the file rename came first
        await WaitUntilAsync(() => tab.Model.FileInfo?.DirectoryName == renamed);
        Assert.Equal((oldFolder, renamed), renamedFile);
        Assert.Equal(files[1].FullName, shownWhenRenamed);
    }

    [Fact]
    public async Task OnFolderRenamed_EveryTabOfTheFolderFollowsIt()
    {
        // Arrange
        var files = Files("a.jpg", "b.jpg");
        var first = CreateTab(_testDirectory, files, files[1]);
        var second = CreateTab(_testDirectory, files, files[0]);
        var watch = Watch(first);
        _service.Watch(second);
        var renamed = _testDirectory + "_renamed";

        // Act
        watch.RaiseMoved(renamed);

        // Assert: both tabs browse the folder under its new name, showing the same files
        await WaitUntilAsync(() => first.ImageIterator!.Files[0].DirectoryName == renamed &&
                                   second.ImageIterator!.Files[0].DirectoryName == renamed);
        Assert.Equal(Path.Combine(renamed, "b.jpg"), first.Model.FileInfo?.FullName);
        Assert.Equal(Path.Combine(renamed, "a.jpg"), second.Model.FileInfo?.FullName);
        Assert.Equal(Path.Combine(renamed, "b.jpg"), first.FileInfo.Value?.FullName);
    }

    [Fact]
    public async Task OnFolderRenamed_RenamesTheHistoryBeforeTheTabsFollow()
    {
        var files = Files("a.jpg");
        var tab = CreateTab(_testDirectory, files, files[0]);
        string? shownWhenRenamed = null;
        (string Old, string New)? renamedFolder = null;
        _folderRenamed = (oldFolder, newFolder) =>
        {
            shownWhenRenamed = tab.Model.FileInfo?.FullName;
            renamedFolder = (oldFolder, newFolder);
        };
        var moved = _testDirectory + "_renamed";

        Watch(tab).RaiseMoved(moved);

        await WaitUntilAsync(() => tab.Model.FileInfo?.DirectoryName == moved);
        Assert.Equal((_testDirectory, moved), renamedFolder);
        Assert.Equal(files[0].FullName, shownWhenRenamed);
    }

    [Fact]
    public async Task OnFolderRenamed_WatchesTheFolderUnderItsNewName()
    {
        // Arrange
        var files = Files("a.jpg", "b.jpg");
        var first = CreateTab(_testDirectory, files, files[0]);
        var second = CreateTab(_testDirectory, files, files[0]);
        var watch = Watch(first);
        _service.Watch(second);
        var renamed = _testDirectory + "_renamed";

        // Act
        watch.RaiseMoved(renamed);
        await WaitUntilAsync(() => _folderEvents.Watches.Count == 2);
        var restarted = _folderEvents.Watches[^1];
        restarted.RaiseDeleted("b.jpg");

        // Assert: one watch under the new name, which still reaches both tabs
        Assert.True(watch.IsDisposed);
        Assert.Equal(renamed, restarted.Directory);
        await WaitUntilAsync(() => first.ImageIterator!.Files.Count == 1 && second.ImageIterator!.Files.Count == 1);
    }

    [Fact]
    public async Task OnFolderRenamed_OnDisk_TabFollowsIt()
    {
        // Arrange
        var folder = Path.Combine(_testDirectory, "watched");
        Directory.CreateDirectory(folder);
        var file = new FileInfo(Path.Combine(folder, "a.jpg"));
        await File.WriteAllTextAsync(file.FullName, "dummy content", TestContext.Current.CancellationToken);
        using var service = new FileWatcherService(_cache,
            _thumbnails);
        var tab = new TabViewModel(null!, ServicesWith(_cache, service));
        tab.Model = new ImageModel { FileInfo = file };
        tab.Initialize();
        tab.InitializeImageIterator([file]);
        var renamed = Path.Combine(_testDirectory, "renamed");

        // Act
        Directory.Move(folder, renamed);
        await WaitUntilAsync(() => tab.Model.FileInfo?.DirectoryName == renamed);
        var created = Path.Combine(renamed, "b.jpg");
        await File.WriteAllTextAsync(created, "dummy content", TestContext.Current.CancellationToken);

        // Assert: the folder is watched under its new name
        await WaitUntilAsync(() => tab.ImageIterator!.Files.Any(f => f.FullName == created));
    }

    [Fact]
    public async Task OnFolderGone_MakesEveryTabOfTheFolderFresh()
    {
        // Arrange
        var actionRunner = new RecordingActionRunner();
        var window = WindowWith(actionRunner);
        var files = Files("a.jpg", "b.jpg");
        var first = CreateTab(_testDirectory, files, files[0], window);
        var second = CreateTab(_testDirectory, files, files[1], window);
        var watch = Watch(first);
        _service.Watch(second);

        // Act
        watch.RaiseGone();

        // Assert
        await WaitUntilAsync(() => first.Model.FileInfo is null && first.ViewKind.Value is TabViewKind.StartUpMenu &&
                                   second.Model.FileInfo is null && second.ViewKind.Value is TabViewKind.StartUpMenu);
        Assert.Null(first.ImageIterator);
        Assert.Null(second.ImageIterator);
        Assert.True(watch.IsDisposed);
    }

    [Fact]
    public async Task OnFolderGone_OnDisk_FolderSentToTheRecycleBin_MakesTheTabFresh()
    {
        // Arrange: moving the folder away, as the Recycle Bin does, raises no event for its files
        var folder = Path.Combine(_testDirectory, "watched");
        Directory.CreateDirectory(folder);
        var file = new FileInfo(Path.Combine(folder, "a.jpg"));
        await File.WriteAllTextAsync(file.FullName, "dummy content", TestContext.Current.CancellationToken);
        using var service = new FileWatcherService(_cache,
            _thumbnails);
        var actionRunner = new RecordingActionRunner();
        var tab = new TabViewModel(WindowWith(actionRunner), ServicesWith(_cache, service));
        tab.Model = new ImageModel { FileInfo = file };
        tab.Initialize();
        tab.InitializeImageIterator([file]);

        // Act: into another folder, as the Recycle Bin does
        var otherFolder = Path.Combine(_testDirectory, "other");
        Directory.CreateDirectory(otherFolder);
        Directory.Move(folder, Path.Combine(otherFolder, "watched"));

        // Assert
        await WaitUntilAsync(() => tab.Model.FileInfo is null && tab.ViewKind.Value is TabViewKind.StartUpMenu);
        Assert.Null(tab.ImageIterator);
    }

    [Fact]
    public async Task OnFileDeleted_OnDisk_AllFilesAtOnce_MakesTheTabFresh()
    {
        // Arrange: the watcher PicView uses, and a loader that fails for a file that is gone, as PicView's does
        var cache = new SharedImageCache(static f =>
            File.Exists(f.FullName)
                ? new ImageModel { FileInfo = f, Image = new object() }
                : new ImageModel { FileInfo = f, ImageType = ImageType.Invalid });
        using var service = new FileWatcherService(cache,
            _thumbnails);
        var actionRunner = new RecordingActionRunner();
        var files = await FilesOnDiskAsync(Enumerable.Range(1, 30).Select(i => $"{i:D2}.jpg").ToArray());
        var tab = new TabViewModel(WindowWith(actionRunner), ServicesWith(cache, service));
        tab.Model = new ImageModel { FileInfo = files[0] };
        tab.Initialize();
        tab.InitializeImageIterator(files);

        // Act
        foreach (var file in files)
        {
            File.Delete(file.FullName);
        }

        // Assert
        await WaitUntilAsync(() => tab.Model.FileInfo is null && tab.ViewKind.Value is TabViewKind.StartUpMenu);
        Assert.True(tab.IsFresh);
        Assert.Null(tab.ImageIterator);
    }

    // Whether a thumbnail of the path is kept: the suite's thumbnails give none of their own
    private bool IsKept(string path) =>
        _thumbnails.GetQuickAsync(new FileInfo(path), 100).AsTask().GetAwaiter().GetResult() is not null;

    // A tab's services with the suite's fakes and the given cache and watcher
    private TabServices ServicesWith(SharedImageCache cache, IFileWatcherService watcher) =>
        TestTabServices.For(cache, null, watcher);

    private static MainWindowViewModel WindowWith(RecordingActionRunner actionRunner) =>
        new(null!, null!, null!, null!, null!) { ActionRunner = actionRunner };

    /// <summary>
    /// Files that exist, as a gallery load reads each file's size and date.
    /// </summary>
    private async Task<List<FileInfo>> FilesOnDiskAsync(params string[] names)
    {
        foreach (var name in names)
        {
            await WriteFileAsync(name);
        }
        return Files(names);
    }

    /// <summary>
    /// Writes a file the folder event is about, so waiting for it to be ready ends at once.
    /// </summary>
    private async Task<string> WriteFileAsync(string name)
    {
        var path = Path.Combine(_testDirectory, name);
        await File.WriteAllTextAsync(path, "dummy content", TestContext.Current.CancellationToken);
        return path;
    }

    private FakeFolderWatch Watch(TabViewModel tab)
    {
        _service.Watch(tab);
        return _folderEvents.Watches.Single(w => w.Directory == _testDirectory);
    }

    private List<FileInfo> Files(params string[] names) =>
        names.Select(name => new FileInfo(Path.Combine(_testDirectory, name))).ToList();

    private TabViewModel CreateTab(string directory, List<FileInfo>? files = null, FileInfo? shown = null,
        MainWindowViewModel? window = null)
    {
        var tab = new TabViewModel(window!, ServicesWith(_cache, _service));
        // Watch() finds the directory from the model, so give it a file in that directory
        var dummyFile = new FileInfo(Path.Combine(directory, "placeholder.png"));
        tab.Model = new ImageModel { FileInfo = dummyFile };

        tab.Initialize();
        if (files is not null)
        {
            // Watches the folder with the tab's own watcher, this service, as a tab that listed its files does. A tab
            // created without files watches nothing, so a test that needs one tab to watch first creates it first
            tab.InitializeImageIterator(files);
            tab.Model = new ImageModel { FileInfo = shown ?? files[0] };
        }
        return tab;
    }

    /// <summary>
    /// Waits for the events raised to be handled, which can finish on another thread.
    /// </summary>
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = Environment.TickCount64 + 5000;
        while (!condition())
        {
            Assert.True(Environment.TickCount64 < deadline, "The folder event was not handled in time");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    public void Dispose()
    {
        _service.Dispose();
        if (Directory.Exists(_testDirectory))
        {
            try
            {
                Directory.Delete(_testDirectory, true);
            }
            catch { /* Best effort cleanup */ }
        }
    }

    // Mocks
    private sealed class FakeFolderEvents : IFolderEvents
    {
        public List<FakeFolderWatch> Watches { get; } = [];
        public bool HasNoneLeft { get; set; }

        public IFolderWatch Watch(string directory, bool includeSubdirectories)
        {
            if (HasNoneLeft)
            {
                throw new IOException("The configured user limit has been reached");
            }

            var watch = new FakeFolderWatch(directory, includeSubdirectories);
            Watches.Add(watch);
            return watch;
        }
    }

    private sealed class FakeFolderWatch(string directory, bool includeSubdirectories) : IFolderWatch
    {
        private readonly Subject<FileSystemEventArgs> _created = new();
        private readonly Subject<FileSystemEventArgs> _changed = new();
        private readonly Subject<RenamedEventArgs> _renamed = new();
        private readonly Subject<FileSystemEventArgs> _deleted = new();
        private readonly Subject<Unit> _gone = new();
        private readonly Subject<string> _moved = new();

        public string Directory { get; } = directory;
        public bool IncludesSubdirectories { get; } = includeSubdirectories;
        public bool IsDisposed { get; private set; }

        public Observable<FileSystemEventArgs> Created => _created;
        public Observable<FileSystemEventArgs> Changed => _changed;
        public Observable<RenamedEventArgs> Renamed => _renamed;
        public Observable<FileSystemEventArgs> Deleted => _deleted;
        public Observable<Unit> Gone => _gone;
        public Observable<string> Moved => _moved;

        public void RaiseCreated(string name) =>
            _created.OnNext(new FileSystemEventArgs(WatcherChangeTypes.Created, Directory, name));

        public void RaiseChanged(string name) =>
            _changed.OnNext(new FileSystemEventArgs(WatcherChangeTypes.Changed, Directory, name));

        public void RaiseRenamed(string oldName, string newName) =>
            _renamed.OnNext(new RenamedEventArgs(WatcherChangeTypes.Renamed, Directory, newName, oldName));

        public void RaiseDeleted(string name) =>
            _deleted.OnNext(new FileSystemEventArgs(WatcherChangeTypes.Deleted, Directory, name));

        public void RaiseGone() => _gone.OnNext(Unit.Default);

        public void RaiseMoved(string newDirectory) => _moved.OnNext(newDirectory);

        public void Dispose()
        {
            IsDisposed = true;
            _created.Dispose();
            _changed.Dispose();
            _renamed.Dispose();
            _deleted.Dispose();
            _gone.Dispose();
            _moved.Dispose();
        }
    }



    private class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }
}
