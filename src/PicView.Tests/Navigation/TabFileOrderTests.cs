using System.Collections.Concurrent;
using System.Collections.Specialized;
using ObservableCollections;
using PicView.Avalonia.StartUp;
using PicView.Core.FileSorting;
using PicView.Core.Gallery;
using PicView.Core.IPlatform;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Navigation.Interfaces;
using PicView.Core.Titles;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Tests.Navigation;

/// <summary>
/// A tab keeps its files in its Listed Directory's File Order: sorted again when the order changes, listed from
/// another tab or in the file manager's order, and dated by the Date rule in effect.
/// </summary>
[Collection("Sequential")]
public class TabFileOrderTests : TabFixture
{
    [Fact]
    public async Task ResortAsync_AskedAgainWhileOneRuns_EndsInTheLastOrderAsked()
    {
        using var platform = new GatedPlatform();
        ComposeServices(platform);
        CreateFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;
        Assert.True((await tab.Load.LoadAsync(_folder)).IsLoaded);
        await tab.Order.Settled;

        // Names descending holds at its first comparison of names, while size descending and then size ascending are
        // asked for. Each sort asks the tab before it returns, so they are asked in this order
        platform.Close();
        var descending = window.WindowTabs.SortAsync(ascending: false).AsTask();
        await platform.Comparing.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        var bySizeDescending = window.WindowTabs.SortAsync(SortFilesBy.FileSize).AsTask();
        var bySize = window.WindowTabs.SortAsync(ascending: true).AsTask();
        platform.Open();
        await Task.WhenAll(descending, bySizeDescending, bySize).WaitAsync(WaitLimit,
            TestContext.Current.CancellationToken);
        await tab.Order.Settled;

        Assert.Equal(BySize, NamesOf(tab));
        Assert.Equal(new FileOrder(SortFilesBy.FileSize, true), tab.ImageIterator!.Ordering.Order);
    }

    [Fact]
    public async Task Load_FreshTabOpeningAFolder_WhileTheDefaultOrderChanges_EndsInTheNewOrder()
    {
        using var platform = new GatedPlatform();
        ComposeServices(platform);
        CreateFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;

        platform.Close();
        var opening = Task.Run(() => tab.Load.LoadAsync(_folder).AsTask());
        await platform.Comparing.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        await window.WindowTabs.SortAsync(SortFilesBy.FileSize);
        platform.Open();
        Assert.True((await opening).IsLoaded);
        await tab.Order.Sorted;

        Assert.Equal(BySize, NamesOf(tab));
        Assert.Equal(new FileOrder(SortFilesBy.FileSize, true), tab.ImageIterator!.Ordering.Order);
    }

    [Fact]
    public async Task Load_OpeningAFile_WhileTheDefaultOrderChanges_EndsInTheNewOrder()
    {
        using var platform = new GatedPlatform();
        ComposeServices(platform);
        CreateFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;

        platform.Close();
        var opening = Task.Run(() => tab.Load.LoadAsync(PathOf("c.jpg")).AsTask());
        await platform.Comparing.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        await window.WindowTabs.SortAsync(SortFilesBy.FileSize);
        platform.Open();
        Assert.True((await opening).IsLoaded);
        await tab.Order.Sorted;

        Assert.Equal(BySize, NamesOf(tab));
        Assert.Equal("c.jpg", ListedAtShownIndex(tab));
        Assert.Equal(new FileOrder(SortFilesBy.FileSize, true), tab.ImageIterator!.Ordering.Order);
    }

    [Fact]
    public async Task Load_BrowsingTabListingAgain_WhileItsDirectorysOrderChanges_EndsInTheNewOrder()
    {
        using var platform = new GatedPlatform();
        ComposeServices(platform);
        CreateFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(tab, "c.jpg");

        platform.Close();
        var relisting = Task.Run(() =>
            tab.Load.LoadAsync(PathOf("c.jpg"), new LoadOptions(Relist: true)).AsTask());
        await platform.Comparing.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        // The tab sorts the list it has while the relist lists in the order it began with
        var sorting = window.WindowTabs.SortAsync(SortFilesBy.FileSize).AsTask();
        platform.Open();
        Assert.True((await relisting).IsLoaded);
        await sorting;
        await tab.Order.Sorted;

        Assert.Equal(BySize, NamesOf(tab));
        Assert.Equal("c.jpg", ListedAtShownIndex(tab));
        Assert.Equal(new FileOrder(SortFilesBy.FileSize, true), tab.ImageIterator!.Ordering.Order);
    }

    [Fact]
    public async Task Load_IntoADirectoryAnotherTabListsSortedWhileItLists_EndsInThatDirectorysOrder()
    {
        using var platform = new GatedPlatform();
        ComposeServices(platform);
        CreateFiles();
        var window = CreateWindow();
        await OpenAsync(window.WindowTabs.ActiveTab.Value, "a.jpg");
        var tab = window.WindowTabs.CreateTab();
        var bySize = new FileOrder(SortFilesBy.FileSize, true);

        platform.Close();
        var opening = Task.Run(() => tab.Load.LoadAsync(PathOf("c.jpg")).AsTask());
        await platform.Comparing.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        // The directory alone, so the tab that lists it meanwhile has nothing but the directory to hear it from
        var sorting = _core.Services!.Orders.SetAsync(_folder, bySize).AsTask();
        platform.Open();
        Assert.True((await opening).IsLoaded);
        await sorting;
        await tab.Order.Sorted;

        Assert.Equal(BySize, NamesOf(tab));
        Assert.Equal("c.jpg", ListedAtShownIndex(tab));
        Assert.Equal(bySize, tab.ImageIterator!.Ordering.Order);
    }

