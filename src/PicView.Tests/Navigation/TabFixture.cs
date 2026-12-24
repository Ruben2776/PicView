using System.Collections.Concurrent;
using System.Collections.Specialized;
using ObservableCollections;
using PicView.Core.FileSorting;
using PicView.Core.Gallery;
using PicView.Core.IPlatform;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Navigation.Interfaces;
using PicView.Core.ViewModels;
using PicView.Tests.Config;
using R3;

namespace PicView.Tests.Navigation;

/// <summary>
/// A core, Main Windows and tabs with the services and fakes the tab tests share: the folder they browse, decodes
/// a test holds, a fake file manager and fake date sources.
/// </summary>
public abstract class TabFixture : IDisposable
{
    protected readonly CoreViewModel _core;

    // The files the shared cache decoded, shown or ahead of the shown one
    protected readonly ConcurrentQueue<string> _decoded = new();

    // Decodes a test holds, by file name, until it gives their models
    protected readonly ConcurrentDictionary<string, TaskCompletionSource<ImageModel>> _heldDecodes = new();

    protected readonly ConcurrentDictionary<string, TaskCompletionSource> _decodesRequested = new();

    // A folder of the test's own, for the tests whose tabs browse files
    protected readonly string _folder = Path.Combine(Path.GetTempPath(), "PicViewTabTests_" + Guid.NewGuid());

    // The files CreateFiles writes, by name and by size
    protected static readonly string[] ByName = ["a.jpg", "b.jpg", "c.jpg", "d.jpg"];

    protected static readonly string[] BySize = ["b.jpg", "d.jpg", "c.jpg", "a.jpg"];

    protected TabFixture()
    {
        SetDefaults();
        TranslationManager.Init();
        _core = new CoreViewModel(null, file =>
        {
            _decoded.Enqueue(file.Name);
            if (_heldDecodes.TryGetValue(file.Name, out var held))
            {
                DecodeRequestedOf(file.Name).TrySetResult();
                return held.Task.GetAwaiter().GetResult();
            }

            return new ImageModel { FileInfo = file };
        }, GlobalSettingsAccess.Active(StartedSettings.New()));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }

