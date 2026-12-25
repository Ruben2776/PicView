using System.Collections.Specialized;
using System.Diagnostics;
using ImageMagick;
using ObservableCollections;
using PicView.Core.Extensions;
using PicView.Core.Gallery;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Thumbnailing;
using PicView.Core.ViewModels;
using PicView.Tests.Navigation;
using PicView.Tests.Thumbnailing;
using R3;

namespace PicView.Tests.Gallery;

/// <summary>
/// Pins how a tab's Gallery Items follow its file list (ADR-0010). Each test changes only what the gallery hears: the
/// tab's file list, through its iterator, and whether the gallery is shown.
/// </summary>
[Collection("Sequential")]
public class GalleryFollowsFilesTests : IDisposable
{
    private readonly SharedImageCache _cache = new(static f => new ImageModel { FileInfo = f });
    // Gives no thumbnails of its own, so a thumbnail it returns is one a tab keeps
    private readonly Thumbnails _thumbnails;
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "PicViewGalleryTests_" + Guid.NewGuid());

    public GalleryFollowsFilesTests()
    {
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        SetDefaults();
        TranslationManager.LoadLanguage("en");
        Directory.CreateDirectory(_directory);
        _thumbnails = TestTabServices.NoThumbnails(_cache);
    }

    [Fact]
    public async Task FilesListed_GalleryShown_LoadsAnItemForEachFileInOrder()
    {
        var tab = CreateTab();
        Show(tab);

        tab.ImageIterator.Initialize(await FilesAsync("b.jpg", "a.jpg", "c.jpg"));

        await WaitUntilLoadedAsync(tab, "b.jpg", "a.jpg", "c.jpg");
    }

    [Fact]
    public async Task FilesListed_GalleryNeverShown_LoadsNothing()
    {
        var tab = CreateTab();

        tab.ImageIterator.Initialize(await FilesAsync("a.jpg", "b.jpg"));
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.Empty(tab.Gallery.GalleryItems);
        Assert.Equal(GalleryLoadingState.NotLoaded, tab.Gallery.LoadingState);
    }

    [Fact]
    public async Task Shown_AfterTheFilesWereListed_LoadsThem()
    {
        var tab = CreateTab();
        tab.ImageIterator.Initialize(await FilesAsync("a.jpg", "b.jpg"));

        Show(tab);

        await WaitUntilLoadedAsync(tab, "a.jpg", "b.jpg");
    }

    [Fact]
    public async Task Expanded_AfterTheFilesWereListed_LoadsThem()
    {
        var tab = CreateTab();
        tab.ImageIterator.Initialize(await FilesAsync("a.jpg", "b.jpg"));

        tab.Gallery.Switcher.ToggleExpanded();

        await WaitUntilLoadedAsync(tab, "a.jpg", "b.jpg");
    }

    [Fact]
    public async Task OtherFolderListed_WhileClosed_DropsTheItemsAndLoadsTheNewFolderWhenShown()
    {
        var tab = CreateTab();
        Show(tab);
        tab.ImageIterator.Initialize(await FilesAsync("a.jpg", "b.jpg"));
        await WaitUntilLoadedAsync(tab, "a.jpg", "b.jpg");
        Hide(tab);

        _thumbnails.Keep(tab.Id, new FileInfo("kept.jpg").FullName, new object(), 100);
        Assert.True(await IsKeptAsync("kept.jpg"));

        tab.ImageIterator.Initialize(await FilesAsync(Path.Combine("other", "c.jpg")));
        await IdleAsync(tab);

        Assert.Empty(tab.Gallery.GalleryItems);
        Assert.False(await IsKeptAsync("kept.jpg"));
        Show(tab);
        await WaitUntilLoadedAsync(tab, "c.jpg");
    }

    [Fact]
    public async Task SameFilesInAnotherOrder_Loaded_SortsTheItemsItHas()
    {
        var tab = CreateTab();
        Show(tab);
        var files = await FilesAsync("a.jpg", "b.jpg", "c.jpg");
        tab.ImageIterator.Initialize(files);
        await WaitUntilLoadedAsync(tab, "a.jpg", "b.jpg", "c.jpg");
        var items = tab.Gallery.GalleryItems.ToArray();

        tab.ImageIterator.Initialize([files[2], files[0], files[1]]);
        await IdleAsync(tab);

        Assert.Equal([items[2], items[0], items[1]], tab.Gallery.GalleryItems);
    }

    [Fact]
    public async Task SameFilesInAnotherOrder_WhileLoading_SortsTheItems()
    {
        var tab = CreateTab();
        var reader = UseRecordingReader(tab);
        reader.Pause(afterReads: 21); // the first file and the 20 after it
        Show(tab);
        var files = await FilesAsync(Names(0, 300));
        tab.ImageIterator.Initialize(files);
        await WaitUntilAsync(() => tab.Gallery.GalleryItems.Count == 300);
        var items = tab.Gallery.GalleryItems.ToArray();

        files.Reverse();
        tab.ImageIterator.Initialize(files);
        await IdleAsync(tab);
        reader.Release();

        await WaitUntilLoadedAsync(tab, files.Select(file => file.Name).ToArray());
        // Enumerable.Reverse: array.Reverse() binds to the in-place span overload in C# 14
        Assert.Equal(Enumerable.Reverse(items), tab.Gallery.GalleryItems);
    }

    [Fact]
    public async Task SameFilesListedAgain_KeepsTheItems()
    {
        var tab = CreateTab();
        Show(tab);
        var files = await FilesAsync("a.jpg", "b.jpg");
        tab.ImageIterator.Initialize(files);
        await WaitUntilLoadedAsync(tab, "a.jpg", "b.jpg");
        var items = tab.Gallery.GalleryItems.ToArray();

        tab.ImageIterator.Initialize(files.ToList(), 1);
        await IdleAsync(tab);

        Assert.Equal(items, tab.Gallery.GalleryItems);
        Assert.Equal(GalleryLoadingState.Loaded, tab.Gallery.LoadingState);
    }

    [Fact]
    public async Task FileInserted_Loaded_AddsItsItemInItsPlace()
    {
        var tab = await LoadedTabAsync("a.jpg", "c.jpg");
        var inserted = (await FilesAsync("b.jpg"))[0];

        tab.ImageIterator.Insert(inserted);
        await IdleAsync(tab);

        AssertItems(tab, "a.jpg", "b.jpg", "c.jpg");
    }

    [Fact]
    public async Task FileInserted_GalleryNeverShown_AddsNoItems()
    {
        var tab = CreateTab();
        tab.ImageIterator.Initialize(await FilesAsync("a.jpg"));

        tab.ImageIterator.Insert((await FilesAsync("b.jpg"))[0]);
        await IdleAsync(tab);

        Assert.Empty(tab.Gallery.GalleryItems);
    }

    [Fact]
    public async Task FileInserted_WhileLoading_InsertsItsItem()
    {
        var tab = CreateTab();
        var reader = UseRecordingReader(tab);
        reader.Pause(afterReads: 21);
        Show(tab);
        var files = await FilesAsync(Names(0, 300));
        var inserted = (await FilesAsync("150a.jpg"))[0];
        tab.ImageIterator.Initialize(files);
        await WaitUntilAsync(() => tab.Gallery.GalleryItems.Count == 300);
        var items = tab.Gallery.GalleryItems.ToArray();

        tab.ImageIterator.Insert(inserted);
        await IdleAsync(tab);
        reader.Release();

        await WaitUntilLoadedAsync(tab, tab.ImageIterator.Files.Select(file => file.Name).ToArray());
        Assert.Equal(301, tab.Gallery.GalleryItems.Count);
        Assert.Equal(items, tab.Gallery.GalleryItems.Where(item => item.FileInfo!.Name != "150a.jpg"));
    }

    [Fact]
    public async Task FileInserted_BeforeTheItemsAreAdded_AddsItsItemOnceTheyAreIn_WithoutLoadingAgain()
    {
        // An archive's pages are inserted one by one as they are extracted; a load that started again for each of them
        // would never show its thumbnails
        var tab = CreateTab();
        var reader = UseRecordingReader(tab);
        var changes = RecordChanges(tab);
        reader.Pause(afterReads: 0);
        Show(tab);
        var files = await FilesAsync(Names(0, 30));
        var inserted = (await FilesAsync("015a.jpg"))[0];
        tab.ImageIterator.Initialize(files);
        await WaitUntilAsync(() => tab.Gallery.LoadingState is GalleryLoadingState.Starting);

        tab.ImageIterator.Insert(inserted);
        await IdleAsync(tab);
        reader.Release();

        await WaitUntilLoadedAsync(tab, tab.ImageIterator.Files.Select(file => file.Name).ToArray());
        Assert.Equal(31, tab.Gallery.GalleryItems.Count);
        // The items the load built went in, and the file's item after them; the load did not start again
        Assert.Equal<(NotifyCollectionChangedAction, int)>(
            [(NotifyCollectionChangedAction.Add, 30), (NotifyCollectionChangedAction.Add, 1)], changes);
    }

    [Fact]
    public async Task FileRemoved_Loaded_RemovesItsItem()
    {
        var tab = await LoadedTabAsync("a.jpg", "b.jpg", "c.jpg");

        tab.ImageIterator.Remove(Path.Combine(_directory, "b.jpg"));
        await IdleAsync(tab);

        AssertItems(tab, "a.jpg", "c.jpg");
    }

    [Fact]
    public async Task LastFileRemoved_Loaded_EmptiesTheItems()
    {
        var tab = await LoadedTabAsync("a.jpg");

        tab.ImageIterator.Remove(Path.Combine(_directory, "a.jpg"));
        await IdleAsync(tab);

        Assert.Empty(tab.Gallery.GalleryItems);
    }

    [Fact]
    public async Task FileReplaced_Loaded_RebuildsItsItem()
    {
        var tab = await LoadedTabAsync("a.jpg", "b.jpg");
        var before = tab.Gallery.GalleryItems[0];

        tab.ImageIterator.Replace(new FileInfo(Path.Combine(_directory, "a.jpg")));
        await IdleAsync(tab);

        Assert.NotSame(before, tab.Gallery.GalleryItems[0]);
        Assert.Null(tab.Gallery.GalleryItems[0].Image.Value);
        AssertItems(tab, "a.jpg", "b.jpg");
    }

    [Fact]
    public async Task FileRenamed_Loaded_MovesItsItemToItsNewPlace()
    {
        var tab = await LoadedTabAsync("a.jpg", "b.jpg");
        var renamed = (await FilesAsync("c.jpg"))[0];

        tab.ImageIterator.Move(Path.Combine(_directory, "a.jpg"), renamed);
        await IdleAsync(tab);

        AssertItems(tab, "b.jpg", "c.jpg");
    }

    [Fact]
    public async Task FileInserted_Loaded_WritesTheChangesDetailsOntoItsItem()
    {
        var tab = await LoadedTabAsync("a.jpg");
        var path = Path.Combine(_directory, "b.png");
        using (var image = new MagickImage(MagickColors.Red, 3, 2))
        {
            await image.WriteAsync(path, TestContext.Current.CancellationToken);
        }
        var file = new FileInfo(path);

        tab.ImageIterator.Insert(file, new FileDetailsSource(file, waitUntilReady: false));
        await IdleAsync(tab);
        var item = tab.Gallery.GalleryItems[1];

        await WaitUntilAsync(() => item.Details is not null);
        Assert.Same(item, tab.Gallery.GalleryItems[1]);
        Assert.Equal((3u, 2u), (item.Details!.PixelWidth, item.Details.PixelHeight));
    }

    [Fact]
    public async Task FolderRenamed_Loaded_ItemsFollowItAndKeepTheirThumbnails()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "sub"));
        var tab = await LoadedTabAsync("a.jpg", Path.Combine("sub", "b.jpg"));
        var thumbnail = new object();
        tab.Gallery.GalleryItems[1].Image.Value = thumbnail;
        var renamed = Path.Combine(_directory, "renamed");
        Directory.Move(Path.Combine(_directory, "sub"), renamed);

        tab.ImageIterator.RenameFolder(Path.Combine(_directory, "sub"), renamed);
        await IdleAsync(tab);

        Assert.Equal(renamed, tab.Gallery.GalleryItems[1].FileInfo!.DirectoryName);
        Assert.Same(thumbnail, tab.Gallery.GalleryItems[1].Image.Value);
    }

    [Fact]
    public async Task RenamedFolder_ItemShowingATileThumbnail_KeepsNoTileSizedBitmapInTheTabsStore()
    {
        // A budget of one Tile Thumbnail at 600, so the next one pushes the moved one out
        var thumbnails = new Thumbnails(new FakeThumbnailDecoder(), _cache, tileBudgetInBytes: 600 * 1000);
        Directory.CreateDirectory(Path.Combine(_directory, "sub"));
        var tab = await LoadedTabAsync(thumbnails, "a.jpg", Path.Combine("sub", "b.jpg"));
        var item = tab.Gallery.GalleryItems[1];
        var small = await thumbnails.GetAsync(item.FileInfo!, tab.Gallery.Look.CurrentValue.ThumbnailHeight, tab.Id,
            TestContext.Current.CancellationToken);
        var tile = await item.LoadTileThumbnailAsync(600, TestContext.Current.CancellationToken);
        item.Image.Value = tile;
        item.TileHeightShown = 600;
        var renamed = Path.Combine(_directory, "renamed");
        Directory.Move(Path.Combine(_directory, "sub"), renamed);

        tab.ImageIterator.RenameFolder(Path.Combine(_directory, "sub"), renamed);
        await IdleAsync(tab);

        var moved = tab.Gallery.GalleryItems[1];
        Assert.NotSame(item, moved);
        Assert.Same(tile, moved.Image.Value);
        Assert.Equal(600u, moved.TileHeightShown);
        // The tab's store holds the small one under the new path, not the tile
        Assert.Same(small, await thumbnails.GetAsync(moved.FileInfo!, tab.Gallery.Look.CurrentValue.ThumbnailHeight, tab.Id,
            TestContext.Current.CancellationToken));
        Assert.True(moved.TryGetKeptThumbnail(out var kept, out var tileHeight));
        Assert.Same(tile, kept);
        Assert.Equal(600u, tileHeight);

        // Once the tier lets go of the moved Tile Thumbnail, what is kept for the item is the small one
        await tab.Gallery.GalleryItems[0].LoadTileThumbnailAsync(600, TestContext.Current.CancellationToken);
        Assert.True(moved.TryGetKeptThumbnail(out var afterEviction, out var heightAfterEviction));
        Assert.Same(small, afterEviction);
        Assert.Equal(0u, heightAfterEviction);
    }

    [Fact]
    public void ItemOutsideAGallery_HasNothingKeptAndLoadsNoTileThumbnail()
    {
        var item = new GalleryItemViewModel { FileInfo = new FileInfo("a.jpg") };

        Assert.False(item.TryGetKeptThumbnail(out _, out _));
        Assert.True(item.LoadTileThumbnailAsync(600, CancellationToken.None).IsCompleted);
        Assert.Equal(0u, item.TileHeightShown);
    }

    [Fact]
    public async Task SingleImageShown_ThenTheSameFiles_KeepsTheItems()
    {
        var tab = await LoadedTabAsync("a.jpg", "b.jpg");
        var items = tab.Gallery.GalleryItems.ToArray();
        var files = tab.ImageIterator.Files.ToList();

        tab.DisposeImageIterator();
        BrowseAgain(tab, files);
        await IdleAsync(tab);

        Assert.Equal(items, tab.Gallery.GalleryItems);
        Assert.Equal(GalleryLoadingState.Loaded, tab.Gallery.LoadingState);
    }

    [Fact]
    public async Task SingleImageShown_ThenOtherFiles_LoadsThem()
    {
        var tab = await LoadedTabAsync("a.jpg", "b.jpg");

        tab.DisposeImageIterator();
        BrowseAgain(tab, await FilesAsync(Path.Combine("other", "c.jpg")));

        await WaitUntilLoadedAsync(tab, "c.jpg");
    }

    [Fact]
    public async Task SingleImageShown_KeepsTheItemsWhileItShows()
    {
        var tab = await LoadedTabAsync("a.jpg", "b.jpg");

        tab.DisposeImageIterator();
        Hide(tab);
        Show(tab);
        await IdleAsync(tab);

        AssertItems(tab, "a.jpg", "b.jpg");
    }

    [Fact]
    public async Task FilesListed_TheChangeCarriesTheCurrentIndex()
    {
        var changes = new List<FileListChange>();
        using var iterator = new ImageIterator(_cache, TestTabServices.NoThumbnails(_cache), CreateTab(), changes.Add);

        iterator.Initialize(await FilesAsync("a.jpg", "b.jpg", "c.jpg"), 2);

        Assert.Equal(2, Assert.Single(changes).Index);
    }

    [Fact]
    public async Task FilesListed_CurrentImageFarAlong_AddsEveryItemAtOnceAndReadsOutwardFromIt()
    {
        var tab = CreateTab();
        var reader = UseRecordingReader(tab);
        var changes = RecordChanges(tab);
        Show(tab);

        // Initialize sets the tab's index only after it lists the files, and the first batch is read around that index
        tab.NavigationIndex.Value = 150;
        tab.ImageIterator.Initialize(await FilesAsync(Names(0, 200)), 150);
        await WaitUntilLoadedAsync(tab, Names(0, 200));

        Assert.Equal((NotifyCollectionChangedAction.Add, 200), changes[0]);
        var reads = reader.Reads;
        Assert.Equal(200, reads.Distinct().Count());
        Assert.Equal(Names(130, 41).ToHashSet(), reads[..41].ToHashSet());
        Assert.Equal(Names(120, 10).Concat(Names(171, 10)).ToHashSet(), reads[41..61].ToHashSet());
        Assert.Equal(Names(99, 11).Concat(Names(191, 9)).ToHashSet(), reads[81..101].ToHashSet());
    }

    [Fact]
    public async Task CurrentImageChanged_WhileSizesAreRead_ReadsAroundTheNewOne()
    {
        var tab = CreateTab();
        var reader = UseRecordingReader(tab);
        reader.Pause(afterReads: 61);
        Show(tab);

        // Initialize sets the tab's index only after it lists the files, and the first batch is read around that index
        tab.NavigationIndex.Value = 150;
        tab.ImageIterator.Initialize(await FilesAsync(Names(0, 200)), 150);
        // A held read means the batch after the first 61 reads was already chosen around image 150
        await WaitUntilAsync(() => reader.Started > 61);
        tab.NavigationIndex.Value = 10;
        reader.Release();

        await WaitUntilLoadedAsync(tab, Names(0, 200));
        // Reads 62-81 were chosen before the change; the batch after them is around image 10
        Assert.Equal(Names(1, 20).ToHashSet(), reader.Reads[81..101].ToHashSet());
    }

    [Fact]
    public async Task SizesRead_WhileLoading_AreWrittenOntoTheSameItemsOneSignalPerBatch()
    {
        var tab = CreateTab();
        UseRecordingReader(tab);
        var changes = RecordChanges(tab);
        var signals = 0;
        using var subscription = tab.Gallery.SizesChanged.Subscribe(_ => Interlocked.Increment(ref signals));
        Show(tab);

        tab.ImageIterator.Initialize(await FilesAsync(Names(0, 200)), 150);
        await WaitUntilAsync(() => tab.Gallery.GalleryItems.Count == 200);
        var items = tab.Gallery.GalleryItems.ToArray();
        await WaitUntilLoadedAsync(tab, Names(0, 200));

        Assert.Equal(items, tab.Gallery.GalleryItems);
        Assert.All(items, item => Assert.Equal(200u, item.Details!.PixelWidth));
        Assert.DoesNotContain(changes, change => change.Action is NotifyCollectionChangedAction.Replace);
        Assert.Equal(8, signals); // 159 items after the neighborhood, in batches of 20
    }

    [Fact]
    public async Task FileWithoutReadableDetails_IsReadOnceAndStaysSquare()
    {
        var tab = CreateTab();
        var reader = UseRecordingReader(tab);
        reader.DetailsOf = name => name == "045.jpg" ? null : new GalleryFileDetails(200, 100);
        Show(tab);

        tab.ImageIterator.Initialize(await FilesAsync(Names(0, 50)));
        await WaitUntilLoadedAsync(tab, Names(0, 50));

        Assert.Equal(1, reader.Reads.Count(name => name == "045.jpg"));
        Assert.Same(GalleryFileDetails.Unreadable, tab.Gallery.GalleryItems[45].Details);
    }

    [Fact]
    public async Task ItemsNotReadYet_WhileLoading_ShowNoSizeUntilTheirBatchIsRead()
    {
        var tab = CreateTab();
        var reader = UseRecordingReader(tab);
        reader.DetailsOf = name => name == "000.jpg" ? null : new GalleryFileDetails(200, 100);
        reader.Pause(afterReads: 41); // the current image and the 20 files on each side, read before the items are added
        Show(tab);

        // Initialize sets the tab's index only after it lists the files, and the first batch is read around that index
        tab.NavigationIndex.Value = 150;
        tab.ImageIterator.Initialize(await FilesAsync(Names(0, 200)), 150);
        await WaitUntilAsync(() => tab.Gallery.GalleryItems.Count == 200);
        var unreadable = tab.Gallery.GalleryItems[0];
        var readable = tab.Gallery.GalleryItems[1];
        Assert.Empty(unreadable.ImageSize.Value);
        Assert.Empty(readable.ImageSize.Value);

        reader.Release();
        await WaitUntilLoadedAsync(tab, Names(0, 200));

        Assert.Equal(StringExtensions.CombineSize(200, 100), readable.ImageSize.Value);
        // A file whose details can't be read shows the zero size it always has
        Assert.Equal(StringExtensions.CombineSize(0, 0), unreadable.ImageSize.Value);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(500, 29)]
    public async Task FilesListed_CurrentIndexOutOfRange_ReadsAroundTheNearestEnd(int currentIndex, int firstRead)
    {
        var tab = CreateTab();
        var reader = UseRecordingReader(tab);
        Show(tab);

        tab.ImageIterator.Initialize(await FilesAsync(Names(0, 50)), currentIndex);
        await WaitUntilLoadedAsync(tab, Names(0, 50));

        Assert.Equal(Names(firstRead, 21).ToHashSet(), reader.Reads[..21].ToHashSet());
    }

    [Fact]
    public async Task OtherFolderListed_WhileSizesAreRead_DropsTheBatchBeingRead()
    {
        var tab = CreateTab();
        var reader = UseRecordingReader(tab);
        reader.Pause(afterReads: 61);
        Show(tab);
        tab.ImageIterator.Initialize(await FilesAsync(Names(0, 200)), 150);
        await WaitUntilAsync(() => reader.Started > 61);
        var oldItems = tab.Gallery.GalleryItems.ToArray();

        tab.ImageIterator.Initialize(await FilesAsync(Path.Combine("other", "c.jpg")));
        await IdleAsync(tab);
        reader.Release();

        await WaitUntilLoadedAsync(tab, "c.jpg");
        await Task.Delay(100, TestContext.Current.CancellationToken);
        // Only the neighborhood and the first batch were written before the folder changed
        Assert.Equal(61, oldItems.Count(item => item.Details is not null));
    }

    [Fact]
    public async Task LastFileRemoved_BeforeTheItemsAreAdded_FinishesWithNoItems()
    {
        var tab = CreateTab();
        var reader = UseRecordingReader(tab);
        reader.Pause(afterReads: 0);
        Show(tab);
        tab.ImageIterator.Initialize(await FilesAsync("a.jpg"));
        await WaitUntilAsync(() => tab.Gallery.LoadingState is GalleryLoadingState.Starting);

        tab.ImageIterator.Remove(Path.Combine(_directory, "a.jpg"));
        await IdleAsync(tab);
        reader.Release();

        await WaitUntilLoadedAsync(tab);
    }

    [Fact]
    public async Task ReadingFails_WhileLoading_KeepsTheItemsAndStaysLoading()
    {
        var tab = CreateTab();
        var reader = UseRecordingReader(tab);
        reader.DetailsOf = name => name == "100.jpg"
            ? throw new IOException("Cannot read")
            : new GalleryFileDetails(200, 100);
        Show(tab);

        // Initialize sets the tab's index only after it lists the files, and the first batch is read around that index
        tab.NavigationIndex.Value = 150;
        tab.ImageIterator.Initialize(await FilesAsync(Names(0, 200)), 150);
        await WaitUntilAsync(() => reader.Reads.Contains("100.jpg"));
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.Equal(GalleryLoadingState.Loading, tab.Gallery.LoadingState);
        Assert.Equal(200, tab.Gallery.GalleryItems.Count);
        // The neighborhood and two batches were read; the batch that failed was not written
        Assert.Equal(81, tab.Gallery.GalleryItems.Count(item => item.Details is not null));
    }

    [Fact]
    public async Task Load_ReadsOneFileAtATime()
    {
        // ImageMagick serializes its reads, so reading files in parallel only queues them behind each other
        var tab = CreateTab();
        Show(tab);
        var reader = new OverlapCountingReader();
        tab.GalleryCoordinator!.ReadDetails = reader.Read;
        var names = Names(1, 100);

        tab.ImageIterator.Initialize(await FilesAsync(names));
        await WaitUntilLoadedAsync(tab, names);

        Assert.Equal(1, reader.MostAtOnce);
    }

    [Fact]
    public async Task LoadThumbnailAsync_OfALoadedItem_GivesTheMadeThumbnailAndKeepsIt()
    {
        var decoder = new FakeThumbnailDecoder();
        var tab = new TabViewModel(null!, TestTabServices.For(_cache, new Thumbnails(decoder, _cache)))
        {
            Model = new ImageModel { FileInfo = new FileInfo(Path.Combine(_directory, "shown.jpg")) }
        };
        tab.Initialize();
        Show(tab);
        tab.ImageIterator.Initialize(await FilesAsync("a.jpg"));
        await WaitUntilLoadedAsync(tab, "a.jpg");
        var item = tab.Gallery.GalleryItems[0];

        var loaded = await item.LoadThumbnailAsync(TestContext.Current.CancellationToken);
        var again = await item.LoadThumbnailAsync(TestContext.Current.CancellationToken);

        Assert.Equal("decode", Assert.IsType<FakeThumbnail>(loaded).Source);
        Assert.Same(loaded, again);
        Assert.Single(decoder.Calls, "decode:a.jpg");
    }

    [Fact]
    public async Task LoadThumbnailAsync_WithAFreeSlot_MakesTheThumbnailOffTheCallersThread()
    {
        // The gallery asks for a thumbnail from the UI thread, during layout, and making one can block for seconds
        var decoder = new CallerRecordingThumbnailDecoder();
        var tab = new TabViewModel(null!, TestTabServices.For(_cache, new Thumbnails(decoder, _cache)))
        {
            Model = new ImageModel { FileInfo = new FileInfo(Path.Combine(_directory, "shown.jpg")) }
        };
        tab.Initialize();
        Show(tab);
        tab.ImageIterator.Initialize(await FilesAsync("a.jpg"));
        await WaitUntilLoadedAsync(tab, "a.jpg");
        var item = tab.Gallery.GalleryItems[0];

        CallerRecordingThumbnailDecoder.IsCallersThread = true;
        ValueTask<object?> pending;
        try
        {
            pending = item.LoadThumbnailAsync(TestContext.Current.CancellationToken);
        }
        finally
        {
            CallerRecordingThumbnailDecoder.IsCallersThread = false;
        }
        await pending;

        Assert.False(decoder.RanOnCallersThread);
    }

    [Fact]
    public async Task LoadThumbnailAsync_BadgesShownAndInView_DetectsTheMotionPhoto()
    {
        Settings.Gallery.ShowMotionPhotoBadges = true;
        var decoder = new FakeThumbnailDecoder();
        var item = await LoadedMotionPhotoAsync(decoder);
        using var gate = new ManualResetEventSlim(false);
        decoder.DecodeGate = gate;

        // Decoding is held until the load waits for it. A thumbnail that is there at once counts as a kept one, whose
        // badge is detected in the background after the load has returned
        var pending = item.LoadThumbnailAsync(TestContext.Current.CancellationToken);
        gate.Set();
        await pending;

        Assert.True(item.IsMotionPhoto.Value);
        Assert.True(item.IsMotionPhotoChecked);
    }

    [Fact]
    public async Task LoadThumbnailAsync_BadgesHidden_DoesNotDetect()
    {
        Settings.Gallery.ShowMotionPhotoBadges = false;
        var item = await LoadedMotionPhotoAsync(new FakeThumbnailDecoder());

        await item.LoadThumbnailAsync(TestContext.Current.CancellationToken);

        Assert.False(item.IsMotionPhoto.Value);
        Assert.False(item.IsMotionPhotoChecked);
    }

    [Fact]
    public async Task LoadThumbnailAsync_ScrolledOutWhileDecoding_DetectsOnlyOnceShownAgain()
    {
        Settings.Gallery.ShowMotionPhotoBadges = true;
        var decoder = new FakeThumbnailDecoder();
        var item = await LoadedMotionPhotoAsync(decoder);
        using var gate = new ManualResetEventSlim(false);
        decoder.DecodeGate = gate;
        using var cts = new CancellationTokenSource();

        var pending = item.LoadThumbnailAsync(cts.Token);
        await cts.CancelAsync();
        gate.Set();
        var thumbnail = await pending;

        // Decoded, as decoding had begun, but the badge waits for the item to be shown
        Assert.NotNull(thumbnail);
        Assert.False(item.IsMotionPhotoChecked);

        // Shown again: the kept thumbnail comes back at once, and the badge is detected off the caller's thread
        Assert.Same(thumbnail, await item.LoadThumbnailAsync(TestContext.Current.CancellationToken));
        await WaitUntilAsync(() => item.IsMotionPhotoChecked);
        Assert.True(item.IsMotionPhoto.Value);
    }

    /// <summary>
    /// A loaded gallery of one Google-style motion photo, its video after the JPEG bytes and its XMP saying so.
    /// </summary>
    private async Task<GalleryItemViewModel> LoadedMotionPhotoAsync(FakeThumbnailDecoder decoder)
    {
        var video = MotionPhoto.MotionPhotoFixtures.BuildMp4Head(64);
        var file = MotionPhoto.MotionPhotoFixtures.CreateEmbeddedMotionPhoto(_directory, "a.jpg", video,
            MotionPhoto.MotionPhotoFixtures.NewStandardXmp(video.Length));
        var tab = new TabViewModel(null!, TestTabServices.For(_cache, new Thumbnails(decoder, _cache)))
        {
            Model = new ImageModel { FileInfo = new FileInfo(Path.Combine(_directory, "shown.jpg")) }
        };
        tab.Initialize();
        Show(tab);
        tab.ImageIterator.Initialize([file]);
        await WaitUntilLoadedAsync(tab, "a.jpg");
        return tab.Gallery.GalleryItems[0];
    }

    #region File limit

    [Fact]
    public async Task FilesListed_AtTheLimit_HidesTheGalleryAndLoadsNothing()
    {
        Settings.Gallery.HideGalleryAtFileCount = 3;
        var tab = CreateTab();
        Show(tab);

        tab.ImageIterator.Initialize(await FilesAsync("a.jpg", "b.jpg", "c.jpg"));
        await IdleAsync(tab);

        Assert.Equal(GalleryMode.Closed, tab.Gallery.ShownMode.Value);
        Assert.Equal(GalleryMode.Docked, tab.Gallery.Mode.Value);
        Assert.Empty(tab.Gallery.GalleryItems);
        Assert.Equal(GalleryLoadingState.NotLoaded, tab.Gallery.LoadingState);
    }

    [Fact]
    public async Task FilesListed_OneUnderTheLimit_ShowsTheGalleryAndLoads()
    {
        Settings.Gallery.HideGalleryAtFileCount = 3;
        var tab = CreateTab();
        Show(tab);

        tab.ImageIterator.Initialize(await FilesAsync("a.jpg", "b.jpg"));

        await WaitUntilLoadedAsync(tab, "a.jpg", "b.jpg");
        Assert.Equal(GalleryMode.Docked, tab.Gallery.ShownMode.Value);
    }

    [Fact]
    public async Task FilesListed_LimitBelowOne_IsNoLimit()
    {
        Settings.Gallery.HideGalleryAtFileCount = -1;
        var tab = CreateTab();
        Show(tab);

        tab.ImageIterator.Initialize(await FilesAsync("a.jpg", "b.jpg"));

        await WaitUntilLoadedAsync(tab, "a.jpg", "b.jpg");
    }

    [Fact]
    public async Task FileInserted_CrossingTheLimit_HidesTheGalleryAndDropsTheItems()
    {
        Settings.Gallery.HideGalleryAtFileCount = 3;
        var tab = await LoadedTabAsync("a.jpg", "c.jpg");
        _thumbnails.Keep(tab.Id, new FileInfo("kept.jpg").FullName, new object(), 100);
        Assert.True(await IsKeptAsync("kept.jpg"));

        tab.ImageIterator.Insert((await FilesAsync("b.jpg"))[0]);
        await IdleAsync(tab);

        Assert.Equal(GalleryMode.Closed, tab.Gallery.ShownMode.Value);
        Assert.Empty(tab.Gallery.GalleryItems);
        Assert.Equal(GalleryLoadingState.NotLoaded, tab.Gallery.LoadingState);
        Assert.False(await IsKeptAsync("kept.jpg"));
    }

    [Fact]
    public async Task FileRemoved_BackUnderTheLimit_ShowsTheGalleryAndLoads()
    {
        Settings.Gallery.HideGalleryAtFileCount = 3;
        var tab = CreateTab();
        Show(tab);
        tab.ImageIterator.Initialize(await FilesAsync("a.jpg", "b.jpg", "c.jpg"));
        await IdleAsync(tab);

        tab.ImageIterator.Remove(Path.Combine(_directory, "b.jpg"));

        await WaitUntilLoadedAsync(tab, "a.jpg", "c.jpg");
        Assert.Equal(GalleryMode.Docked, tab.Gallery.ShownMode.Value);
    }

    #endregion

    private TabViewModel CreateTab(Thumbnails? thumbnails = null)
    {
        var tab = new TabViewModel(null!, TestTabServices.For(_cache, thumbnails ?? _thumbnails))
        {
            Model = new ImageModel { FileInfo = new FileInfo(Path.Combine(_directory, "shown.jpg")) }
        };
        tab.Initialize();
        return tab;
    }

    private Task<TabViewModel> LoadedTabAsync(params string[] names) => LoadedTabAsync(null, names);

    private async Task<TabViewModel> LoadedTabAsync(Thumbnails? thumbnails, params string[] names)
    {
        var tab = CreateTab(thumbnails);
        Show(tab);
        tab.ImageIterator.Initialize(await FilesAsync(names));
        await WaitUntilLoadedAsync(tab, names.Select(Path.GetFileName).ToArray()!);
        return tab;
    }

    /// <summary>
    /// What browsing files again after a Single Image does: a new iterator listing the files.
    /// </summary>
    private void BrowseAgain(TabViewModel tab, List<FileInfo> files)
    {
        tab.Model = new ImageModel { FileInfo = files[0] };
        tab.InitializeImageIterator(files);
    }

    private static Task IdleAsync(TabViewModel tab) => tab.GalleryCoordinator!.Idle;

    private static void Show(TabViewModel tab) => tab.Gallery.Switcher.Start(GalleryThumbDockMode.AlwaysVisible);

    private static void Hide(TabViewModel tab) => tab.Gallery.Switcher.Start(GalleryThumbDockMode.AlwaysHidden);

    private static string[] Names(int start, int count) =>
        Enumerable.Range(start, count).Select(i => $"{i:D3}.jpg").ToArray();

    private static RecordingDetailsReader UseRecordingReader(TabViewModel tab)
    {
        var reader = new RecordingDetailsReader();
        tab.GalleryCoordinator!.ReadDetails = reader.Read;
        return reader;
    }

    /// <summary>Each change to the tab's Gallery Items: its action and how many items it added.</summary>
    private static List<(NotifyCollectionChangedAction Action, int Added)> RecordChanges(TabViewModel tab)
    {
        var changes = new List<(NotifyCollectionChangedAction, int)>();
        tab.Gallery.GalleryItems.CollectionChanged += (in NotifyCollectionChangedEventArgs<GalleryItemViewModel> e) =>
        {
            var added = e.Action is NotifyCollectionChangedAction.Add ? (e.IsSingleItem ? 1 : e.NewItems.Length) : 0;
            lock (changes)
            {
                changes.Add((e.Action, added));
            }
        };
        return changes;
    }

    /// <summary>
    /// Files that exist, as a gallery load reads each file's size and date.
    /// </summary>
    private async Task<List<FileInfo>> FilesAsync(params string[] names)
    {
        var files = new List<FileInfo>(names.Length);
        foreach (var name in names)
        {
            var path = Path.Combine(_directory, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, "x", TestContext.Current.CancellationToken);
            files.Add(new FileInfo(path));
        }
        return files;
    }

    private static void AssertItems(TabViewModel tab, params string[] names) =>
        Assert.Equal(names, tab.Gallery.GalleryItems.Select(item => item.FileInfo!.Name));

    private static Task WaitUntilLoadedAsync(TabViewModel tab, params string[] names) =>
        WaitUntilAsync(() => tab.Gallery.LoadingState is GalleryLoadingState.Loaded &&
                             tab.Gallery.GalleryItems.Select(item => item.FileInfo!.Name).SequenceEqual(names),
            () => $"state {tab.Gallery.LoadingState}, items {string.Join(", ", tab.Gallery.GalleryItems.Take(5).Select(item => item.FileInfo?.Name))}");

    private static async Task WaitUntilAsync(Func<bool> condition, Func<string>? describe = null)
    {
        var deadline = Environment.TickCount64 + 5000;
        while (!condition())
        {
            if (Environment.TickCount64 >= deadline)
            {
                // Described only now: the items change on another thread, and walking them on every poll could throw
                Assert.Fail("The gallery did not settle in time. " + describe?.Invoke());
            }
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch
        {
            // Best effort cleanup
        }
    }

    // Whether a thumbnail of the path is kept: the suite's thumbnails give none of their own
    private async Task<bool> IsKeptAsync(string path) =>
        await _thumbnails.GetQuickAsync(new FileInfo(path), 100) is not null;

    /// <summary>Records whether it was asked to decode on the thread that marked itself as the caller.</summary>
    private sealed class CallerRecordingThumbnailDecoder : IThumbnailDecoder
    {
        [ThreadStatic]
        public static bool IsCallersThread;

        public bool? RanOnCallersThread { get; private set; }

        public object? GetReadyMade(FileInfo file, uint height) => null;

        public object? Decode(FileInfo file, uint height)
        {
            RanOnCallersThread = IsCallersThread;
            return new object();
        }

        public object? DecodeWithoutReadyMade(FileInfo file, uint height) => null;

        public long SizeInBytes(object thumbnail) => 0;

        public object? ScaleDown(object image, uint height) => null;
    }

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }

    /// <summary>
    /// Stands in for reading files. It records each read in order and gives every file 200 × 100 unless told otherwise.
    /// Once paused, it holds every read after the first <c>afterReads</c> until released.
    /// </summary>
    private sealed class RecordingDetailsReader
    {
        private readonly Lock _lock = new();
        private readonly List<string> _reads = [];
        private readonly ManualResetEventSlim _released = new(true);
        private int _started;
        private int _readsBeforePause = int.MaxValue;

        public Func<string, GalleryFileDetails?> DetailsOf { get; set; } = _ => new GalleryFileDetails(200, 100);

        /// <summary>How many reads have begun, held ones included.</summary>
        public int Started => Volatile.Read(ref _started);

        public string[] Reads
        {
            get
            {
                lock (_lock)
                {
                    return [.. _reads];
                }
            }
        }

        public void Pause(int afterReads)
        {
            _readsBeforePause = afterReads;
            _released.Reset();
        }

        public void Release() => _released.Set();

        public GalleryFileDetails? Read(FileInfo file)
        {
            if (Interlocked.Increment(ref _started) > _readsBeforePause)
            {
                _released.Wait();
            }
            lock (_lock)
            {
                _reads.Add(file.Name);
            }
            return DetailsOf(file.Name);
        }
    }

    /// <summary>
    /// Stands in for reading files and counts how many reads are in flight at once. Each read takes a moment, so reads
    /// started together overlap.
    /// </summary>
    private sealed class OverlapCountingReader
    {
        private int _inFlight;
        private int _mostAtOnce;

        /// <summary>The most reads that were in flight at the same time.</summary>
        public int MostAtOnce => Volatile.Read(ref _mostAtOnce);

        public GalleryFileDetails? Read(FileInfo file)
        {
            var inFlight = Interlocked.Increment(ref _inFlight);
            int mostAtOnce;
            while ((mostAtOnce = Volatile.Read(ref _mostAtOnce)) < inFlight &&
                   Interlocked.CompareExchange(ref _mostAtOnce, inFlight, mostAtOnce) != mostAtOnce)
            {
            }

            var started = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(started).TotalMicroseconds < 200)
            {
                Thread.SpinWait(50);
            }

            Interlocked.Decrement(ref _inFlight);
            return new GalleryFileDetails(200, 100);
        }
    }
}