    [Fact]
    public async Task Load_GivenFilesListedInAnOlderOrder_EndsInTheirDirectorysOrder()
    {
        ComposeServices();
        CreateFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;
        // Listed by name, as App Start lists a folder, before the order became by size
        var byName = new FileOrdering(new FileOrder(SortFilesBy.Name, true), string.CompareOrdinal);
        var files = FileListRetriever.RetrieveFiles(new FileInfo(PathOf("a.jpg")), byName);
        await window.WindowTabs.SortAsync(SortFilesBy.FileSize);

        var result = await tab.Load.LoadAsync(PathOf("c.jpg"), new LoadOptions(Listing: new Listing(files, byName, null, false, null)));
        Assert.True(result.IsLoaded);
        await tab.Order.Sorted;

        Assert.Equal(BySize, NamesOf(tab));
        Assert.Equal("c.jpg", ListedAtShownIndex(tab));
        Assert.Equal(new FileOrder(SortFilesBy.FileSize, true), tab.ImageIterator!.Ordering.Order);
    }

    [Fact]
    public async Task Load_SideBySide_ResortedWhileThePartnerDecodes_CachesEachModelUnderItsFile_AndShowsTheListsPair()
    {
        ComposeServices();
        CreateFiles();
        var window = CreateWindow();
        window.WindowSettings.IsSideBySide.Value = true;
        var tab = window.WindowTabs.ActiveTab.Value;
        // By name b shows beside c; by size b is first, beside d
        var partner = HoldDecode("c.jpg");

        var opening = Task.Run(() => tab.Load.LoadAsync(PathOf("b.jpg")).AsTask());
        await DecodeRequestedOf("c.jpg").Task.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        await window.WindowTabs.SortAsync(SortFilesBy.FileSize);
        partner.SetResult(new ImageModel { FileInfo = new FileInfo(PathOf("c.jpg")) });
        Assert.True((await opening).IsLoaded);
        await tab.Order.Sorted;

        Assert.Equal(BySize, NamesOf(tab));
        foreach (var name in BySize)
        {
            if (_core.SharedCache.TryGetReady(new FileInfo(PathOf(name)), out var cached))
            {
                Assert.Equal(name, cached.FileInfo?.Name);
            }
        }

        Assert.Equal("b.jpg", tab.Model?.FileInfo?.Name);
        Assert.Equal("d.jpg", tab.SecondaryModel?.FileInfo?.Name);
    }

    [Fact]
    public async Task Sort_SideBySide_ResortedBeforeAStepsPairShows_ShowsThePairAtTheIteratorsPosition()
    {
        Settings.Navigation.PositiveIterations = 0;
        Settings.Navigation.NegativeIterations = 0;
        ComposeServices();
        // By name a, b, c, d; by size c, a, b, d, so the shown pair a, b is still a pair, and the step's c is first
        CreateFiles(("a.jpg", 10), ("b.jpg", 20), ("c.jpg", 5), ("d.jpg", 30));
        var window = CreateWindow();
        window.WindowSettings.IsSideBySide.Value = true;
        var tab = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(tab, "a.jpg").WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        Assert.Equal("b.jpg", tab.SecondaryModel?.FileInfo?.Name);
        var iterator = tab.ImageIterator!;
        var partner = HoldDecode("d.jpg");

        // A Next to c and d, which makes c current before its pair shows
        var step = iterator.NavigateAsync(NavigateTo.Next, SkipAmount.One, new CancellationTokenSource()).AsTask();
        Assert.Equal("c.jpg", ListedAtShownIndex(tab));
        // The load's check of the pair it showed may run only now and wait for d, which must not hold up the sort
        await window.WindowTabs.SortAsync(SortFilesBy.FileSize).AsTask()
            .WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        await tab.Order.Sorted.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        partner.SetResult(new ImageModel { FileInfo = new FileInfo(PathOf("d.jpg")) });
        await step.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        Assert.Equal(["c.jpg", "a.jpg", "b.jpg", "d.jpg"], NamesOf(tab));
        Assert.Equal(iterator.Files[iterator.CurrentIndex].Name, tab.Model?.FileInfo?.Name);
        Assert.Equal(iterator.Files[iterator.SecondaryCurrentIndex].Name, tab.SecondaryModel?.FileInfo?.Name);
        Assert.Equal("c.jpg", tab.Model?.FileInfo?.Name);
        Assert.Equal("a.jpg", tab.SecondaryModel?.FileInfo?.Name);
    }

    [Fact]
    public async Task Sort_SideBySide_AskedAgainWhileTheNewPairDecodes_SortsWithoutWaitingForIt()
    {
        Settings.Navigation.PositiveIterations = 0;
        Settings.Navigation.NegativeIterations = 0;
        ComposeServices();
        CreateFiles(("a.jpg", 10), ("b.jpg", 20), ("c.jpg", 5), ("d.jpg", 30));
        var window = CreateWindow();
        window.WindowSettings.IsSideBySide.Value = true;
        var tab = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(tab, "a.jpg").WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        await tab.Order.Sorted.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        await window.WindowTabs.SortAsync(SortFilesBy.FileSize).AsTask()
            .WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        // By size descending d, b, a, c, so a shows beside c, whose decode is slow
        var partner = HoldDecode("c.jpg");
        var descending = window.WindowTabs.SortAsync(ascending: false).AsTask();
        await DecodeRequestedOf("c.jpg").Task.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        // By name descending d, c, b, a, so the last file a shows in the pair b, a
        await window.WindowTabs.SortAsync(SortFilesBy.Name).AsTask()
            .WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        partner.SetResult(new ImageModel { FileInfo = new FileInfo(PathOf("c.jpg")) });
        await descending.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        Assert.Equal(["d.jpg", "c.jpg", "b.jpg", "a.jpg"], NamesOf(tab));
        Assert.Equal("b.jpg", tab.Model?.FileInfo?.Name);
        Assert.Equal("a.jpg", tab.SecondaryModel?.FileInfo?.Name);
    }