        if (Directory.Exists(OtherFolder))
        {
            Directory.Delete(OtherFolder, true);
        }
    }

    // A second directory, beside the first, with the same files
    protected string OtherFolder => _folder + "_other";

    protected void CreateOtherFiles()
    {
        Directory.CreateDirectory(OtherFolder);
        foreach (var (name, size) in new[] { ("a.jpg", 30), ("b.jpg", 10), ("c.jpg", 20), ("d.jpg", 15) })
        {
            File.WriteAllBytes(Path.Combine(OtherFolder, name), new byte[size]);
        }
    }

    protected async Task OpenInOtherAsync(TabViewModel tab, string name)
    {
        var result = await tab.Load.LoadAsync(Path.Combine(OtherFolder, name));
        Assert.True(result.IsLoaded);
    }

    // The recording of the test whose flow runs, which work that test starts carries with it
    protected static readonly AsyncLocal<ConcurrentQueue<Exception>?> Recording = new();

    // Records what R3 hands its unhandled-exception handler meanwhile, as an exception in a subscription goes there
    // instead of to the caller. The handler is the whole process's, so only what reaches it in this test's flow is
    // recorded: work another test left running carries that test's flow, and its exceptions are not this test's
    internal static IDisposable RecordUnhandled(ConcurrentQueue<Exception> errors)
    {
        var previous = ObservableSystem.GetUnhandledExceptionHandler();
        Recording.Value = errors;
        ObservableSystem.RegisterUnhandledExceptionHandler(e =>
        {
            if (ReferenceEquals(Recording.Value, errors))
            {
                errors.Enqueue(e);
            }
            previous(e);
        });
        return Disposable.Create(() =>
        {
            ObservableSystem.RegisterUnhandledExceptionHandler(previous);
            Recording.Value = null;
        });
    }

    // Whether both tabs list the very same FileInfo objects in the same places, which a listing from the disk never
    // gives, as it makes its own
    protected static bool HaveTheSameFiles(TabViewModel a, TabViewModel b)
    {
        var first = a.ImageIterator!.Files;
        var second = b.ImageIterator!.Files;
        return first.Count == second.Count && first.Zip(second).All(pair => ReferenceEquals(pair.First, pair.Second));
    }

    protected static readonly FileOrder BySizeOrder = new(SortFilesBy.FileSize, true);

    protected static readonly FileOrder ByNameOrder = new(SortFilesBy.Name, true);

    // Shows the date a test gives a file by name, and none for the rest
    protected sealed class FakeFileDates : IFileDateSource
    {
        public ConcurrentDictionary<string, DateTime> Dates { get; } = new(StringComparer.OrdinalIgnoreCase);
        public ConcurrentQueue<string> Asked { get; } = new();

        public DateTime? DateOf(string path)
        {
            Asked.Enqueue(Path.GetFileName(path));
            return Dates.TryGetValue(Path.GetFileName(path), out var date) ? date : null;
        }
    }

    // Turns following the file manager on or off through the published setting, as its menu item does. Its
    // write-through stores the setting the File Orders read, so they and the Sort Action's availability agree. The
    // settings save nowhere, so no write of settings.json outlives the test
    protected void SetFollowing(bool following)
    {
        _core.AppSettings.Activate().IsFollowingSystemSorting.Value = following;
        Assert.Equal(following, Settings.Sorting.FollowSystemSorting);
    }

    // Following a file manager that shows no folder, so the Date field takes the dates it shows (ADR-0052)
    protected void ComposeFollowing(IFileDateSource fileDates, IFileDateSource? takenDates = null)
    {
        SetFollowing(true);
        ComposeServices(fileManager: new FakeFileManager(), fileDates: fileDates, takenDates: takenDates);
    }

    // The four files with file system dates a day apart in the order of their names, so by Date they are a, b, c, d
    // until the file manager says otherwise
    protected void CreateDatedFiles()
    {
        CreateFiles();
        var day = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        foreach (var name in ByName)
        {
            day = day.AddDays(1);
            File.SetCreationTimeUtc(PathOf(name), day);
            File.SetLastWriteTimeUtc(PathOf(name), day);
        }
    }

    // How crop, a Single Image and the Gallery File Limit hide an Expanded Gallery, or a Closed one
    public enum GalleryHiding
    {
        Crop,
        SingleImage,
        FileLimit,
        Closed
    }

    // A window whose gallery settings are started, as one that has opened
    protected MainWindowViewModel CreateStartedWindow()
    {
        var window = CreateWindow();
        window.WindowSettings.Gallery.Start();
        return window;
    }

    // Closes the windows as a Main Window closes, its tabs first and then its settings, and waits until the gallery of
    // each tab has run what it queued, its cancel included, so the test leaves no work running on its folder
    protected static async Task CloseAsync(params MainWindowViewModel[] windows)
    {
        var tabs = windows.SelectMany(static window => window.WindowTabs.Tabs.Value).ToArray();
        foreach (var window in windows)
        {
            window.WindowTabs.TearDown();
            window.WindowSettings.Dispose();
        }
        foreach (var tab in tabs)
        {
            if (tab.GalleryCoordinator is { } coordinator)
            {
                await coordinator.Idle;
            }
        }
    }

    protected void ShowGallery(TabViewModel tab, GalleryMode mode)
    {
        tab.Gallery.Initialize(_core.GallerySettings);
        tab.Gallery.Switcher.Start(mode is GalleryMode.Docked
            ? GalleryThumbDockMode.AlwaysVisible
            : GalleryThumbDockMode.AlwaysHidden);
        if (mode is GalleryMode.Expanded)
        {
            tab.Gallery.Switcher.ToggleExpanded();
        }
    }

    protected static bool IsLoaded(TabViewModel tab) =>
        tab.Gallery.LoadingState is GalleryLoadingState.Loaded && tab.Gallery.GalleryItems.Count == ByName.Length;

    protected static ConcurrentQueue<NotifyCollectionChangedAction> RecordItemChanges(TabViewModel tab)
    {
        var changes = new ConcurrentQueue<NotifyCollectionChangedAction>();
        tab.Gallery.GalleryItems.CollectionChanged +=
            (in NotifyCollectionChangedEventArgs<GalleryItemViewModel> e) => changes.Enqueue(e.Action);
        return changes;
    }

    protected static bool[] CheckMarksOf(TabOverviewViewModel tabs) =>
    [
        tabs.IsSortedByName.Value, tabs.IsSortedByFileSize.Value, tabs.IsSortedByCreationTime.Value,
        tabs.IsSortedByExtension.Value, tabs.IsSortedByLastAccessTime.Value, tabs.IsSortedByLastWriteTime.Value,
        tabs.IsSortedByRandomization.Value, tabs.IsSortedByDate.Value
    ];

    // Bounds each wait on a gate, so a failing test fails instead of hanging the run
    protected static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    // The tabs' services, which their Load lists the folder with in their window's order. The tabs follow the window's
    // settings, as in the app, so one published setting moves both
    protected void ComposeServices(IPlatformSpecificService? platform = null, IFileWatcherService? watcher = null,
        IFolderOrderSource? fileManager = null, TimeSpan? askLimit = null, IFileDateSource? fileDates = null,
        IFileDateSource? takenDates = null) =>
        _core.InitializeNavigation(TestTabServices.For(_core.SharedCache, platform: platform, watcher: watcher,
                globalSettings: _core.AppSettings, takenDates: takenDates) with
            {
                Orders = new DirectoryOrders(fileManager, askLimit),
                Dates = new FileDates(fileDates)
            },
            new NavigationService());

    // A file manager that shows the folders a test says, in the order it says, and records what it was asked
    protected sealed class FakeFileManager : IFolderOrderSource
    {
        public ConcurrentDictionary<string, FileOrder> Shown { get; } = new(StringComparer.OrdinalIgnoreCase);
        public ConcurrentQueue<string> Asked { get; } = new();

        // Closed, an ask waits here, as on a file manager that does not answer
        public ManualResetEventSlim Answering { get; } = new(true);
        public bool Throws { get; set; }

        public FileOrder? OrderOf(string directory)
        {
            Asked.Enqueue(directory);
            Answering.Wait(WaitLimit);
            if (Throws)
            {
                throw new InvalidOperationException("The file manager is gone");
            }

            return Shown.TryGetValue(directory, out var order) ? order : null;
        }
    }

    // Says which folder each tab watches, as the real watcher does, and reports no file event
    protected sealed class WatchingFileWatcher : IFileWatcherService
    {
        private readonly ConcurrentDictionary<TabViewModel, string> _watched = new();

        public void Watch(TabViewModel tab, string? directory = null)
        {
            if (directory is not null)
            {
                _watched[tab] = directory;
            }
        }

        public void Unwatch(TabViewModel tab) => _watched.TryRemove(tab, out _);
        public void RestartWatches() { }

        public bool IsWatching(TabViewModel tab, string directory) =>
            _watched.TryGetValue(tab, out var watched) &&
            string.Equals(watched, directory, StringComparison.OrdinalIgnoreCase);
    }

    // Holds every name comparison while closed, so a test can change the order while a listing or a sort by name runs
    protected sealed class GatedPlatform : TestTabServices.OrdinalPlatform, IDisposable
    {
        private readonly ManualResetEventSlim _open = new(true);
        private TaskCompletionSource _comparing = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // Set once a comparison waits at the closed gate
        public Task Comparing => Volatile.Read(ref _comparing).Task;

        public void Close()
        {
            Volatile.Write(ref _comparing, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            _open.Reset();
        }

        public void Open() => _open.Set();

        public override int CompareStrings(string str1, string str2)
        {
            if (!_open.IsSet)
            {
                Volatile.Read(ref _comparing).TrySetResult();
                if (!_open.Wait(WaitLimit))
                {
                    throw new TimeoutException("The gate was never opened");
                }
            }

            return base.CompareStrings(str1, str2);
        }

        public void Dispose()
        {
            _open.Set();
            _open.Dispose();
        }
    }

    // Files whose order by size differs from their order by name: ByName and BySize, unless others are given
    protected void CreateFiles(params (string Name, int Size)[] files)
    {
        Directory.CreateDirectory(_folder);
        if (files.Length is 0)
        {
            files = [("a.jpg", 30), ("b.jpg", 10), ("c.jpg", 20), ("d.jpg", 15)];
        }

        foreach (var (name, size) in files)
        {
            File.WriteAllBytes(PathOf(name), new byte[size]);
        }
    }

    protected string PathOf(string name) => Path.Combine(_folder, name);

    // Holds the decode of the file named name until the test gives its model
    protected TaskCompletionSource<ImageModel> HoldDecode(string name) =>
        _heldDecodes.GetOrAdd(name, static _ => new TaskCompletionSource<ImageModel>(
            TaskCreationOptions.RunContinuationsAsynchronously));

    protected TaskCompletionSource DecodeRequestedOf(string name) =>
        _decodesRequested.GetOrAdd(name, static _ => new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously));

    protected async Task OpenAsync(TabViewModel tab, string name)
    {
        var result = await tab.Load.LoadAsync(PathOf(name));
        Assert.True(result.IsLoaded);
    }

    protected static string[] NamesOf(TabViewModel tab) => tab.ImageIterator!.Files.Select(f => f.Name).ToArray();

    protected static string ListedAtShownIndex(TabViewModel tab) =>
        tab.ImageIterator!.Files[tab.ImageIterator.CurrentIndex].Name;

    protected static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    protected MainWindowViewModel CreateWindow(ITabHookups? hookups = null, TabViewModel? firstTab = null,
        ITabViewFactory? viewFactory = null, WindowSettings? windowSettings = null)
    {
        var vm = new MainWindowViewModel(_core, _core.Translation, _core.AppSettings, _core.GallerySettings,
            firstTab, windowSettings);
        if (hookups is not null)
        {
            vm.WindowTabs.SetHookups(hookups);
        }
        if (viewFactory is not null)
        {
            vm.WindowTabs.SetViewFactory(viewFactory);
        }
        return vm;
    }

    protected sealed class RecordingViewFactory : ITabViewFactory
    {
        public List<TabViewModel> Attached { get; } = [];

        public ITabViews Attach(TabViewModel tab)
        {
            Attached.Add(tab);
            return new FakeViews();
        }
    }

    protected sealed class FakeViews : ITabViews
    {
        public BindableReactiveProperty<object?> Control { get; } = new();
        public IReadOnlyBindableReactiveProperty<object?> View => Control;
        public bool IsDisposed { get; private set; }
        public void Dispose() => IsDisposed = true;
    }

    protected sealed class RecordingHookups : ITabHookups
    {
        public List<TabViewModel> Attached { get; } = [];
        public List<TabViewModel> Detached { get; } = [];

        public IDisposable Attach(TabViewModel tab)
        {
            Attached.Add(tab);
            return new Detaching(() => Detached.Add(tab));
        }

        private sealed class Detaching(Action detach) : IDisposable
        {
            public void Dispose() => detach();
        }
    }

    protected sealed class RecordingFileWatcher : IFileWatcherService
    {
        public List<TabViewModel> Unwatched { get; } = [];
        public void Watch(TabViewModel tab, string? directory = null) { }
        public void Unwatch(TabViewModel tab) => Unwatched.Add(tab);
        public void RestartWatches() { }
    }
}