    [Fact]
    public async Task SortAsync_WhileFollowingTheFileManager_ChangesNoOrder()
    {
        // A platform with a file manager, so following is in effect and not only stored
        ComposeServices(fileManager: new FakeFileManager());
        CreateFiles();
        SetFollowing(true);
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;
        Assert.True((await tab.Load.LoadAsync(_folder)).IsLoaded);
        await tab.Order.Settled;
        var defaultOrder = DirectoryOrders.Default;
        var folderOrder = _core.Services!.Orders.OrderOf(_folder);

        await window.WindowTabs.SortAsync(SortFilesBy.FileSize);
        await window.WindowTabs.SortAsync(ascending: false);

        Assert.Equal(defaultOrder, DirectoryOrders.Default);
        Assert.Equal(folderOrder, _core.Services!.Orders.OrderOf(_folder));
    }

    [Fact]
    public async Task CheckMarks_OfATabThatListsNothing_DeriveFromTheDefaultFileOrder_WhichASortThereSets()
    {
        Settings.Sorting.SortPreference = (int)SortFilesBy.FileSize;
        Settings.Sorting.Ascending = false;
        var tabs = CreateWindow().WindowTabs;

        Assert.Equal([false, true, false, false, false, false, false, false], CheckMarksOf(tabs));
        Assert.False(tabs.IsAscending.Value);

        await tabs.SortAsync(SortFilesBy.Random);
        await tabs.SortAsync(ascending: true);

        Assert.Equal([false, false, false, false, false, false, true, false], CheckMarksOf(tabs));
        Assert.True(tabs.IsAscending.Value);
        Assert.Equal(new FileOrder(SortFilesBy.Random, true), DirectoryOrders.Default);
    }

    [Fact]
    public async Task CheckMarks_SortedByDate_MarkDateAlone()
    {
        ComposeServices();
        CreateFiles();
        var window = CreateWindow();
        await OpenAsync(window.WindowTabs.ActiveTab.Value, "a.jpg");

        await window.WindowTabs.SortAsync(SortFilesBy.Date);

        Assert.Equal([false, false, false, false, false, false, false, true], CheckMarksOf(window.WindowTabs));
        Assert.Equal(SortFilesBy.Date, window.WindowTabs.ActiveTab.Value.ImageIterator!.Ordering.Order.By);
    }

    [Fact]
    public async Task CheckMarks_OfAClosedWindow_NoLongerFollowTheDirectoryOrders()
    {
        ComposeServices();
        var closed = CreateWindow();
        var open = CreateWindow();
        closed.WindowTabs.TearDown();

        await open.WindowTabs.SortAsync(SortFilesBy.FileSize);

        Assert.True(open.WindowTabs.IsSortedByFileSize.Value);
        // The orders are the application's and outlive the window, which must not be held by following them
        Assert.False(closed.WindowTabs.IsSortedByFileSize.Value);
        Assert.True(closed.WindowTabs.IsSortedByName.Value);
    }

    [Fact]
    public async Task CheckMarks_AreThoseOfTheActiveTabsDirectory_InEachWindow()
    {
        ComposeServices();
        CreateFiles();
        CreateOtherFiles();
        var sorted = CreateWindow();
        var other = CreateWindow();
        await OpenAsync(sorted.WindowTabs.ActiveTab.Value, "a.jpg");
        await OpenInOtherAsync(other.WindowTabs.ActiveTab.Value, "a.jpg");

        await sorted.WindowTabs.SortAsync(SortFilesBy.LastWriteTime);
        await sorted.WindowTabs.SortAsync(ascending: false);

        Assert.Equal([false, false, false, false, false, true, false, false], CheckMarksOf(sorted.WindowTabs));
        Assert.False(sorted.WindowTabs.IsAscending.Value);
        Assert.Equal([true, false, false, false, false, false, false, false], CheckMarksOf(other.WindowTabs));
        Assert.True(other.WindowTabs.IsAscending.Value);
    }

    [Fact]
    public async Task CheckMarks_FollowTheActiveTab_AndTheDirectoryItListsNext()
    {
        ComposeServices();
        CreateFiles();
        CreateOtherFiles();
        var window = CreateWindow();
        var first = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(first, "a.jpg");
        await window.WindowTabs.SortAsync(SortFilesBy.FileSize);
        var second = window.WindowTabs.CreateTab();
        await OpenInOtherAsync(second, "a.jpg");
        await _core.Services!.Orders.SetAsync(OtherFolder, new FileOrder(SortFilesBy.Extension, false));

        Assert.Equal([false, false, false, true, false, false, false, false], CheckMarksOf(window.WindowTabs));
        Assert.False(window.WindowTabs.IsAscending.Value);

        window.WindowTabs.ActiveTab.Value = first;

        Assert.Equal([false, true, false, false, false, false, false, false], CheckMarksOf(window.WindowTabs));
        Assert.True(window.WindowTabs.IsAscending.Value);

        // The first tab goes to the other directory, whose order it takes and shows
        await OpenInOtherAsync(first, "b.jpg");

        Assert.Equal([false, false, false, true, false, false, false, false], CheckMarksOf(window.WindowTabs));
        Assert.Equal(new FileOrder(SortFilesBy.Extension, false), first.ImageIterator!.Ordering.Order);
    }

    [Fact]
    public async Task FolderRenamed_TheDirectoryKeepsItsOrderUnderItsNewName()
    {
        ComposeServices();
        CreateFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(tab, "a.jpg");
        var orders = _core.Services!.Orders;
        var bySize = new FileOrder(SortFilesBy.FileSize, true);
        await orders.SetAsync(_folder, bySize);
        var renamed = _folder + "_renamed";

        await tab.OnFolderChangedAsync(new FolderChange(FolderChangeKind.FolderRenamed, new FileInfo(renamed), _folder,
                new FileDetailsSource(new FileInfo(renamed), false)),
            TestContext.Current.CancellationToken);

        Assert.Equal(renamed, tab.Order.ListedDirectory.CurrentValue);
        Assert.Equal(bySize, orders.OrderOf(renamed));
        Assert.Equal([renamed], orders.Listed());
    }

    #region A Load reuses a listing another tab holds

    [Fact]
    public async Task Load_IntoADirectoryAnotherTabListsAndWatches_TakesThatTabsFilesInTheirOrder()
    {
        ComposeServices(watcher: new WatchingFileWatcher());
        CreateFiles();
        var window = CreateWindow();
        var first = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(first, "a.jpg");
        await window.WindowTabs.SortAsync(SortFilesBy.FileSize);
        var second = window.WindowTabs.CreateTab();

        await OpenAsync(second, "c.jpg");

        Assert.True(HaveTheSameFiles(first, second));
        Assert.Equal(BySize, NamesOf(second));
        Assert.Equal(new FileOrder(SortFilesBy.FileSize, true), second.ImageIterator!.Ordering.Order);
        Assert.Equal("c.jpg", ListedAtShownIndex(second));
        Assert.Equal(_folder, second.Order.ListedDirectory.CurrentValue);
        // Equal lists, not one list: each tab has its own
        Assert.NotSame(first.ImageIterator!.Files, second.ImageIterator.Files);
    }

    [Fact]
    public async Task Load_OfAFolderAnotherTabListsAndWatches_TakesThatTabsFiles()
    {
        ComposeServices(watcher: new WatchingFileWatcher());
        CreateFiles();
        var window = CreateWindow();
        var first = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(first, "c.jpg");
        var second = window.WindowTabs.CreateTab();

        Assert.True((await second.Load.LoadAsync(_folder)).IsLoaded);

        Assert.True(HaveTheSameFiles(first, second));
        Assert.Equal("a.jpg", second.FileInfo.CurrentValue?.Name);
    }

    [Fact]
    public async Task Load_AfterTakingAnotherTabsFiles_ChangesOfOneListLeaveTheOtherAlone()
    {
        ComposeServices(watcher: new WatchingFileWatcher());
        CreateFiles();
        var window = CreateWindow();
        var first = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(first, "a.jpg");
        var second = window.WindowTabs.CreateTab();
        await OpenAsync(second, "c.jpg");

        second.ImageIterator!.Remove(PathOf("d.jpg"));

        Assert.Equal(ByName, NamesOf(first));
        Assert.Equal(["a.jpg", "b.jpg", "c.jpg"], NamesOf(second));
    }

    [Fact]
    public async Task Load_IntoADirectoryAnotherTabListsButDoesNotWatch_ListsItFromTheDisk()
    {
        // The suite's watcher cannot tell what a tab watches, so no list is one a watch has kept
        ComposeServices();
        CreateFiles();
        var window = CreateWindow();
        var first = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(first, "a.jpg");
        var second = window.WindowTabs.CreateTab();

        await OpenAsync(second, "c.jpg");

        Assert.Equal(ByName, NamesOf(second));
        Assert.False(HaveTheSameFiles(first, second));
    }

    [Fact]
    public async Task Load_OfAFileTheOtherTabsListLacks_ListsTheDirectoryFromTheDisk()
    {
        ComposeServices(watcher: new WatchingFileWatcher());
        CreateFiles();
        var window = CreateWindow();
        var first = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(first, "a.jpg");
        // Written after the first tab listed, and its watch has not said so
        File.WriteAllBytes(PathOf("e.jpg"), new byte[5]);
        var second = window.WindowTabs.CreateTab();

        await OpenAsync(second, "e.jpg");

        Assert.Equal(["a.jpg", "b.jpg", "c.jpg", "d.jpg", "e.jpg"], NamesOf(second));
        Assert.Equal(ByName, NamesOf(first));
    }

    [Fact]
    public async Task Load_WithSubdirectoriesIncludedSinceTheOtherTabListed_ListsTheDirectoryFromTheDisk()
    {
        ComposeServices(watcher: new WatchingFileWatcher());
        CreateFiles();
        Directory.CreateDirectory(PathOf("sub"));
        File.WriteAllBytes(Path.Combine(PathOf("sub"), "z.jpg"), new byte[5]);
        var window = CreateWindow();
        var first = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(first, "a.jpg");
        // The record alone, so the first tab does not list again as it does when the setting is toggled
        Settings.Sorting.IncludeSubDirectories = true;
        var second = window.WindowTabs.CreateTab();

        await OpenAsync(second, "c.jpg");

        Assert.Equal(["a.jpg", "b.jpg", "c.jpg", "d.jpg", "z.jpg"], NamesOf(second));
        Assert.Equal(ByName, NamesOf(first));
        Assert.True(second.Order.IsListedWithSubdirectories);
        Assert.False(first.Order.IsListedWithSubdirectories);
    }

    [Fact]
    public async Task Relist_WithAnotherTabOnTheDirectory_ListsItFromTheDisk()
    {
        ComposeServices(watcher: new WatchingFileWatcher());
        CreateFiles();
        var window = CreateWindow();
        var first = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(first, "a.jpg");
        var second = window.WindowTabs.CreateTab();
        await OpenAsync(second, "c.jpg");
        // Neither watch says so, as a missed file event
        File.WriteAllBytes(PathOf("e.jpg"), new byte[5]);

        var relisted = await second.Load.LoadAsync(PathOf("c.jpg"), new LoadOptions(Relist: true));

        Assert.True(relisted.IsLoaded);
        Assert.Equal(["a.jpg", "b.jpg", "c.jpg", "d.jpg", "e.jpg"], NamesOf(second));
        Assert.Equal("c.jpg", ListedAtShownIndex(second));
    }

    [Fact]
    public async Task Load_IntoAnotherDirectoryThanTheOtherTabLists_TakesNothingFromIt()
    {
        ComposeServices(watcher: new WatchingFileWatcher());
        CreateFiles();
        CreateOtherFiles();
        var window = CreateWindow();
        var first = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(first, "a.jpg");
        var second = window.WindowTabs.CreateTab();

        await OpenInOtherAsync(second, "a.jpg");

        Assert.Equal(OtherFolder, second.ImageIterator!.Files[0].DirectoryName);
        Assert.Equal(_folder, first.ImageIterator!.Files[0].DirectoryName);
    }

    #endregion

    #region A Load follows the file manager's order

    [Fact]
    public async Task Load_OfAFolderTheFileManagerShowsBySize_ListsItBySize_AndLeavesTheDefaultAlone()
    {
        SetFollowing(true);
        var fileManager = new FakeFileManager();
        fileManager.Shown[_folder] = BySizeOrder;
        ComposeServices(fileManager: fileManager);
        CreateFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;

        await OpenAsync(tab, "c.jpg");
        await tab.Order.Sorted;

        Assert.Equal(BySize, NamesOf(tab));
        Assert.Equal("c.jpg", ListedAtShownIndex(tab));
        Assert.Equal(BySizeOrder, _core.Services!.Orders.OrderOf(_folder));
        Assert.Equal(ByNameOrder, DirectoryOrders.Default);
        Assert.Equal([_folder], fileManager.Asked);
        Assert.True(window.WindowTabs.IsSortedByFileSize.Value);
    }

    [Fact]
    public async Task Load_OfAnOpenedFolderTheFileManagerShowsDescending_ListsItDescending()
    {
        SetFollowing(true);
        var fileManager = new FakeFileManager();
        fileManager.Shown[_folder] = new FileOrder(SortFilesBy.Name, false);
        ComposeServices(fileManager: fileManager);
        CreateFiles();
        var tab = CreateWindow().WindowTabs.ActiveTab.Value;

        Assert.True((await tab.Load.LoadAsync(_folder)).IsLoaded);
        await tab.Order.Sorted;

        Assert.Equal(ByName.Reverse(), NamesOf(tab));
        Assert.Equal("d.jpg", tab.FileInfo.CurrentValue?.Name);
    }

    [Fact]
    public async Task Reload_OfAFolderSortedInTheFileManagerSince_ListsItInTheNewOrder_AndShowsTheSameFile()
    {
        SetFollowing(true);
        var fileManager = new FakeFileManager();
        ComposeServices(fileManager: fileManager);
        CreateFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(tab, "c.jpg");
        Assert.Equal(ByName, NamesOf(tab));
        fileManager.Shown[_folder] = BySizeOrder;

        await window.WindowTabs.ReloadAsync(checksFileOrder: true);

        Assert.Equal(BySize, NamesOf(tab));
        Assert.Equal("c.jpg", ListedAtShownIndex(tab));
        Assert.Equal(BySizeOrder, _core.Services!.Orders.OrderOf(_folder));
        Assert.Equal(ByNameOrder, DirectoryOrders.Default);
    }

    [Fact]
    public async Task Reload_WithFollowingOff_DoesNotAskTheFileManager()
    {
        SetFollowing(false);
        var fileManager = new FakeFileManager();
        fileManager.Shown[_folder] = BySizeOrder;
        ComposeServices(fileManager: fileManager);
        CreateFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(tab, "c.jpg");

        await window.WindowTabs.ReloadAsync(checksFileOrder: true);

        Assert.Equal(ByName, NamesOf(tab));
        Assert.Empty(fileManager.Asked);
    }

    [Fact]
    public async Task Load_WithFollowingOff_DoesNotAskTheFileManager()
    {
        SetFollowing(false);
        var fileManager = new FakeFileManager();
        fileManager.Shown[_folder] = BySizeOrder;
        ComposeServices(fileManager: fileManager);
        CreateFiles();
        var tab = CreateWindow().WindowTabs.ActiveTab.Value;

        await OpenAsync(tab, "c.jpg");

        Assert.Equal(ByName, NamesOf(tab));
        Assert.Empty(fileManager.Asked);
    }

    [Fact]
    public async Task Load_OfAFolderTheFileManagerDoesNotShow_UsesTheDefaultFileOrder()
    {
        SetFollowing(true);
        var fileManager = new FakeFileManager();
        ComposeServices(fileManager: fileManager);
        CreateFiles();
        TestOrderings.SetDefault(SortFilesBy.FileSize, false);
        var tab = CreateWindow().WindowTabs.ActiveTab.Value;

        await OpenAsync(tab, "c.jpg");

        Assert.Equal(BySize.Reverse(), NamesOf(tab));
        Assert.Equal([_folder], fileManager.Asked);
    }

    // The file manager's order was taken at load; the user then turns following off and sorts by hand
    private void StopFollowing(MainWindowViewModel window)
    {
        SetFollowing(false);
        Assert.True(window.Availability.CanSort.Value);
    }

    [Fact]
    public async Task Load_IntoADirectoryAnotherTabSortedByHand_TheFileManagersOrderWins_ForBothTabs()
    {
        SetFollowing(true);
        var fileManager = new FakeFileManager();
        ComposeServices(fileManager: fileManager);
        CreateFiles();
        var window = CreateWindow();
        var first = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(first, "a.jpg");
        StopFollowing(window);
        await window.WindowTabs.SortAsync(SortFilesBy.FileSize);
        Assert.Equal(BySizeOrder, DirectoryOrders.Default);
        // Following again, and sorted in the file manager since, where the second file is opened from
        SetFollowing(true);
        var shown = new FileOrder(SortFilesBy.Name, false);
        fileManager.Shown[_folder] = shown;
        var second = window.WindowTabs.CreateTab();

        await OpenAsync(second, "c.jpg");
        await second.Order.Sorted;
        await first.Order.Sorted;

        Assert.Equal(ByName.Reverse(), NamesOf(second));
        Assert.Equal(ByName.Reverse(), NamesOf(first));
        Assert.Equal("a.jpg", ListedAtShownIndex(first));
        Assert.Equal(shown, _core.Services!.Orders.OrderOf(_folder));
        // The sort by hand is still the default, which the file manager's order never becomes
        Assert.Equal(BySizeOrder, DirectoryOrders.Default);
    }

    [Fact]
    public async Task Sort_FromTheMenu_AfterTheFileManagersOrderWasTaken_SetsTheDirectorysOrder()
    {
        SetFollowing(true);
        var fileManager = new FakeFileManager();
        fileManager.Shown[_folder] = BySizeOrder;
        ComposeServices(fileManager: fileManager);
        CreateFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(tab, "c.jpg");
        await tab.Order.Sorted;

        StopFollowing(window);
        await window.WindowTabs.SortAsync(SortFilesBy.Name);

        Assert.Equal(ByName, NamesOf(tab));
        Assert.Equal([_folder], fileManager.Asked);
    }

    [Fact]
    public async Task Sort_OfTheDirectionOnly_InAFolderInTheFileManagersOrder_LeavesTheDefaultsFieldAlone()
    {
        SetFollowing(true);
        var fileManager = new FakeFileManager();
        fileManager.Shown[_folder] = BySizeOrder;
        ComposeServices(fileManager: fileManager);
        CreateFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(tab, "c.jpg");
        await tab.Order.Sorted;

        StopFollowing(window);
        await window.WindowTabs.SortAsync(ascending: false);

        // The folder is by size, as the file manager shows it, now descending; size was never chosen here
        Assert.Equal(BySize.Reverse(), NamesOf(tab));
        Assert.Equal(new FileOrder(SortFilesBy.Name, false), DirectoryOrders.Default);
    }

    [Fact]
    public async Task Record_OnAClosedTab_ListsNothing()
    {
        ComposeServices();
        CreateFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.CreateTab();
        await OpenAsync(tab, "a.jpg");
        window.WindowTabs.CloseTab(tab);

        // As a Load that passed its last check before the tab closed
        tab.Order.Record(_folder);

        Assert.Null(tab.Order.ListedDirectory.CurrentValue);
        Assert.Empty(_core.Services!.Orders.Listed());
    }

    [Fact]
    public async Task Relist_AsksTheFileManagerAgain_AndTakesItsNewOrder()
    {
        SetFollowing(true);
        var fileManager = new FakeFileManager();
        ComposeServices(fileManager: fileManager);
        CreateFiles();
        var tab = CreateWindow().WindowTabs.ActiveTab.Value;
        await OpenAsync(tab, "c.jpg");
        Assert.Equal(ByName, NamesOf(tab));
        fileManager.Shown[_folder] = BySizeOrder;

        var relisted = await tab.Load.LoadAsync(PathOf("c.jpg"), new LoadOptions(Relist: true));
        await tab.Order.Sorted;

        Assert.True(relisted.IsLoaded);
        Assert.Equal(BySize, NamesOf(tab));
        Assert.Equal("c.jpg", ListedAtShownIndex(tab));
    }

    [Fact]
    public async Task Load_WhileTheFileManagerDoesNotAnswer_ListsWithoutIt_AndDoesNotAskAgainUntilItAnswers()
    {
        SetFollowing(true);
        var fileManager = new FakeFileManager();
        fileManager.Shown[_folder] = BySizeOrder;
        ComposeServices(fileManager: fileManager, askLimit: TimeSpan.FromMilliseconds(50));
        CreateFiles();
        CreateOtherFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;
        fileManager.Answering.Reset();
        try
        {
            await OpenAsync(tab, "c.jpg");

            Assert.Equal(ByName, NamesOf(tab));

            // Another folder, while the first ask still waits: not asked, so no second thread waits on it
            await OpenInOtherAsync(tab, "a.jpg");

            Assert.Equal([_folder], fileManager.Asked);
        }
        finally
        {
            fileManager.Answering.Set();
        }

        // Answered late, the first ask changes nothing; the next Load asks again
        await WaitUntilAsync(() => _core.Services!.Orders.IsAnswering);
        await OpenAsync(tab, "c.jpg");
        await tab.Order.Sorted;

        Assert.Equal(BySize, NamesOf(tab));
    }

    [Fact]
    public async Task Load_WhenTheFileManagerThrows_ListsWithoutIt()
    {
        SetFollowing(true);
        var fileManager = new FakeFileManager { Throws = true };
        ComposeServices(fileManager: fileManager);
        CreateFiles();
        var tab = CreateWindow().WindowTabs.ActiveTab.Value;

        await OpenAsync(tab, "c.jpg");

        Assert.Equal(ByName, NamesOf(tab));
    }

    [Fact]
    public async Task FollowAllAsync_GivesEveryListedFolderTheFileManagersOrder_WhateverTheSettingSays()
    {
        SetFollowing(false);
        var fileManager = new FakeFileManager();
        ComposeServices(fileManager: fileManager);
        CreateFiles();
        CreateOtherFiles();
        var window = CreateWindow();
        var first = window.WindowTabs.ActiveTab.Value;
        var second = window.WindowTabs.CreateTab();
        await OpenAsync(first, "a.jpg");
        await OpenInOtherAsync(second, "a.jpg");
        fileManager.Shown[_folder] = BySizeOrder;

        // As turning the setting on does, which the write-through may not have stored yet
        await _core.Services!.Orders.FollowAllAsync(TestContext.Current.CancellationToken);
        await first.Order.Sorted;
        await second.Order.Sorted;

        Assert.Equal(BySize, NamesOf(first));
        Assert.Equal(ByName, NamesOf(second));
        Assert.Equal(2, fileManager.Asked.Count);
    }

    #endregion

    #region The Date order takes the dates the file manager shows

    [Fact]
    public async Task Load_OfAFolderInDateOrder_ReadsTheDatesTheFileManagerShows_AndSortsAgainByThem()
    {
        var fileDates = new FakeFileDates();
        // d was taken long before its file was written, as a photo copied here later
        fileDates.Dates["d.jpg"] = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var takenDates = new FakeFileDates();
        ComposeFollowing(fileDates, takenDates);
        CreateDatedFiles();
        TestOrderings.SetDefault(SortFilesBy.Date);
        var tab = CreateWindow().WindowTabs.ActiveTab.Value;
        var changes = new ConcurrentQueue<FileListChange>();
        tab.Initialize(changes.Enqueue);

        await OpenAsync(tab, "c.jpg");
        await tab.Order.Settled;

        Assert.Equal(["d.jpg", "a.jpg", "b.jpg", "c.jpg"], NamesOf(tab));
        Assert.Equal("c.jpg", tab.FileInfo.CurrentValue?.Name);
        Assert.Equal("c.jpg", ListedAtShownIndex(tab));
        Assert.Equal(ByName, fileDates.Asked.Order());
        Assert.Empty(takenDates.Asked);
        // Listed, then sorted again once the dates were read
        Assert.Equal([FileListChangeKind.Listed, FileListChangeKind.Listed], changes.Select(c => c.Kind));
    }

    [Fact]
    public async Task Load_OfAFolderWhoseDatesWereRead_ListsItByThemAtOnce_AndReadsNoneAgain()
    {
        var fileDates = new FakeFileDates();
        fileDates.Dates["d.jpg"] = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        ComposeFollowing(fileDates);
        CreateDatedFiles();
        TestOrderings.SetDefault(SortFilesBy.Date);
        var window = CreateWindow();
        var first = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(first, "c.jpg");
        await first.Order.Settled;
        var asked = fileDates.Asked.Count;
        var second = window.WindowTabs.CreateTab();
        var changes = new ConcurrentQueue<FileListChange>();
        second.Initialize(changes.Enqueue);

        await OpenAsync(second, "a.jpg");
        await second.Order.Settled;

        Assert.Equal(["d.jpg", "a.jpg", "b.jpg", "c.jpg"], NamesOf(second));
        // Only d has a date to read; the others are asked for again and still have none, which sorts nothing
        Assert.Equal(FileListChangeKind.Listed, Assert.Single(changes).Kind);
        Assert.Equal(asked + 3, fileDates.Asked.Count);
    }

    [Fact]
    public async Task Load_InDateOrder_WithNoDatesToRead_KeepsTheFileSystemsOrder_AndSortsOnce()
    {
        ComposeServices();
        CreateDatedFiles();
        TestOrderings.SetDefault(SortFilesBy.Date, false);
        var tab = CreateWindow().WindowTabs.ActiveTab.Value;
        var changes = new ConcurrentQueue<FileListChange>();
        tab.Initialize(changes.Enqueue);

        await OpenAsync(tab, "c.jpg");
        await tab.Order.Settled;

        Assert.Equal(ByName.Reverse(), NamesOf(tab));
        Assert.Equal(FileListChangeKind.Listed, Assert.Single(changes).Kind);
    }

    #endregion

    #region The Date order takes the EXIF dates taken when not following the file manager

    // Whether the setting is on with no file manager to follow, as on Linux, or off with one
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Load_OfAFolderInDateOrder_NotFollowing_ReadsTheDatesTaken_AndSortsAgainByThem(bool settingOn,
        bool hasFileManager)
    {
        SetFollowing(settingOn);
        var fileDates = new FakeFileDates();
        fileDates.Dates["a.jpg"] = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var takenDates = new FakeFileDates();
        takenDates.Dates["d.jpg"] = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        ComposeServices(fileManager: hasFileManager ? new FakeFileManager() : null, fileDates: fileDates,
            takenDates: takenDates);
        CreateDatedFiles();
        TestOrderings.SetDefault(SortFilesBy.Date);
        var tab = CreateWindow().WindowTabs.ActiveTab.Value;
        var changes = new ConcurrentQueue<FileListChange>();
        tab.Initialize(changes.Enqueue);

        await OpenAsync(tab, "c.jpg");
        await tab.Order.Settled;

        Assert.Equal(["d.jpg", "a.jpg", "b.jpg", "c.jpg"], NamesOf(tab));
        Assert.Equal("c.jpg", tab.FileInfo.CurrentValue?.Name);
        Assert.Equal("c.jpg", ListedAtShownIndex(tab));
        Assert.Equal(ByName, takenDates.Asked.Order());
        Assert.Empty(fileDates.Asked);
        // Listed, then sorted again once the dates were read
        Assert.Equal([FileListChangeKind.Listed, FileListChangeKind.Listed], changes.Select(c => c.Kind));
    }

    [Fact]
    public async Task Sort_ToDate_NotFollowing_ReadsTheDatesTaken_AndSortsByThem()
    {
        var fileDates = new FakeFileDates();
        // The file manager shows a as the newest, and d was taken before all of them
        fileDates.Dates["a.jpg"] = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var takenDates = new FakeFileDates();
        takenDates.Dates["d.jpg"] = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        ComposeServices(fileManager: new FakeFileManager(), fileDates: fileDates, takenDates: takenDates);
        CreateDatedFiles();
        var window = CreateWindow();
        var tab = window.WindowTabs.ActiveTab.Value;
        await OpenAsync(tab, "c.jpg");
        Assert.Empty(takenDates.Asked);
        // Only while not following can the order be sorted by hand
        SetFollowing(false);
        Assert.True(window.Availability.CanSort.Value);

        await window.WindowTabs.SortAsync(SortFilesBy.Date);
        await tab.Order.Settled;

        Assert.Equal(["d.jpg", "a.jpg", "b.jpg", "c.jpg"], NamesOf(tab));
        Assert.Equal("c.jpg", ListedAtShownIndex(tab));
        Assert.Equal(ByName, takenDates.Asked.Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Empty(fileDates.Asked);
    }

    [Fact]
    public async Task Load_InDateOrder_NotFollowing_ListsAFileWithNoDateTakenByItsCreationTime()
    {
        Assert.SkipWhen(OperatingSystem.IsLinux(), "Linux does not let a program set when a file was created");
        ComposeServices(takenDates: new FakeFileDates());
        CreateDatedFiles();
        // Written before every file was created, which the file manager's date would put first
        File.SetLastWriteTimeUtc(PathOf("d.jpg"), new DateTime(1999, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        TestOrderings.SetDefault(SortFilesBy.Date);
        var tab = CreateWindow().WindowTabs.ActiveTab.Value;
        var changes = new ConcurrentQueue<FileListChange>();
        tab.Initialize(changes.Enqueue);

        await OpenAsync(tab, "c.jpg");
        await tab.Order.Settled;

        Assert.Equal(ByName, NamesOf(tab));
        Assert.Equal(FileListChangeKind.Listed, Assert.Single(changes).Kind);
    }

    [Fact]
    public async Task FollowSystemSorting_Toggled_SortsATabInDateOrderAgain_ByTheOtherRulesDates()
    {
        SetFollowing(false);
        var fileDates = new FakeFileDates();
        // The file manager shows a as the newest, and d was taken before all of them
        fileDates.Dates["a.jpg"] = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var takenDates = new FakeFileDates();
        takenDates.Dates["d.jpg"] = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        ComposeServices(fileManager: new FakeFileManager(), fileDates: fileDates, takenDates: takenDates);
        CreateDatedFiles();
        TestOrderings.SetDefault(SortFilesBy.Date);
        var tab = CreateWindow().WindowTabs.ActiveTab.Value;
        await OpenAsync(tab, "c.jpg");
        await tab.Order.Settled;
        Assert.Equal(["d.jpg", "a.jpg", "b.jpg", "c.jpg"], NamesOf(tab));
        Assert.Empty(fileDates.Asked);
        var following = _core.Services!.AppSettings.Activate().IsFollowingSystemSorting;

        following.Value = true;

        await WaitUntilAsync(() => NamesOf(tab) is ["b.jpg", "c.jpg", "d.jpg", "a.jpg"]);
        Assert.True(Settings.Sorting.FollowSystemSorting);
        Assert.Equal(ByName, fileDates.Asked.Order());
        Assert.Equal("c.jpg", tab.FileInfo.CurrentValue?.Name);
        Assert.Equal("c.jpg", ListedAtShownIndex(tab));
        var taken = takenDates.Asked.Count;

        following.Value = false;

        // The dates taken were read before, so only the three without one are asked for again
        await WaitUntilAsync(() => NamesOf(tab) is ["d.jpg", "a.jpg", "b.jpg", "c.jpg"] &&
                                   takenDates.Asked.Count == taken + 3);
        await tab.Order.Settled;
        Assert.Equal(["d.jpg", "a.jpg", "b.jpg", "c.jpg"], NamesOf(tab));
        Assert.Equal(4, fileDates.Asked.Count);
        Assert.Equal("c.jpg", ListedAtShownIndex(tab));
    }

    [Fact]
    public async Task FollowSystemSorting_Toggled_LeavesATabInAnotherOrderAlone()
    {
        SetFollowing(false);
        var fileDates = new FakeFileDates();
        var takenDates = new FakeFileDates();
        ComposeServices(fileManager: new FakeFileManager(), fileDates: fileDates, takenDates: takenDates);
        CreateDatedFiles();
        var tab = CreateWindow().WindowTabs.ActiveTab.Value;
        var changes = new ConcurrentQueue<FileListChange>();
        tab.Initialize(changes.Enqueue);
        await OpenAsync(tab, "c.jpg");
        var following = _core.Services!.AppSettings.Activate().IsFollowingSystemSorting;

        following.Value = true;
        following.Value = false;
        await tab.Order.Settled;

        Assert.Equal(ByName, NamesOf(tab));
        Assert.Equal(FileListChangeKind.Listed, Assert.Single(changes).Kind);
        Assert.Empty(fileDates.Asked);
        Assert.Empty(takenDates.Asked);
    }

    #endregion
}
