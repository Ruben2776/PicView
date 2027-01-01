using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using ImageMagick;
using PicView.Avalonia.Clipboard;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.DragAndDrop;
using PicView.Avalonia.Input;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Navigation;
using PicView.Avalonia.Printing;
using PicView.Avalonia.Services;
using PicView.Avalonia.StartUp;
using PicView.Avalonia.Views.Components;
using PicView.Avalonia.Views.Gallery;
using PicView.Avalonia.Views.UC.PopUps;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.ColorHandling;
using PicView.Core.Config;
using PicView.Core.Favorites;
using PicView.Core.FileHandling;
using PicView.Core.FileHistory;
using PicView.Core.FileSorting;
using PicView.Core.Gallery;
using PicView.Core.ImageDecoding;
using PicView.Core.IPlatform;
using PicView.Core.Keybindings;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Navigation.Interfaces;
using PicView.Core.Navigation.Tiff;
using PicView.Core.ProcessHandling;
using PicView.Core.Sizing;
using PicView.Core.Svg;
using PicView.Core.Titles;
using PicView.Core.Update;
using PicView.Core.ViewModels;
using PicView.Tests.FileHistory;
using PicView.Tests.Navigation;
using PicView.Tests.WindowBehavior;
using R3;
using BottomBar = PicView.Avalonia.Views.Components.BottomBar;
using ImageViewer = PicView.Avalonia.Views.Components.ImageViewer;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;
using StartUpMenu = PicView.Avalonia.Views.Components.StartUpMenu;

namespace PicView.Tests.StartUp;

[Collection("Sequential")]
public class AppLifecycleTests : IAsyncDisposable
{
    private const string MacOSTakesNoHandOvers = "macOS opens a second start in the running PicView without a hand-over";

    private readonly FileHistoryFileBackup _fileHistoryBackup = new();
    private readonly ConfigFileBackup _batchResizeConfigBackup = new(new BatchResizeWindowConfig());
    private readonly ConfigFileBackup _effectsConfigBackup = new(new EffectsWindowConfig());
    private readonly ConfigFileBackup _imageInfoConfigBackup = new(new ImageInfoWindowConfig());
    private readonly List<AppLifecycle> _apps = [];
    private readonly string _folder;
    private readonly CoreViewModel _core;
    private readonly NoPlatform _platform = new();
    private readonly FolderSharedFiles _sharedFiles;
    private readonly LifecycleWindowProvider _provider;
    private readonly List<string> _steps = [];
    private int _exits;

    // Saves of the App Settings made; a Window Setting change must not make one
    private int _settingsSaves;

    // A test holds the App Settings save: it ends when this does
    private TaskCompletionSource<bool>? _heldSave;

    private ValueTask<bool> CountingSave()
    {
        Interlocked.Increment(ref _settingsSaves);
        return _heldSave is { } held ? new ValueTask<bool>(held.Task) : ValueTask.FromResult(true);
    }

    // Bounds each wait on a held load, so a failing test fails instead of hanging the run
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    // How long a step gets to end before the file shows, which is the bug the held-load test catches
    private static readonly TimeSpan EarlyEndWait = TimeSpan.FromMilliseconds(500);

    // A test holds the load of the file at _heldPath: the image loader waits for _held, and says when it is asked
    private string? _heldPath;
    private readonly TaskCompletionSource<ImageModel> _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _heldRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // More held loads, for a test that holds several files, by path
    private readonly ConcurrentDictionary<string, HeldLoad> _holds = new(StringComparer.Ordinal);

    public AppLifecycleTests()
    {
        SetDefaults();
        TranslationManager.Init();
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        _folder = Path.Combine(Path.GetTempPath(), "PicViewAppLifecycleTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _core = new CoreViewModel(_platform, file =>
        {
            if (_holds.TryGetValue(file.FullName, out var hold))
            {
                hold.Requested.TrySetResult();
                return hold.Model.Task.GetAwaiter().GetResult();
            }

            if (file.FullName == _heldPath)
            {
                _heldRequested.TrySetResult();
                return _held.Task.GetAwaiter().GetResult();
            }

            return 
                file.Extension.Equals(".tif", StringComparison.OrdinalIgnoreCase)
                    ? ThreePageTiff(file)
                    : new ImageModel { FileInfo = file };
        }, saveSettings: CountingSave);
        _provider = new LifecycleWindowProvider(_core);
        _sharedFiles = new FolderSharedFiles(_folder);
    }

    public async ValueTask DisposeAsync()
    {
        // Let a load that a test left held end, so shutting down does not wait for it
        foreach (var hold in _holds.Values)
        {
            hold.Model.TrySetResult(new ImageModel());
        }

        _heldSave?.TrySetResult(true);

        // Shut down before deleting the folder, since a late save to a missing folder goes to the user's own
        foreach (var app in _apps)
        {
            await app.ShutdownAsync();
        }

        await WaitUntilShutDownAsync();

        foreach (var window in _provider.Created)
        {
            window.Close();
        }

        await DeleteFolderAsync();

        // A closed window's save starts in a continuation of its Closing handler, so it must have reached the config
        // gate before the backups wait on that gate
        Dispatcher.UIThread.RunJobs();

        _fileHistoryBackup.Dispose();
        _batchResizeConfigBackup.Dispose();
        _effectsConfigBackup.Dispose();
        _imageInfoConfigBackup.Dispose();
    }

    // ShutdownAsync returns at once when App Shutdown is already running, as after a test closes the last window, so its
    // save can still be on the way
    private async Task WaitUntilShutDownAsync()
    {
        var deadline = DateTime.UtcNow + WaitLimit;
        while (_exits < _apps.Count && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.True(_exits >= _apps.Count, "App Shutdown did not end in time");
    }

    // App Shutdown does not wait for background reads, such as of an image's size, and one still going keeps its file
    // from being deleted
    private async Task DeleteFolderAsync()
    {
        var deadline = DateTime.UtcNow + WaitLimit;
        while (Directory.Exists(_folder))
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && DateTime.UtcNow < deadline)
            {
                await Task.Delay(10);
            }
        }
    }

    [AvaloniaFact]
    public async Task StartAsync_WithoutAFile_ShowsTheNoImageTitle()
    {
        TranslationManager.LoadLanguage("en");
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);

        var tab = ViewModelOf(app.MainWindows.Open[0]).WindowTabs.ActiveTab.CurrentValue;
        Assert.Equal(TitlePhase.None, tab.Titles.Phase);
        Assert.Equal(TranslationManager.Translation.NoImage, tab.Titles.Title);
    }

    [AvaloniaFact]
    public async Task StartAsync_LanguageLoaded_FillsTheMenuTexts()
    {
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);

        // The language loads on a background thread; the menu texts follow it (ADR-0036)
        var deadline = DateTime.UtcNow.AddSeconds(10);
        var windowSettings = ViewModelOf(app.MainWindows.Open[0]).WindowSettings;
        while (string.IsNullOrEmpty(windowSettings.LoopingText.Value) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        Assert.False(string.IsNullOrEmpty(windowSettings.LoopingText.Value));
        Assert.False(string.IsNullOrEmpty(windowSettings.InterfaceText.Value));
    }

    [AvaloniaFact]
    public async Task StartAsync_FirstWindowShown_ActionSettingsWriteTheirStoredValue()
    {
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);
        await WaitUntilOpenedAsync(app.MainWindows.Open[0]);

        var toggled = !Settings.UIProperties.ShowFullPathInTitleBar;
        var vm = ViewModelOf(app.MainWindows.Open[0]);
        await vm.ActionRunner!.Run(Actions.ToggleShowFullPathInTitleBar);

        Assert.True(vm.AppSettings.IsActive);
        Assert.Equal(toggled, Settings.UIProperties.ShowFullPathInTitleBar);
    }

    [AvaloniaFact]
    public async Task StartAsync_FirstWindowShownWithoutAFile_GallerySettingsWriteTheirStoredValue()
    {
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);
        await WaitUntilOpenedAsync(app.MainWindows.Open[0]);

        var gallerySettings = _core.GallerySettings;
        var badges = !gallerySettings.ShowMotionPhotoBadges.Value;
        gallerySettings.GalleryItemSpacing.Value = 12;
        gallerySettings.GalleryLineSpacing.Value = 14;
        gallerySettings.ShowMotionPhotoBadges.Value = badges;
        Assert.Equal(12, Settings.Gallery.ItemSpacing);
        Assert.Equal(14, Settings.Gallery.LineSpacing);
        Assert.Equal(badges, Settings.Gallery.ShowMotionPhotoBadges);
    }

    [AvaloniaFact]
    public async Task ItemSizeSlider_DraggedInOneMainWindow_LeavesTheOther_AndSavesNothing()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var firstVm = ViewModelOf(first);
        var secondVm = ViewModelOf(second);
        var firstTab = firstVm.WindowTabs.ActiveTab.CurrentValue;
        firstTab.Gallery.Switcher.Start(true);
        var otherTab = secondVm.WindowTabs.ActiveTab.CurrentValue;
        otherTab.Gallery.Switcher.Start(true);
        var otherLook = otherTab.Gallery.Appearance.Value;
        var savesBefore = (_sharedFiles.Saves, Volatile.Read(ref _settingsSaves));

        var slider = new GalleryItemSizeSlider(firstTab.Gallery, firstVm.WindowSettings.Gallery);
        var mainSlider = slider.FindControl<Slider>("MainSlider")!;
        Assert.Equal(GalleryDefaults.DefaultDockedGalleryHeight, mainSlider.Value);
        // A drag, tick by tick
        foreach (var size in new[] { 90.0, 100, 110 })
        {
            mainSlider.Value = size;
        }
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(110, firstVm.WindowSettings.Gallery.DockedGalleryItemSize.Value);
        Assert.Equal(110, firstTab.Gallery.Appearance.Value.ItemHeight);
        Assert.Equal(GalleryDefaults.DefaultDockedGalleryHeight,
            secondVm.WindowSettings.Gallery.DockedGalleryItemSize.Value);
        Assert.Equal(otherLook, otherTab.Gallery.Appearance.Value);
        Assert.Equal(GalleryDefaults.DefaultDockedGalleryHeight, Settings.Gallery.DockedGalleryItemSize);
        Assert.Equal(savesBefore,
            (_sharedFiles.Saves, Volatile.Read(ref _settingsSaves)));
    }

    [AvaloniaFact]
    public async Task GalleryLookActions_InOneMainWindow_LeaveTheOtherAlone()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var firstGallery = ViewModelOf(first).WindowSettings.Gallery;
        var secondGallery = ViewModelOf(second).WindowSettings.Gallery;
        var recordLook = LookOf(Settings.Gallery);
        var savesBefore = (_sharedFiles.Saves, Volatile.Read(ref _settingsSaves));

        // What the gallery's Stretch and display mode menus run
        firstGallery.SetDockedStretchModeCommand.Execute(GalleryStretchMode.FillSquare);
        firstGallery.SetExpandedStretchModeCommand.Execute(GalleryStretchMode.Square);
        firstGallery.SetExpandedDisplayModeCommand.Execute(GalleryDisplayMode.Rows);
        firstGallery.ToggleExpandedDisplayModeCommand.Execute(Unit.Default);
        firstGallery.ToggleExpandedDisplayModeCommand.Execute(Unit.Default);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(GalleryStretchMode.FillSquare, firstGallery.DockedGalleryStretchMode.Value);
        Assert.Equal(GalleryStretchMode.Square, firstGallery.ExpandedGalleryStretchMode.Value);
        Assert.Equal(GalleryDisplayMode.Rows, firstGallery.ExpandedGalleryDisplayMode.Value);
        Assert.Equal(recordLook, LookOf(secondGallery));
        Assert.Equal(recordLook, LookOf(Settings.Gallery));
        Assert.Equal(savesBefore,
            (_sharedFiles.Saves, Volatile.Read(ref _settingsSaves)));
    }

    [AvaloniaFact]
    public async Task NewWindowFromOneWithAnotherLook_StartsWithIt()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var firstGallery = ViewModelOf(first).WindowSettings.Gallery;
        var recordLook = LookOf(Settings.Gallery);
        firstGallery.SetDockedStretchModeCommand.Execute(GalleryStretchMode.FillSquare);
        firstGallery.SetExpandedDisplayModeCommand.Execute(GalleryDisplayMode.Masonry);
        firstGallery.ExpandedGalleryItemSize.Value = 200;

        var opened = await app.MainWindows.OpenNewAsync(first);
        var openedVm = ViewModelOf(opened);
        var openedGallery = openedVm.WindowSettings.Gallery;

        Assert.Equal(LookOf(firstGallery), LookOf(openedGallery));
        Assert.Equal((GalleryStretchMode.FillSquare, GalleryDisplayMode.Masonry, 200.0),
            (openedGallery.DockedGalleryStretchMode.Value, openedGallery.ExpandedGalleryDisplayMode.Value,
                openedGallery.ExpandedGalleryItemSize.Value));
        var tab = openedVm.WindowTabs.ActiveTab.CurrentValue;
        tab.Gallery.Switcher.ToggleExpanded();
        Assert.Equal(GalleryDisplayMode.Masonry, tab.Gallery.Appearance.Value.DisplayMode);
        Assert.Equal(200, tab.Gallery.Appearance.Value.ItemHeight);
        Assert.Equal(recordLook, LookOf(Settings.Gallery));

        // Its commands are its own, started as it opened
        openedGallery.ToggleExpandedDisplayModeCommand.Execute(Unit.Default);
        Assert.Equal(GalleryDisplayMode.Grid, openedGallery.ExpandedGalleryDisplayMode.Value);
        Assert.Equal(GalleryDisplayMode.Masonry, firstGallery.ExpandedGalleryDisplayMode.Value);
    }

    [AvaloniaFact]
    public async Task CloseAsync_StoresTheGalleryLook()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var secondGallery = ViewModelOf(second).WindowSettings.Gallery;
        var recordLook = LookOf(Settings.Gallery);
        secondGallery.SetDockedStretchModeCommand.Execute(GalleryStretchMode.Square);
        secondGallery.SetExpandedStretchModeCommand.Execute(GalleryStretchMode.FillSquare);
        secondGallery.SetExpandedDisplayModeCommand.Execute(GalleryDisplayMode.Rows);
        secondGallery.ToggleExpandedDisplayModeCommand.Execute(Unit.Default);
        secondGallery.DockedGalleryItemSize.Value = 100;
        secondGallery.ExpandedGalleryItemSize.Value = 220;
        Assert.Equal(recordLook, LookOf(Settings.Gallery));
        var savesBeforeClose = _sharedFiles.Saves;

        await app.MainWindows.CloseAsync(second);

        Assert.Equal((100.0, 220.0, GalleryStretchMode.Square, GalleryStretchMode.FillSquare,
            GalleryDisplayMode.Grid, true), LookOf(Settings.Gallery));
        Assert.Equal(savesBeforeClose + 1, _sharedFiles.Saves);
        Assert.Equal(recordLook, LookOf(ViewModelOf(first).WindowSettings.Gallery));
    }

    [AvaloniaFact]
    public async Task ToggleDocked_ByHand_SetsItsWindowsStartsDocked_AndWritesNoRecord_AndSavesNothing()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var firstVm = ViewModelOf(first);
        var secondVm = ViewModelOf(second);
        var tab = firstVm.WindowTabs.ActiveTab.CurrentValue;
        var savesBefore = (_sharedFiles.Saves, Volatile.Read(ref _settingsSaves));

        await tab.Gallery.Switcher.ToggleDocked();

        Assert.Equal(GalleryMode.Docked, tab.Gallery.Mode.Value);
        Assert.True(firstVm.WindowSettings.Gallery.StartsDocked.Value);
        Assert.False(secondVm.WindowSettings.Gallery.StartsDocked.Value);
        Assert.False(Settings.Gallery.IsGalleryDocked);

        await tab.Gallery.Switcher.DockAt(GalleryDockPosition.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(GalleryDockPosition.Left, firstVm.WindowSettings.Gallery.DockPosition.Value);
        Assert.Equal(GalleryDockPosition.Bottom, secondVm.WindowSettings.Gallery.DockPosition.Value);
        Assert.Equal(GalleryDockPosition.Bottom, Settings.Gallery.DockPosition);
        Assert.Equal(savesBefore,
            (_sharedFiles.Saves, Volatile.Read(ref _settingsSaves)));
    }

    [AvaloniaFact]
    public async Task NewWindowFromOneDockedAtTheLeft_StartsItsTabsThere()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var firstTab = ViewModelOf(first).WindowTabs.ActiveTab.CurrentValue;
        await firstTab.Gallery.Switcher.DockAt(GalleryDockPosition.Left);
        var image = await WriteImageAsync("docked.jpg");

        var opened = await app.MainWindows.OpenNewAsync(first, image);

        var openedVm = ViewModelOf(opened);
        Assert.Equal(image, ShownFileOf(opened));
        Assert.Equal(GalleryDockPosition.Left, openedVm.WindowSettings.Gallery.DockPosition.Value);
        Assert.True(openedVm.WindowSettings.Gallery.StartsDocked.Value);
        var tab = openedVm.WindowTabs.ActiveTab.CurrentValue;
        Assert.Equal(GalleryMode.Docked, tab.Gallery.Mode.Value);
        Assert.Equal(GalleryDockPosition.Left, tab.Gallery.Appearance.Value.Dock);
        Assert.True(tab.Gallery.IsLeftDocked.Value);
        Assert.False(Settings.Gallery.IsGalleryDocked);
        Assert.Equal(GalleryDockPosition.Bottom, Settings.Gallery.DockPosition);
        // The shown gallery reads the image's details off the test's thread; that read ends before the folder goes
        await WaitUntilAsync(() => tab.Gallery.LoadingState is GalleryLoadingState.Loaded);
    }

    [AvaloniaFact]
    public async Task CloseAsync_StoresTheDockEdgeAndStartsDocked()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var secondTab = ViewModelOf(second).WindowTabs.ActiveTab.CurrentValue;
        await secondTab.Gallery.Switcher.DockAt(GalleryDockPosition.Left);
        Assert.Equal((GalleryDockPosition.Bottom, false), (Settings.Gallery.DockPosition, Settings.Gallery.IsGalleryDocked));
        var savesBeforeClose = _sharedFiles.Saves;

        await app.MainWindows.CloseAsync(second);

        Assert.Equal((GalleryDockPosition.Left, true), (Settings.Gallery.DockPosition, Settings.Gallery.IsGalleryDocked));
        Assert.Equal(savesBeforeClose + 1, _sharedFiles.Saves);
        var firstGallery = ViewModelOf(first).WindowSettings.Gallery;
        Assert.Equal((GalleryDockPosition.Bottom, false), (firstGallery.DockPosition.Value, firstGallery.StartsDocked.Value));
    }

    private static (double, double, GalleryStretchMode, GalleryStretchMode, GalleryDisplayMode, bool) LookOf(
        Core.Config.Gallery record) =>
        (record.DockedGalleryItemSize, record.ExpandedGalleryItemSize, record.DockedGalleryStretchMode,
            record.ExpandedGalleryStretchMode, record.ExpandedGalleryDisplayMode, record.RowsWasLastUsedDisplayMode);

    private static (double, double, GalleryStretchMode, GalleryStretchMode, GalleryDisplayMode, bool) LookOf(
        WindowGallerySettings settings) =>
        (settings.DockedGalleryItemSize.Value, settings.ExpandedGalleryItemSize.Value,
            settings.DockedGalleryStretchMode.Value, settings.ExpandedGalleryStretchMode.Value,
            settings.ExpandedGalleryDisplayMode.Value, settings.RowsWasLastUsedDisplayMode);

    [AvaloniaFact]
    public async Task FollowSystemSortingAction_TogglesTheSetting_AndTurnedOnAsksTheFileManagerForEveryListedFolder()
    {
        Assert.SkipWhen(OperatingSystem.IsLinux(), "Linux has no file manager to follow the sorting of");
        var fileManager = new RecordingFileManager();
        _core.InitializeNavigation(
            TestTabServices.For(_core.SharedCache, null,
                new RecordingWatcher(), platform: new NoPlatform(),
                globalSettings: _core.AppSettings) with
            {
                Orders = new DirectoryOrders(fileManager)
            },
            new NavigationService());
        // The item is shown where there is a file manager to ask
        Assert.True(_core.AppSettings.Activate().CanFollowSystemSorting);
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        await WaitUntilOpenedAsync(app.MainWindows.Open[0]);
        var vm = ViewModelOf(app.MainWindows.Open[0]);
        // A folder the tab lists, as after a Load there
        var folder = DirectoryOrders.KeyOf(Path.GetTempPath())!;
        vm.WindowTabs.ActiveTab.Value.Order.Record(folder);
        Assert.False(Settings.Sorting.FollowSystemSorting);

        await vm.ActionRunner!.Run(Actions.ToggleFollowSystemSorting);

        Assert.True(Settings.Sorting.FollowSystemSorting);
        Assert.True(_core.AppSettings.Activate().IsFollowingSystemSorting.Value);
        await WaitUntilAsync(() => fileManager.Asked.Contains(folder));

        fileManager.Asked.Clear();
        await vm.ActionRunner.Run(Actions.ToggleFollowSystemSorting);

        Assert.False(Settings.Sorting.FollowSystemSorting);
        Assert.False(_core.AppSettings.Activate().IsFollowingSystemSorting.Value);
        Assert.Empty(fileManager.Asked);
    }

    [AvaloniaFact]
    public async Task FollowSystemSortingAction_AccessToTheFileManagerRefused_AsksForNoFolder_AndSaysWhereToAllowIt()
    {
        Assert.SkipWhen(OperatingSystem.IsLinux(), "Linux has no file manager to follow the sorting of");
        var fileManager = new RecordingFileManager { Allows = false };
        _core.InitializeNavigation(
            TestTabServices.For(_core.SharedCache, null,
                new RecordingWatcher(), platform: new NoPlatform(),
                globalSettings: _core.AppSettings) with
            {
                Orders = new DirectoryOrders(fileManager)
            },
            new NavigationService());
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        await WaitUntilOpenedAsync(app.MainWindows.Open[0]);
        var vm = ViewModelOf(app.MainWindows.Open[0]);
        vm.WindowTabs.ActiveTab.Value.Order.Record(DirectoryOrders.KeyOf(Path.GetTempPath())!);
        _core.MainWindows.ActiveWindow.Value = vm;
        vm.ToolTip ??= new ToolTipViewModel();
        // The window takes each message as it comes, so they are kept here
        var shown = new ConcurrentQueue<string?>();
        using var showing = vm.ToolTip.ToolTipMessageSource.Subscribe(shown.Enqueue);
        await WaitUntilAsync(() =>
            TranslationManager.Translation.FollowSystemSortingNotAllowed is { Length: > 0 });

        await vm.ActionRunner!.Run(Actions.ToggleFollowSystemSorting);

        await WaitUntilAsync(() => shown.Contains(
            TranslationManager.Translation.FollowSystemSortingNotAllowed));
        Assert.Equal(1, fileManager.AccessRequests);
        Assert.Empty(fileManager.Asked);
        // The setting stays on: a refusal reads as no answer
        Assert.True(Settings.Sorting.FollowSystemSorting);
    }

    private sealed class RecordingFileManager : IFolderOrderSource
    {
        private int _accessRequests;

        public ConcurrentQueue<string> Asked { get; } = new();

        public bool Allows { get; init; } = true;

        public int AccessRequests => Volatile.Read(ref _accessRequests);

        public FileOrder? OrderOf(string directory)
        {
            Asked.Enqueue(directory);
            return null;
        }

        public bool RequestAccess()
        {
            Interlocked.Increment(ref _accessRequests);
            return Allows;
        }
    }

    [AvaloniaFact]
    public async Task StartAsync_SubdirectoriesToggledOnTheStartUpMenu_WritesAndRestartsTheWatches()
    {
        var watcher = new RecordingWatcher();
        _core.InitializeNavigation(
            TestTabServices.For(_core.SharedCache, null,
                watcher, platform: new NoPlatform(),
                globalSettings: _core.AppSettings),
            new NavigationService());
        // No file manager to ask, so nothing to follow
        Assert.False(_core.AppSettings.Activate().CanFollowSystemSorting);
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        await WaitUntilOpenedAsync(app.MainWindows.Open[0]);

        var toggled = !_core.AppSettings.Activate().IsIncludingSubdirectories.Value;
        _core.AppSettings.Activate().IsIncludingSubdirectories.Value = toggled;

        Assert.Equal(toggled, Settings.Sorting.IncludeSubDirectories);
        Assert.Equal(1, watcher.Restarts);
        Assert.Equal(toggled, watcher.StoredWhenRestarted);
    }

    [AvaloniaFact]
    public async Task StartAsync_FirstWindowShown_ExtraSettingsAreNotStarted()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        await WaitUntilOpenedAsync(app.MainWindows.Open[0]);
        var margin = Settings.WindowProperties.Margin;

        _core.AppSettings.Activate().WindowMargin.Value = 42;

        Assert.Equal(margin, Settings.WindowProperties.Margin);
    }

    [AvaloniaFact]
    public async Task OpenAtAppStart_WithASource_ShowsTheViewerBeforeTheImage()
    {
        var a = await WriteImageAsync("a.jpg");
        var app = CreateApp();

        var (window, setUp) = app.MainWindows.OpenAtAppStart(a, null);
        // Showing the window at startup lays out its bars
        window.SharedTitleBar = new CustomTitleBar();
        window.SharedBottomBar = new BottomBar();

        Assert.IsType<ImageViewer>(Assert.IsType<NavigableView>(ViewOf(window)).Viewer);
        await setUp;
    }

    [AvaloniaFact]
    public async Task OpenAtAppStart_WithASource_FitsTheFirstImageThroughTheFitter()
    {
        // Without AutoFit the window is shown at once, so the first image's Fit comes only from the fitter's NewImage
        // input, which must be attached before the image shows
        Settings.WindowProperties.AutoFit = false;
        Settings.UIProperties.OpeningMode = OpeningMode.NewWindow;
        _provider.GivesBars = true;
        var a = WritePng("a.png");
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, ["PicView", a]);
        var vm = ViewModelOf(app.MainWindows.Open[0]);
        // The source opens on another thread
        var deadline = DateTime.UtcNow + WaitLimit;
        while (!_provider.Fits.Any(static fitted => fitted.Cause is FitCause.NewImage) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        // The headless window has no laid-out content, so a Fixed Window fits to nothing; the Fit is what is under test
        Assert.False(double.IsNaN(vm.ImageWidth.Value));
        Assert.Contains(_provider.Fits, static fitted => fitted.Cause is FitCause.NewImage);
    }

    [AvaloniaFact]
    public void OpenAtAppStart_WithNothing_HasItsMenuBeforeItIsShown()
    {
        var app = CreateApp();

        var (window, _) = app.MainWindows.OpenAtAppStart(null, null);

        Assert.IsType<StartUpMenu>(ViewOf(window));
    }

    [AvaloniaFact]
    public async Task AppStart_ContinueSession_OpensActiveFirst_ThenOthersInOrder()
    {
        Settings.StartUp.Behavior = StartUpBehavior.ContinueSession;
        _provider.GivesBars = true;
        var a = WritePng("a.png");
        var b = WritePng("b.png");
        var c = WritePng("c.png");
        RecordLastSession([a, b, c], activeIndex: 1);
        var app = CreateApp();
        string? activeWhenOthersBegan = null;
        _provider.OnCreated = window =>
        {
            var created = ViewModelOf(window).WindowTabs;
            created.Tabs.Value.CollectionChanged += (_, _) =>
                activeWhenOthersBegan ??= created.ActiveTab.Value.ViewHistory.Current?.HistoryPath;
        };

        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var tabs = ViewModelOf(window).WindowTabs;
        var opensWith = tabs.ActiveTab.CurrentValue;
        // Only the startup order shows a window that App Start has not shown
        await WaitUntilOpenedAsync(window);
        await WaitUntilAsync(() => tabs.Tabs.Value.Count == 3 &&
                                   tabs.Tabs.Value.All(static tab => tab.ViewHistory.Current is not null));

        Assert.Equal(b, activeWhenOthersBegan);
        Assert.Equal([a, b, c], tabs.Tabs.Value.Select(static tab => tab.ViewHistory.Current?.HistoryPath));
        Assert.Same(opensWith, tabs.Tabs.Value[1]);
        Assert.Same(opensWith, tabs.ActiveTab.CurrentValue);
    }

    [AvaloniaFact]
    public async Task AppStart_ContinueSession_OtherFileGone_IsSkipped_AndTheRestKeepTheirOrder()
    {
        Settings.StartUp.Behavior = StartUpBehavior.ContinueSession;
        _provider.GivesBars = true;
        var a = WritePng("a.png");
        var b = WritePng("b.png");
        var c = WritePng("c.png");
        var d = WritePng("d.png");
        RecordLastSession([a, b, c, d], activeIndex: 2);
        File.Delete(b);
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var tabs = ViewModelOf(window).WindowTabs;
        var opensWith = tabs.ActiveTab.CurrentValue;
        await WaitUntilOpenedAsync(window);
        await WaitUntilAsync(() => tabs.Tabs.Value.Count == 3 &&
                                   tabs.Tabs.Value.All(static tab => tab.ViewHistory.Current is not null));
        // Time for a tab for the missing file to be made, had one been
        await Task.Delay(EarlyEndWait, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([a, c, d], tabs.Tabs.Value.Select(static tab => tab.ViewHistory.Current?.HistoryPath));
        Assert.Same(opensWith, tabs.Tabs.Value[1]);
        Assert.Same(opensWith, tabs.ActiveTab.CurrentValue);
    }

    [AvaloniaFact]
    public async Task Shutdown_RecordsTheLastSession_InTheFileHistoryFile()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var tabs = ViewModelOf(window).WindowTabs;
        var a = await WriteImageAsync("a.jpg");
        var b = await WriteImageAsync("b.jpg");
        var c = await WriteImageAsync("c.jpg");
        await SourceOpener.OpenAsync(window, _core, a);
        var second = tabs.CreateTab();
        await SourceOpener.OpenAsync(window, _core, b, tab: second);
        var third = tabs.CreateTab();
        await SourceOpener.OpenAsync(window, _core, c, tab: third);
        tabs.SelectTab(second);
        Dispatcher.UIThread.RunJobs();

        await app.ShutdownAsync();
        FileHistoryManager.Unload();
        FileHistoryManager.Initialize(Path.Combine(_folder, "history.json"));

        var session = FileHistoryManager.LastSession;
        Assert.NotNull(session);
        Assert.Equal([a, b, c], session.Sources);
        Assert.Equal(1, session.ActiveIndex);
    }

    [AvaloniaFact]
    public async Task AppStart_BehaviorNone_LoadsTheLastFileBeforeTheFirstWindow()
    {
        Settings.StartUp.Behavior = StartUpBehavior.None;
        var a = WritePng("a.png");
        // The Last File as the user's own file history holds it, which App Start loads
        FileHistoryManager.Initialize();
        FileHistoryManager.LastFile = a;
        await FileHistoryManager.SaveToFileAsync();
        FileHistoryManager.Unload();
        string? lastFileWhenWindowMade = null;
        _provider.OnCreated = _ => lastFileWhenWindowMade ??= FileHistoryManager.LastFile;
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);

        // The start-up menu's Open last file finds it however fast it is clicked
        Assert.Equal(a, lastFileWhenWindowMade);
    }

    [AvaloniaFact]
    public async Task StartUpMenu_ReattachedAfterAViewer_OpensTheLastFileOnce()
    {
        Settings.StartUp.Behavior = StartUpBehavior.None;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        await WaitUntilOpenedAsync(window);
        var tab = ViewModelOf(window).WindowTabs.ActiveTab.Value;
        var menu = Assert.IsType<StartUpMenu>(ViewOf(window));
        var host = new ContentControl { Content = menu };
        window.Content = host;
        await WaitUntilAsync(() => menu.IsLoaded);

        var ticket = tab.SetLoading();
        Assert.IsType<NavigableView>(ViewOf(window));
        host.Content = null;
        Assert.False(menu.IsLoaded);
        tab.EndLoading(ticket);
        Assert.Same(menu, ViewOf(window));
        host.Content = menu;
        await WaitUntilAsync(() => menu.IsLoaded);

        var path = WritePng("last.png");
        FileHistoryManager.LastFile = path;
        var previous = Application.Current!.DataContext;
        Application.Current.DataContext = _core;
        try
        {
            var version = tab.BeginLoad();
            Assert.True(menu.OpenLastFileButton.IsEffectivelyEnabled);
            menu.OpenLastFileButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            await WaitUntilAsync(() => string.Equals(ShownFileOf(window), path, StringComparison.Ordinal) &&
                                       !tab.Load.IsLoading.Value);
            Assert.True(tab.IsLatestLoad(version + 1));
        }
        finally
        {
            Application.Current.DataContext = previous;
        }
    }

    [AvaloniaFact]
    public async Task AppStart_ContinueSession_HistoryOff_ShowsStartUpMenu()
    {
        Settings.StartUp.Behavior = StartUpBehavior.ContinueSession;
        _provider.GivesBars = true;
        var a = WritePng("a.png");
        var b = WritePng("b.png");
        RecordLastSession([a, b], activeIndex: 0);
        Settings.Navigation.IsFileHistoryEnabled = false;
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        await WaitUntilOpenedAsync(window);

        Assert.IsType<StartUpMenu>(ViewOf(window));
        Assert.Single(ViewModelOf(window).WindowTabs.Tabs.Value);
    }

    [AvaloniaFact]
    public async Task AppStart_OpenLastFileSideBySide_InAFolderNamedLikeTheStartUpDirectory_ListsTheFilesOwnFolder()
    {
        // The remembered start-up directory Photos is a prefix of Photos 2023's name, but does not hold the last file
        Settings.StartUp.Behavior = StartUpBehavior.OpenLastFile;
        Settings.Sorting.IncludeSubDirectories = true;
        Settings.ImageScaling.ShowImageSideBySide = true;
        _provider.GivesBars = true;
        Directory.CreateDirectory(Path.Combine(_folder, "Photos"));
        Directory.CreateDirectory(Path.Combine(_folder, "Photos 2023"));
        WritePng(Path.Combine("Photos", "x.png"));
        WritePng(Path.Combine("Photos", "y.png"));
        var a = WritePng(Path.Combine("Photos 2023", "a.png"));
        WritePng(Path.Combine("Photos 2023", "b.png"));
        FileHistoryManager.Initialize(Path.Combine(_folder, "history.json"));
        FileHistoryManager.LastFile = a;
        FileHistoryManager.StartUpDirectory = Path.Combine(_folder, "Photos");
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        await WaitUntilOpenedAsync(window);
        var tab = ViewModelOf(window).WindowTabs.ActiveTab.Value;
        await WaitUntilAsync(() => tab.ImageIterator is { Files.Count: > 0 });

        Assert.Equal(Path.Combine(_folder, "Photos 2023"), tab.Order.ListedDirectory.CurrentValue);
        Assert.Equal(["a.png", "b.png"], tab.ImageIterator!.Files.Select(f => f.Name));
        Assert.Equal(a, tab.Model.FileInfo?.FullName);
    }

    [AvaloniaFact]
    public async Task AppStart_OpenLastFile_HistoryOff_ShowsStartUpMenu()
    {
        Settings.StartUp.Behavior = StartUpBehavior.OpenLastFile;
        var a = WritePng("a.png");
        FileHistoryManager.Initialize(Path.Combine(_folder, "history.json"));
        FileHistoryManager.LastFile = a;
        Settings.Navigation.IsFileHistoryEnabled = false;
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        await WaitUntilOpenedAsync(window);

        Assert.IsType<StartUpMenu>(ViewOf(window));
        Assert.Null(Assert.Single(ViewModelOf(window).WindowTabs.Tabs.Value).ViewHistory.Current);
    }

    [AvaloniaFact]
    public async Task AppStart_WithSource_IgnoresContinueSession()
    {
        Settings.StartUp.Behavior = StartUpBehavior.ContinueSession;
        _provider.GivesBars = true;
        var a = WritePng("a.png");
        var b = WritePng("b.png");
        var x = WritePng("x.png");
        RecordLastSession([a, b], activeIndex: 1);
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, ["PicView", x]);
        var window = app.MainWindows.Open[0];
        var tabs = ViewModelOf(window).WindowTabs;
        await WaitUntilOpenedAsync(window);
        await WaitUntilAsync(() => tabs.ActiveTab.CurrentValue.ViewHistory.Current is not null);
        // Time for a restore to begin, had one been started
        await Task.Delay(EarlyEndWait, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(x, Assert.Single(tabs.Tabs.Value).ViewHistory.Current?.HistoryPath);
    }

    // The Last Session as the file history of the test folder holds it, loaded already, so App Start reads no other
    private void RecordLastSession(List<string> sources, int activeIndex)
    {
        FileHistoryManager.Initialize(Path.Combine(_folder, "history.json"));
        FileHistoryManager.RecordSession(new LastSession { Sources = sources, ActiveIndex = activeIndex });
    }

    [AvaloniaFact]
    public async Task AppStart_AutoFit_OpensCenteredOnItsScreen()
    {
        Settings.WindowProperties.AutoFit = true;
        Settings.WindowProperties.Left = 123;
        Settings.WindowProperties.Top = 45;
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);
        Dispatcher.UIThread.RunJobs();

        var window = app.MainWindows.Open[0];
        Assert.Equal(WindowStartupLocation.CenterScreen, window.WindowStartupLocation);
        // The headless platform finds no screen from the window, so its fitter reads a fallback screen; the screen the
        // window opens on, which CenterScreen centers it in, is the platform's only one
        var opensOn = window.Screens.Primary!;
        var screen = new ScreenSize
        {
            X = opensOn.Bounds.X, Y = opensOn.Bounds.Y, Width = opensOn.Bounds.Width, Height = opensOn.Bounds.Height,
            WorkingAreaX = opensOn.WorkingArea.X, WorkingAreaY = opensOn.WorkingArea.Y,
            WorkingAreaWidth = opensOn.WorkingArea.Width, WorkingAreaHeight = opensOn.WorkingArea.Height,
            Scaling = opensOn.Scaling
        };
        var centered = WindowPlacement.Centered(screen, window.ClientSize.Width, window.ClientSize.Height);
        // Avalonia centers a CenterScreen window itself, so it may round a pixel apart from WindowPlacement
        Assert.InRange(window.Position.X, centered.X - 1, centered.X + 1);
        Assert.InRange(window.Position.Y, centered.Y - 1, centered.Y + 1);
    }

    [AvaloniaFact]
    public async Task AppStart_AutoFitWithAnImage_KeepsTheCenterItOpenedAtThroughItsFirstResize()
    {
        Settings.WindowProperties.AutoFit = true;
        Settings.WindowProperties.KeepCentered = false;
        Settings.UIProperties.OpeningMode = OpeningMode.NewWindow;
        _provider.GivesBars = true;
        var a = WritePng("a.png", 640, 480);
        PixelPoint? centerWhenOpened = null;
        Size? sizeWhenOpened = null;
        _provider.OnCreated = window =>
        {
            // The headless window has no view to size it, so it is given content that takes the size its image is
            // fitted to, as the main view's image does; the window shows at the Fit's window size, bars included, and
            // shrinks to that content once it follows it again
            var vm = ViewModelOf(window);
            var content = new Border();
            vm.ImageWidth.Subscribe(width => content.Width = width).AddTo(window.Disposables);
            vm.ImageHeight.Subscribe(height => content.Height = height).AddTo(window.Disposables);
            window.Content = content;
            window.Opened += (_, _) =>
            {
                centerWhenOpened = CenterOf(window);
                sizeWhenOpened = window.ClientSize;
            };
        };
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, ["PicView", a]);
        // The source opens on another thread
        var deadline = DateTime.UtcNow + WaitLimit;
        while (!_provider.Fits.Any(static fitted => fitted.Cause is FitCause.NewImage) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        Dispatcher.UIThread.RunJobs();

        var window = app.MainWindows.Open[0];
        Assert.Equal(WindowStartupLocation.CenterScreen, window.WindowStartupLocation);
        Assert.NotNull(sizeWhenOpened);
        Assert.Equal(new Size(640, 480), window.ClientSize);
        Assert.NotEqual(sizeWhenOpened, window.ClientSize);
        // Avalonia centers a CenterScreen window itself, so it may round a pixel apart from the fitter's placement
        var center = CenterOf(window);
        Assert.InRange(center.X, centerWhenOpened!.Value.X - 1, centerWhenOpened.Value.X + 1);
        Assert.InRange(center.Y, centerWhenOpened.Value.Y - 1, centerWhenOpened.Value.Y + 1);
    }

    private static PixelPoint CenterOf(Window window) =>
        new(window.Position.X + (int)window.ClientSize.Width / 2, window.Position.Y + (int)window.ClientSize.Height / 2);

    [AvaloniaFact]
    public async Task AppStart_FixedWindow_OpensAtItsLastPosition()
    {
        Settings.WindowProperties.AutoFit = false;
        Settings.WindowProperties.Left = 123;
        Settings.WindowProperties.Top = 45;
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new PixelPoint(123, 45), app.MainWindows.Open[0].Position);
    }

    [AvaloniaFact]
    public async Task AppStart_Maximized_OpensOnItsLastScreen()
    {
        Settings.WindowProperties.Maximized = true;
        Settings.WindowProperties.Left = 123;
        Settings.WindowProperties.Top = 45;
        PixelPoint? positionWhenMaximized = null;
        _provider.OnCreated = window => ViewModelOf(window).WindowModeState.Subscribe(state =>
        {
            if (state.Mode is WindowMode.Maximized && positionWhenMaximized is null)
            {
                positionWhenMaximized = window.Position;
            }
        });
        var app = CreateApp();

        var (_, setUp) = app.MainWindows.OpenAtAppStart(null, null);
        await setUp;
        Dispatcher.UIThread.RunJobs();

        // The headless platform does not maximize natively, and reports the window back as Normal once it shows, so
        // the moment under test is the Window Mode turning Maximized: the window is on its last screen by then
        Assert.Equal(new PixelPoint(123, 45), positionWhenMaximized);
    }

    [AvaloniaTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task OpenNew_OpensOnTopOfItsOpener(bool keepCentered, bool autoFit)
    {
        Settings.WindowProperties.KeepCentered = keepCentered;
        Settings.WindowProperties.AutoFit = autoFit;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        Dispatcher.UIThread.RunJobs();
        var opener = app.MainWindows.Open[0];
        // The headless window has no view to size it, so it is given content of a size, which an AutoFit window takes,
        // and that size, which a window that keeps its size takes; then a place off-center
        opener.Content = new Border { Width = 640, Height = 480 };
        opener.Width = 640;
        opener.Height = 480;
        Dispatcher.UIThread.RunJobs();
        opener.Position = new PixelPoint(123, 45);

        var opened = await app.MainWindows.OpenNewAsync(opener);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new PixelPoint(123, 45), opener.Position);
        Assert.Equal(new Size(640, 480), opener.Bounds.Size);
        Assert.Equal(opener.Position, opened.Position);
        Assert.Equal(opener.Bounds.Width, opened.Width);
        Assert.Equal(opener.Bounds.Height, opened.Height);
        Assert.Equal(opener.Bounds.Size, opened.Bounds.Size);
    }

    [AvaloniaFact]
    public async Task MovedTab_OpensAtTheCursor()
    {
        Settings.WindowProperties.AutoFit = true;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = ViewModelOf(app.MainWindows.Open[0]);
        var tab = first.WindowTabs.CreateTab();
        first.WindowTabs.MoveOut(tab);

        var moved = await app.MainWindows.OpenForMovedTabAsync(tab, new PixelPoint(40, 40), 800, 600);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new PixelPoint(40, 40), moved.Position);
    }

    [AvaloniaFact]
    public async Task MovedTab_StartUpMenuInAnAutoFitWindow_OpensAtTheOriginsSize()
    {
        Settings.WindowProperties.AutoFit = true;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = ViewModelOf(app.MainWindows.Open[0]);
        var tab = first.WindowTabs.CreateTab();
        first.WindowTabs.MoveOut(tab);

        var moved = await app.MainWindows.OpenForMovedTabAsync(tab, new PixelPoint(40, 40), 800, 600);
        Dispatcher.UIThread.RunJobs();

        Assert.IsType<StartUpMenu>(tab.CurrentView.Value);
        Assert.Equal(new Size(800, 600), moved.Bounds.Size);
    }

    [AvaloniaFact]
    public async Task OpenNewAsync_FromAWindow_StartsWithThatWindowsSettingsNotTheRecords()
    {
        Settings.WindowProperties.AutoFit = false;
        Settings.WindowProperties.TopMost = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        first.WindowModeSwitcher.SetAutoFit(true);
        ViewModelOf(first).WindowSettings.IsTopMost.Value = true;
        var record = (Settings.WindowProperties.AutoFit, Settings.WindowProperties.TopMost);

        var opened = ViewModelOf(await app.MainWindows.OpenNewAsync(first));

        Assert.Equal((false, false), record);
        Assert.True(opened.WindowModeState.CurrentValue.AutoFit);
        Assert.True(opened.WindowSettings.IsTopMost.Value);
    }

    [AvaloniaFact]
    public async Task OpenNewAsync_ChangingTheNewWindow_LeavesItsOpenerAlone()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var firstVm = ViewModelOf(first);
        first.WindowModeSwitcher.SetAutoFit(true);
        firstVm.WindowSettings.IsTopMost.Value = true;
        var opened = await app.MainWindows.OpenNewAsync(first);
        var openedVm = ViewModelOf(opened);

        opened.WindowModeSwitcher.SetAutoFit(false);
        openedVm.WindowSettings.IsTopMost.Value = false;

        Assert.False(openedVm.WindowModeState.CurrentValue.AutoFit);
        Assert.False(openedVm.WindowSettings.IsTopMost.Value);
        Assert.True(firstVm.WindowModeState.CurrentValue.AutoFit);
        Assert.True(firstVm.WindowSettings.IsTopMost.Value);
    }

    [AvaloniaFact]
    public async Task AutoFitWindowAction_InOneMainWindow_LeavesTheOtherAlone()
    {
        Settings.WindowProperties.AutoFit = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var firstVm = ViewModelOf(first);
        var secondVm = ViewModelOf(second);
        Assert.False(firstVm.WindowModeState.CurrentValue.AutoFit);
        Assert.False(secondVm.WindowModeState.CurrentValue.AutoFit);

        await firstVm.ActionRunner!.Run(Actions.AutoFitWindow);
        Dispatcher.UIThread.RunJobs();

        Assert.True(firstVm.WindowModeState.CurrentValue.AutoFit);
        Assert.False(secondVm.WindowModeState.CurrentValue.AutoFit);

        await firstVm.ActionRunner.Run(Actions.AutoFitWindow);
        Dispatcher.UIThread.RunJobs();

        Assert.False(firstVm.WindowModeState.CurrentValue.AutoFit);
        Assert.False(secondVm.WindowModeState.CurrentValue.AutoFit);
    }

    [AvaloniaFact]
    public async Task NormalWindowAction_TurnsAutoFitOffInItsOwnWindowOnly()
    {
        Settings.WindowProperties.AutoFit = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        first.WindowModeSwitcher.SetAutoFit(true);
        var second = await app.MainWindows.OpenNewAsync(first);
        var firstVm = ViewModelOf(first);
        var secondVm = ViewModelOf(second);
        Assert.True(firstVm.WindowModeState.CurrentValue.AutoFit);
        Assert.True(secondVm.WindowModeState.CurrentValue.AutoFit);

        await firstVm.ActionRunner!.Run(Actions.NormalWindow);
        Dispatcher.UIThread.RunJobs();

        Assert.False(firstVm.WindowModeState.CurrentValue.AutoFit);
        Assert.True(secondVm.WindowModeState.CurrentValue.AutoFit);
    }

    [AvaloniaFact]
    public async Task OpenForMovedTabAsync_StartsWithTheSettingsOfTheWindowTheTabCameFrom()
    {
        Settings.WindowProperties.AutoFit = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var source = app.MainWindows.Open[0];
        source.WindowModeSwitcher.SetAutoFit(true);
        var sourceVm = ViewModelOf(source);
        var tab = sourceVm.WindowTabs.CreateTab();
        sourceVm.WindowTabs.MoveOut(tab);

        var moved = ViewModelOf(await app.MainWindows.OpenForMovedTabAsync(tab, new PixelPoint(40, 40), 800, 600));

        Assert.True(moved.WindowModeState.CurrentValue.AutoFit);
    }

    [AvaloniaFact]
    public async Task OpenNewAsync_NoOpener_StartsFromTheRecord()
    {
        Settings.WindowProperties.AutoFit = false;
        Settings.WindowProperties.TopMost = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        first.WindowModeSwitcher.SetAutoFit(true);
        ViewModelOf(first).WindowSettings.IsTopMost.Value = true;
        using var fromRecord = WindowSettings.FromRecord(Settings);

        var opened = ViewModelOf(await app.MainWindows.OpenNewAsync(null)).WindowSettings;

        Assert.Equal(fromRecord.StartingMode, opened.StartingMode);
        Assert.Equal(fromRecord.Bounds, opened.Bounds);
        Assert.Equal(fromRecord.IsTopMost.Value, opened.IsTopMost.Value);
        Assert.Equal(fromRecord.IsStayingCentered.Value, opened.IsStayingCentered.Value);
    }

    [AvaloniaFact]
    public async Task OpenNewAsync_FromAMaximizedOpener_OpensAtItsLastNormalBounds()
    {
        Settings.WindowProperties.AutoFit = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var opener = app.MainWindows.Open[0];
        opener.Width = 800;
        opener.Height = 600;
        Dispatcher.UIThread.RunJobs();
        opener.Position = new PixelPoint(123, 45);
        opener.WindowModeSwitcher.ToggleMaximized();
        // Where a maximized window sits, at the origin of its work area
        opener.Position = new PixelPoint(0, 0);

        var opened = await app.MainWindows.OpenNewAsync(opener);

        Assert.Equal(new PixelPoint(123, 45), opened.Position);
        Assert.NotEqual(-32000, opened.Position.X);
        Assert.Equal(new NormalBounds(123, 45, 800, 600), ViewModelOf(opened).WindowSettings.Bounds);
    }

    [AvaloniaFact]
    public async Task Open_WithAutoFitAndStayCenteredOff_KeepsTheWindowsPosition()
    {
        Settings.WindowProperties.AutoFit = true;
        Settings.WindowProperties.KeepCentered = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var a = await WriteImageAsync("a.jpg");
        var b = await WriteImageAsync("b.jpg");
        // Both the same pixel size, so the second open fits the window to the size it has
        Hold(a).Model.SetResult(SizedModel(a));
        Hold(b).Model.SetResult(SizedModel(b));
        await SourceOpener.OpenAsync(window, _core, a);
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(123, 45);

        await SourceOpener.OpenAsync(window, _core, b);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new PixelPoint(123, 45), window.Position);
    }

    [AvaloniaFact]
    public async Task SortAction_OnATabThatListsNothing_SetsTheDefaultFileOrder_WhichEveryMainWindowShows()
    {
        Settings.Sorting.SortPreference = (int)SortFilesBy.Name;
        Settings.Sorting.Ascending = true;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var firstVm = ViewModelOf(first);
        var secondVm = ViewModelOf(second);

        await firstVm.ActionRunner!.Run(Actions.SortFilesBySize);
        await firstVm.ActionRunner.Run(Actions.SortFilesDescending);

        Assert.True(firstVm.WindowTabs.IsSortedByFileSize.Value);
        Assert.False(firstVm.WindowTabs.IsSortedByName.Value);
        Assert.False(firstVm.WindowTabs.IsAscending.Value);
        Assert.True(secondVm.WindowTabs.IsSortedByFileSize.Value);
        Assert.False(secondVm.WindowTabs.IsSortedByName.Value);
        Assert.False(secondVm.WindowTabs.IsAscending.Value);
        // Written as the sort is made, not when a window closes
        Assert.Equal((int)SortFilesBy.FileSize, Settings.Sorting.SortPreference);
        Assert.False(Settings.Sorting.Ascending);
    }

    [AvaloniaFact]
    public async Task SortAction_SavesTheDefaultFileOrderAtOnce()
    {
        Settings.Sorting.SortPreference = (int)SortFilesBy.Name;
        Settings.Sorting.Ascending = true;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var vm = ViewModelOf(app.MainWindows.Open[0]);
        var savesBefore = _sharedFiles.Saves;
        var settingsSavesBefore = Volatile.Read(ref _settingsSaves);

        await vm.ActionRunner!.Run(Actions.SortFilesBySize);

        Assert.Equal(settingsSavesBefore + 1, Volatile.Read(ref _settingsSaves));
        Assert.Equal(savesBefore, _sharedFiles.Saves);
    }

    [AvaloniaFact]
    public async Task SortFilesByDateAction_SetsTheDateField_AndItsCheckMark()
    {
        Settings.Sorting.SortPreference = (int)SortFilesBy.Name;
        Settings.Sorting.Ascending = true;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var vm = ViewModelOf(app.MainWindows.Open[0]);

        await vm.ActionRunner!.Run(Actions.SortFilesByDate);

        Assert.True(vm.WindowTabs.IsSortedByDate.Value);
        Assert.False(vm.WindowTabs.IsSortedByName.Value);
        Assert.Equal((int)SortFilesBy.Date, Settings.Sorting.SortPreference);
        Assert.True(Settings.Sorting.Ascending);
    }

    [AvaloniaFact]
    public async Task CloseAsync_LeavesTheDefaultFileOrderASortSet()
    {
        Settings.Sorting.SortPreference = (int)SortFilesBy.Name;
        Settings.Sorting.Ascending = true;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        await ViewModelOf(second).ActionRunner!.Run(Actions.SortFilesByLastWriteTime);
        await ViewModelOf(second).ActionRunner!.Run(Actions.SortFilesDescending);
        // The first window closes last, and a window stores no order of its own over the default
        await app.MainWindows.CloseAsync(second);

        Assert.Equal((int)SortFilesBy.LastWriteTime, Settings.Sorting.SortPreference);
        Assert.False(Settings.Sorting.Ascending);
        Assert.True(ViewModelOf(first).WindowTabs.IsSortedByLastWriteTime.Value);
    }

    [AvaloniaFact]
    public async Task CloseAsync_DisposesTheExifViewModelAMapClickMade()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        var vm = ViewModelOf(second);
        var exif = new ExifViewModel(vm.Translation.LanguageChanged);
        vm.Exif = exif;

        await app.MainWindows.CloseAsync(second);

        Assert.Null(vm.Exif);
        Assert.True(exif.Latitude.IsDisposed);
    }

    [AvaloniaFact]
    public async Task CloseAsync_ClosesThePopupsBeforeTheWindow()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        var target = new Border();
        // Headless has no popup windows, so the tip opens in an overlay layer, as in RotationContextMenuTests
        var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = target };
        typeof(VisualLayerManager)
            .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(layers, true);
        second.Content = layers;
        ToolTip.SetTip(target, "Close");
        ToolTip.SetIsOpen(target, true);
        Assert.True(ToolTip.GetIsOpen(target));
        bool? wasVisible = null;
        target.PropertyChanged += (_, e) =>
        {
            if (e.Property == ToolTip.IsOpenProperty)
            {
                wasVisible = second.IsVisible;
            }
        };

        await app.MainWindows.CloseAsync(second);

        Assert.True(wasVisible);
    }

    [AvaloniaFact]
    public async Task ShowImageInfoWindow_AfterAMapClick_StartsWithoutThatPhotosLocation()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var main = app.MainWindows.Open[0];
        var vm = ViewModelOf(main);
        var exif = new ExifViewModel(vm.Translation.LanguageChanged);
        exif.UpdateGpsValues(Location());
        vm.Exif = exif;

        main.MainWindowInitializer.ShowImageInfoWindow(vm);

        // Before the view has read the shown file
        Assert.Same(exif, vm.Exif);
        Assert.All(new[] { exif.Latitude, exif.Longitude, exif.GoogleLink, exif.BingLink },
            box => Assert.Equal(string.Empty, box.Value));
    }

    [AvaloniaFact]
    public async Task ShowImageInfoWindow_AlreadyOpen_KeepsTheShownLocation()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var main = app.MainWindows.Open[0];
        await WaitUntilOpenedAsync(main);
        var vm = ViewModelOf(main);
        // In _folder, which DisposeAsync deletes
        var path = Path.Combine(_folder, "location.jpg");
        using (var image = new MagickImage(MagickColors.Gray, 8, 8))
        {
            image.SetProfile(Location());
            image.Write(path, MagickFormat.Jpeg);
        }

        vm.WindowTabs.ActiveTab.CurrentValue.Display(
            new ImageModel { FileInfo = new FileInfo(path), PixelWidth = 8, PixelHeight = 8 });
        main.MainWindowInitializer.ShowImageInfoWindow(vm);
        var exif = vm.Exif!;
        // The tool's own read, on a pool thread, which would overwrite a location set before it ends
        const string link = "https://www.google.com/maps/search/?api=1&query=55.5,12.25";
        await WaitUntilAsync(() => string.Equals(exif.GoogleLink.Value, link, StringComparison.Ordinal));

        main.MainWindowInitializer.ShowImageInfoWindow(vm);

        Assert.Same(exif, vm.Exif);
        Assert.Equal(link, exif.GoogleLink.Value);
    }

    // 55°30' N, 12°15' E
    private static ExifProfile Location()
    {
        var profile = new ExifProfile();
        profile.SetValue(ExifTag.GPSLatitude, [new Rational(55), new Rational(30), new Rational(0)]);
        profile.SetValue(ExifTag.GPSLatitudeRef, "N");
        profile.SetValue(ExifTag.GPSLongitude, [new Rational(12), new Rational(15), new Rational(0)]);
        profile.SetValue(ExifTag.GPSLongitudeRef, "E");
        return profile;
    }

    [AvaloniaFact]
    public async Task SideBySideAction_InOneMainWindow_LeavesTheOtherAlone()
    {
        Settings.ImageScaling.ShowImageSideBySide = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var firstVm = ViewModelOf(first);
        var secondVm = ViewModelOf(second);
        var savesBefore = _sharedFiles.Saves;
        var settingsSavesBefore = Volatile.Read(ref _settingsSaves);

        await firstVm.ActionRunner!.Run(Actions.SideBySide);
        Dispatcher.UIThread.RunJobs();

        Assert.True(firstVm.WindowSettings.IsSideBySide.Value);
        Assert.True(firstVm.WindowTabs.ActiveTab.CurrentValue.IsShowingPair.CurrentValue);
        Assert.False(secondVm.WindowSettings.IsSideBySide.Value);
        Assert.False(secondVm.WindowTabs.ActiveTab.CurrentValue.IsShowingPair.CurrentValue);
        Assert.False(Settings.ImageScaling.ShowImageSideBySide);

        await firstVm.ActionRunner.Run(Actions.SideBySide);
        Dispatcher.UIThread.RunJobs();

        Assert.False(firstVm.WindowSettings.IsSideBySide.Value);
        Assert.False(secondVm.WindowSettings.IsSideBySide.Value);
        Assert.Equal(savesBefore, _sharedFiles.Saves);
        Assert.Equal(settingsSavesBefore, Volatile.Read(ref _settingsSaves));
    }

    [AvaloniaFact]
    public async Task LoopingAction_InOneMainWindow_LeavesTheOtherAlone()
    {
        Settings.UIProperties.Looping = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var firstVm = ViewModelOf(first);
        var secondVm = ViewModelOf(second);
        firstVm.Translation.LoopingEnabled.Value = "on";
        firstVm.Translation.LoopingDisabled.Value = "off";
        var savesBefore = _sharedFiles.Saves;
        var settingsSavesBefore = Volatile.Read(ref _settingsSaves);

        await firstVm.ActionRunner!.Run(Actions.ToggleLooping);
        Dispatcher.UIThread.RunJobs();

        Assert.True(firstVm.WindowSettings.IsLooping.Value);
        Assert.Equal("on", firstVm.WindowSettings.LoopingText.Value);
        Assert.True(firstVm.WindowTabs.ActiveTab.CurrentValue.PairSettings().Looping);
        Assert.False(secondVm.WindowSettings.IsLooping.Value);
        Assert.Equal("off", secondVm.WindowSettings.LoopingText.Value);
        Assert.False(secondVm.WindowTabs.ActiveTab.CurrentValue.PairSettings().Looping);
        Assert.False(Settings.UIProperties.Looping);
        Assert.Equal(savesBefore, _sharedFiles.Saves);
        Assert.Equal(settingsSavesBefore, Volatile.Read(ref _settingsSaves));
    }

    [AvaloniaFact]
    public async Task NewWindowFromOneWithSideBySide_StartsWithIt_AndTheRecordIsUntouchedUntilClose()
    {
        Settings.ImageScaling.ShowImageSideBySide = false;
        Settings.UIProperties.Looping = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var firstVm = ViewModelOf(first);
        await firstVm.ActionRunner!.Run(Actions.SideBySide);
        await firstVm.ActionRunner.Run(Actions.ToggleLooping);

        var opened = await app.MainWindows.OpenNewAsync(first);
        var openedVm = ViewModelOf(opened);

        Assert.True(openedVm.WindowSettings.IsSideBySide.Value);
        Assert.True(openedVm.WindowSettings.IsLooping.Value);
        Assert.True(openedVm.WindowTabs.ActiveTab.CurrentValue.IsShowingPair.CurrentValue);
        Assert.False(Settings.ImageScaling.ShowImageSideBySide);
        Assert.False(Settings.UIProperties.Looping);

        await app.MainWindows.CloseAsync(opened);

        Assert.True(Settings.ImageScaling.ShowImageSideBySide);
        Assert.True(Settings.UIProperties.Looping);
    }

    [AvaloniaFact]
    public async Task CloseAsync_StoresSideBySideAndLooping()
    {
        Settings.ImageScaling.ShowImageSideBySide = false;
        Settings.UIProperties.Looping = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        await ViewModelOf(second).ActionRunner!.Run(Actions.SideBySide);
        await ViewModelOf(second).ActionRunner!.Run(Actions.ToggleLooping);
        var savesBeforeClose = _sharedFiles.Saves;

        await app.MainWindows.CloseAsync(second);

        Assert.True(Settings.ImageScaling.ShowImageSideBySide);
        Assert.True(Settings.UIProperties.Looping);
        Assert.Equal(savesBeforeClose + 1, _sharedFiles.Saves);
        Assert.False(ViewModelOf(first).WindowSettings.IsSideBySide.Value);
        Assert.False(ViewModelOf(first).WindowSettings.IsLooping.Value);
    }

    [AvaloniaFact]
    public async Task ZoomToFitAction_InOneMainWindow_LeavesTheOtherAlone()
    {
        Settings.ImageScaling.ZoomToFit = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var firstVm = ViewModelOf(first);
        var secondVm = ViewModelOf(second);
        var savesBefore = _sharedFiles.Saves;
        var settingsSavesBefore = Volatile.Read(ref _settingsSaves);

        await firstVm.ActionRunner!.Run(Actions.ZoomToFit);
        Dispatcher.UIThread.RunJobs();

        Assert.True(firstVm.WindowSettings.IsZoomedToFit.Value);
        Assert.False(secondVm.WindowSettings.IsZoomedToFit.Value);
        Assert.False(Settings.ImageScaling.ZoomToFit);

        await firstVm.ActionRunner.Run(Actions.ZoomToFit);
        Dispatcher.UIThread.RunJobs();

        Assert.False(firstVm.WindowSettings.IsZoomedToFit.Value);
        Assert.False(secondVm.WindowSettings.IsZoomedToFit.Value);
        Assert.Equal(savesBefore, _sharedFiles.Saves);
        Assert.Equal(settingsSavesBefore, Volatile.Read(ref _settingsSaves));
    }

    [AvaloniaFact]
    public async Task ScrollingAction_InOneMainWindow_LeavesTheOtherAlone()
    {
        Settings.Zoom.ScrollEnabled = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var firstVm = ViewModelOf(first);
        var secondVm = ViewModelOf(second);
        firstVm.Translation.ScrollEnabled.Value = "on";
        firstVm.Translation.ScrollDisabled.Value = "off";
        var savesBefore = _sharedFiles.Saves;
        var settingsSavesBefore = Volatile.Read(ref _settingsSaves);

        await firstVm.ActionRunner!.Run(Actions.ToggleScroll);
        Dispatcher.UIThread.RunJobs();

        Assert.True(firstVm.WindowSettings.IsScrollingEnabled.Value);
        Assert.Equal("on", firstVm.WindowSettings.ScrollingText.Value);
        Assert.False(secondVm.WindowSettings.IsScrollingEnabled.Value);
        Assert.Equal("off", secondVm.WindowSettings.ScrollingText.Value);
        Assert.False(Settings.Zoom.ScrollEnabled);
        Assert.Equal(savesBefore, _sharedFiles.Saves);
        Assert.Equal(settingsSavesBefore, Volatile.Read(ref _settingsSaves));
    }

    [AvaloniaFact]
    public async Task CloseAsync_StoresZoomToFitAndScrolling()
    {
        Settings.ImageScaling.ZoomToFit = false;
        Settings.Zoom.ScrollEnabled = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        await ViewModelOf(second).ActionRunner!.Run(Actions.ZoomToFit);
        await ViewModelOf(second).ActionRunner!.Run(Actions.ToggleScroll);
        Assert.False(Settings.ImageScaling.ZoomToFit);
        Assert.False(Settings.Zoom.ScrollEnabled);
        var savesBeforeClose = _sharedFiles.Saves;

        await app.MainWindows.CloseAsync(second);

        Assert.True(Settings.ImageScaling.ZoomToFit);
        Assert.True(Settings.Zoom.ScrollEnabled);
        Assert.Equal(savesBeforeClose + 1, _sharedFiles.Saves);
        Assert.False(ViewModelOf(first).WindowSettings.IsZoomedToFit.Value);
        Assert.False(ViewModelOf(first).WindowSettings.IsScrollingEnabled.Value);
    }

    private static void ShowEveryBarInTheRecord()
    {
        Settings.UIProperties.ShowInterface = true;
        Settings.UIProperties.ShowBottomNavBar = true;
        Settings.UIProperties.ShowHoverNavigationBar = true;
    }

    [AvaloniaFact]
    public async Task InterfaceActions_InOneMainWindow_LeaveTheOtherAlone()
    {
        ShowEveryBarInTheRecord();
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var firstVm = ViewModelOf(first);
        var secondVm = ViewModelOf(second);
        firstVm.Translation.HideBottomToolbar.Value = "hide bottom";
        firstVm.Translation.ShowBottomToolbar.Value = "show bottom";
        var savesBefore = _sharedFiles.Saves;
        var settingsSavesBefore = Volatile.Read(ref _settingsSaves);

        await firstVm.ActionRunner!.Run(Actions.ToggleBottomToolbar);
        await firstVm.ActionRunner.Run(Actions.ToggleHoverBar);
        await firstVm.ActionRunner.Run(Actions.ToggleInterface);
        Dispatcher.UIThread.RunJobs();

        Assert.False(firstVm.WindowSettings.ShowBottomBar.Value);
        Assert.False(firstVm.WindowSettings.ShowHoverBar.Value);
        Assert.False(firstVm.WindowSettings.ShowInterface.Value);
        Assert.False(firstVm.IsUIShown.Value);
        Assert.Equal("show bottom", firstVm.WindowSettings.BottomBarText.Value);
        Assert.True(secondVm.WindowSettings.ShowBottomBar.Value);
        Assert.True(secondVm.WindowSettings.ShowHoverBar.Value);
        Assert.True(secondVm.WindowSettings.ShowInterface.Value);
        Assert.True(secondVm.IsUIShown.Value);
        Assert.True(secondVm.IsBottomToolbarShown.Value);
        Assert.Equal("hide bottom", secondVm.WindowSettings.BottomBarText.Value);
        Assert.True(Settings.UIProperties.ShowInterface);
        Assert.True(Settings.UIProperties.ShowBottomNavBar);
        Assert.True(Settings.UIProperties.ShowHoverNavigationBar);
        Assert.Equal(savesBefore, _sharedFiles.Saves);
        Assert.Equal(settingsSavesBefore, Volatile.Read(ref _settingsSaves));
    }

    [AvaloniaFact]
    public async Task NewWindowFromOneWithTheInterfaceHidden_StartsHidden()
    {
        ShowEveryBarInTheRecord();
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var firstVm = ViewModelOf(first);
        await firstVm.ActionRunner!.Run(Actions.ToggleInterface);

        var opened = await app.MainWindows.OpenNewAsync(first);
        var openedVm = ViewModelOf(opened);

        Assert.False(openedVm.WindowSettings.ShowInterface.Value);
        Assert.False(openedVm.IsUIShown.Value);
        Assert.True(Settings.UIProperties.ShowInterface);
    }

    [AvaloniaFact]
    public async Task CloseAsync_StoresTheInterfaceSettings()
    {
        ShowEveryBarInTheRecord();
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        await ViewModelOf(second).ActionRunner!.Run(Actions.ToggleInterface);
        await ViewModelOf(second).ActionRunner!.Run(Actions.ToggleBottomToolbar);
        await ViewModelOf(second).ActionRunner!.Run(Actions.ToggleHoverBar);
        Assert.True(Settings.UIProperties.ShowInterface);
        Assert.True(Settings.UIProperties.ShowBottomNavBar);
        Assert.True(Settings.UIProperties.ShowHoverNavigationBar);
        var savesBeforeClose = _sharedFiles.Saves;

        await app.MainWindows.CloseAsync(second);

        Assert.False(Settings.UIProperties.ShowInterface);
        Assert.False(Settings.UIProperties.ShowBottomNavBar);
        Assert.False(Settings.UIProperties.ShowHoverNavigationBar);
        Assert.Equal(savesBeforeClose + 1, _sharedFiles.Saves);
        Assert.True(ViewModelOf(first).WindowSettings.ShowInterface.Value);
        Assert.True(ViewModelOf(first).IsUIShown.Value);
    }

    private static void WhiteUnconstrainedBackgroundInTheRecord()
    {
        Settings.UIProperties.BgColorChoice = (int)BackgroundType.White;
        Settings.UIProperties.IsConstrainBackgroundColorEnabled = false;
    }

    [AvaloniaFact]
    public async Task Background_CycledInOneWindow_LeavesTheOtherAlone()
    {
        WhiteUnconstrainedBackgroundInTheRecord();
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var firstVm = ViewModelOf(first);
        var secondVm = ViewModelOf(second);
        Dispatcher.UIThread.RunJobs();
        var secondBrush = secondVm.WindowSettings.ImageBackground.Value;

        await firstVm.ActionRunner!.Run(Actions.ChangeBackground);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((int)BackgroundType.LightGray, firstVm.WindowSettings.BackgroundChoice.Value);
        Assert.Equal(Color.FromRgb(200, 200, 200),
            Assert.IsType<SolidColorBrush>(firstVm.WindowSettings.ImageBackground.Value).Color);
        Assert.Equal((int)BackgroundType.White, secondVm.WindowSettings.BackgroundChoice.Value);
        Assert.Same(secondBrush, secondVm.WindowSettings.ImageBackground.Value);
        Assert.Equal(Colors.White, Assert.IsType<SolidColorBrush>(secondBrush).Color);

        // The cycle goes on from the window's own choice and wraps after the last one
        firstVm.WindowSettings.BackgroundChoice.Value = (int)BackgroundType.MaxValue;
        await firstVm.ActionRunner.Run(Actions.ChangeBackground);
        Assert.Equal((int)BackgroundType.Transparent, firstVm.WindowSettings.BackgroundChoice.Value);
    }

    [AvaloniaFact]
    public async Task Background_ANewWindow_PaintsItsSeededChoiceBeforeItShows()
    {
        WhiteUnconstrainedBackgroundInTheRecord();
        var app = CreateApp();
        // What each window's two brushes were as it showed
        var shownWith = new Dictionary<MainWindow, (object? Image, object? Constrained)>();
        _provider.OnCreated = window =>
        {
            var vm = ViewModelOf(window);
            window.Opened += (_, _) => shownWith[window] =
                (vm.WindowSettings.ImageBackground.Value, vm.WindowSettings.ConstrainedImageBackground.Value);
        };
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        // The first window shows once App Start's posted work has run
        Dispatcher.UIThread.RunJobs();
        var firstVm = ViewModelOf(first);
        firstVm.WindowSettings.BackgroundChoice.Value = (int)BackgroundType.DarkGray;
        firstVm.WindowSettings.IsConstrainingBackgroundColor.Value = true;

        var opened = await app.MainWindows.OpenNewAsync(first);

        Assert.Equal(Colors.White, Assert.IsType<SolidColorBrush>(shownWith[first].Image).Color);
        Assert.Equal(Colors.Transparent, Assert.IsType<SolidColorBrush>(shownWith[opened].Image).Color);
        Assert.Equal(Color.FromRgb(48, 48, 48), Assert.IsType<SolidColorBrush>(shownWith[opened].Constrained).Color);
    }

    [AvaloniaFact]
    public async Task ConstrainBackground_ToggledInOneWindow_ChangesOnlyItsBrushes()
    {
        WhiteUnconstrainedBackgroundInTheRecord();
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        var firstVm = ViewModelOf(first);
        var secondVm = ViewModelOf(second);
        Dispatcher.UIThread.RunJobs();
        var secondBrush = secondVm.WindowSettings.ImageBackground.Value;
        var secondConstrained = secondVm.WindowSettings.ConstrainedImageBackground.Value;

        await firstVm.ActionRunner!.Run(Actions.ToggleConstrainBackgroundColor);
        Dispatcher.UIThread.RunJobs();

        Assert.True(firstVm.WindowSettings.IsConstrainingBackgroundColor.Value);
        Assert.Equal(Colors.Transparent,
            Assert.IsType<SolidColorBrush>(firstVm.WindowSettings.ImageBackground.Value).Color);
        Assert.Equal(Colors.White,
            Assert.IsType<SolidColorBrush>(firstVm.WindowSettings.ConstrainedImageBackground.Value).Color);
        Assert.False(secondVm.WindowSettings.IsConstrainingBackgroundColor.Value);
        Assert.Same(secondBrush, secondVm.WindowSettings.ImageBackground.Value);
        Assert.Same(secondConstrained, secondVm.WindowSettings.ConstrainedImageBackground.Value);
        Assert.False(Settings.UIProperties.IsConstrainBackgroundColorEnabled);
    }

    [AvaloniaFact]
    public async Task Background_Change_WritesNothingToTheRecord_AndSavesNothing()
    {
        WhiteUnconstrainedBackgroundInTheRecord();
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var firstVm = ViewModelOf(app.MainWindows.Open[0]);
        var savesBefore = _sharedFiles.Saves;
        var settingsSavesBefore = Volatile.Read(ref _settingsSaves);
        var settingsFile = CurrentSettingsPath;
        if (File.Exists(settingsFile))
        {
            File.Delete(settingsFile);
        }

        await firstVm.ActionRunner!.Run(Actions.ChangeBackground);
        await firstVm.ActionRunner.Run(Actions.ToggleConstrainBackgroundColor);
        new ThemeService(_core.MainWindows).SetBackground((int)BackgroundType.NearBlack);
        Dispatcher.UIThread.RunJobs();
        await Task.Yield();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((int)BackgroundType.NearBlack, firstVm.WindowSettings.BackgroundChoice.Value);
        Assert.True(firstVm.WindowSettings.IsConstrainingBackgroundColor.Value);
        Assert.Equal((int)BackgroundType.White, Settings.UIProperties.BgColorChoice);
        Assert.False(Settings.UIProperties.IsConstrainBackgroundColorEnabled);
        Assert.Equal(savesBefore, _sharedFiles.Saves);
        Assert.Equal(settingsSavesBefore, Volatile.Read(ref _settingsSaves));
        Assert.False(File.Exists(settingsFile));
    }

    [AvaloniaFact]
    public async Task CloseAsync_StoresTheBackgroundChoiceAndConstrain()
    {
        WhiteUnconstrainedBackgroundInTheRecord();
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        await ViewModelOf(second).ActionRunner!.Run(Actions.ChangeBackground);
        await ViewModelOf(second).ActionRunner!.Run(Actions.ToggleConstrainBackgroundColor);
        Assert.Equal((int)BackgroundType.White, Settings.UIProperties.BgColorChoice);
        Assert.False(Settings.UIProperties.IsConstrainBackgroundColorEnabled);
        var savesBeforeClose = _sharedFiles.Saves;

        await app.MainWindows.CloseAsync(second);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((int)BackgroundType.LightGray, Settings.UIProperties.BgColorChoice);
        Assert.True(Settings.UIProperties.IsConstrainBackgroundColorEnabled);
        Assert.Equal(savesBeforeClose + 1, _sharedFiles.Saves);
        Assert.Equal((int)BackgroundType.White, ViewModelOf(first).WindowSettings.BackgroundChoice.Value);
        Assert.False(ViewModelOf(first).WindowSettings.IsConstrainingBackgroundColor.Value);
    }

    [AvaloniaFact]
    public async Task TopMost_ChangedInOneMainWindow_OnlyThatWindowFollows()
    {
        Settings.WindowProperties.TopMost = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        Dispatcher.UIThread.RunJobs();
        Assert.False(first.Topmost);
        Assert.False(second.Topmost);

        ViewModelOf(first).WindowSettings.IsTopMost.Value = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(first.Topmost);
        Assert.False(second.Topmost);
        Assert.False(Settings.WindowProperties.TopMost);
    }

    [AvaloniaFact]
    public async Task TopMost_ANewWindowFromATopMostOne_StartsTopMost()
    {
        Settings.WindowProperties.TopMost = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        ViewModelOf(first).WindowSettings.IsTopMost.Value = true;

        var opened = await app.MainWindows.OpenNewAsync(first);
        Dispatcher.UIThread.RunJobs();

        Assert.True(opened.Topmost);
    }

    [AvaloniaFact]
    public async Task StartAsync_ComposesTheServicesBeforeTheFirstWindowOpens()
    {
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);

        Assert.NotNull(_core.Services);
        Assert.NotNull(_core.SharedNavigationService);
        // The first tab was created with them, before any source was opened
        var tab = ViewModelOf(app.MainWindows.Open[0]).WindowTabs.ActiveTab.CurrentValue;
        Assert.False(tab.IsInitialized);
        Assert.Same(_core.Services, tab.Services);
    }

    [AvaloniaFact]
    public async Task StartAsync_SetsTheImageBackgroundFromTheSettings()
    {
        Settings.UIProperties.BgColorChoice = (int)BackgroundType.White;
        Settings.UIProperties.IsConstrainBackgroundColorEnabled = false;
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);

        // The first window's own, found without the app's data context
        var settings = ViewModelOf(app.MainWindows.Open[0]).WindowSettings;
        Assert.Equal(Colors.White, Assert.IsType<SolidColorBrush>(settings.ImageBackground.Value).Color);
        Assert.Equal(Colors.Transparent,
            Assert.IsType<SolidColorBrush>(settings.ConstrainedImageBackground.Value).Color);
        Assert.Equal((int)BackgroundType.White, settings.BackgroundChoice.Value);
    }

    [AvaloniaFact]
    public async Task StartAsync_WithTheBackgroundConstrained_SetsTheConstrainedImageBackgroundFromTheSettings()
    {
        Settings.UIProperties.BgColorChoice = (int)BackgroundType.White;
        Settings.UIProperties.IsConstrainBackgroundColorEnabled = true;
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, []);

        var settings = ViewModelOf(app.MainWindows.Open[0]).WindowSettings;
        Assert.Equal(Colors.Transparent, Assert.IsType<SolidColorBrush>(settings.ImageBackground.Value).Color);
        Assert.Equal(Colors.White,
            Assert.IsType<SolidColorBrush>(settings.ConstrainedImageBackground.Value).Color);
    }

    [AvaloniaFact]
    public async Task OpenNewAsync_AfterAppStart_KeepsFileHistoryAddedSinceAppStart()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var path = Path.Combine(_folder, "seen.jpg");
        FileHistoryManager.Add(path);

        await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);

        Assert.Contains(FileHistoryManager.AllEntries, entry => entry.Path == path);
    }

    [AvaloniaFact]
    public async Task CloseAsync_MainWindowThatIsNotTheLast_KeepsTempFilesUntilAppShutdown()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        var tempFile = TempFileManager.GetNewTempFilePath("download.jpg");
        await File.WriteAllTextAsync(tempFile, "image");

        await app.MainWindows.CloseAsync(second);
        var keptAfterClose = File.Exists(tempFile);
        await app.ShutdownAsync();

        Assert.True(keptAfterClose);
        Assert.False(File.Exists(tempFile));
    }

    [AvaloniaFact]
    public async Task OpenNewAsyncAndOpenForMovedTabAsync_GiveTheWindowTheBarsOfTheFirstMainWindow()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = ViewModelOf(app.MainWindows.Open[0]);

        var opened = ViewModelOf(await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]));
        var tab = first.WindowTabs.CreateTab();
        first.WindowTabs.MoveOut(tab);
        var moved = ViewModelOf(await app.MainWindows.OpenForMovedTabAsync(tab, new PixelPoint(40, 40), 800, 600));

        Assert.Equal(SizeDefaults.MainTitlebarHeight, first.TitlebarHeight.Value);
        Assert.Equal(SizeDefaults.BottombarHeight, first.BottombarHeight.Value);
        foreach (var vm in new[] { opened, moved })
        {
            Assert.Equal(first.TitlebarHeight.Value, vm.TitlebarHeight.Value);
            Assert.Equal(first.BottombarHeight.Value, vm.BottombarHeight.Value);
            Assert.True(vm.IsUIShown.Value);
        }
    }

    [AvaloniaFact]
    public async Task OpenForMovedTabAsync_TabMovedOutOfAMainWindow_OpensWithOnlyThatTab()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = ViewModelOf(app.MainWindows.Open[0]);
        var tab = first.WindowTabs.CreateTab();

        first.WindowTabs.MoveOut(tab);
        var moved = ViewModelOf(await app.MainWindows.OpenForMovedTabAsync(tab, new PixelPoint(40, 40), 800, 600));

        Assert.Equal([tab], moved.WindowTabs.Tabs.CurrentValue);
        Assert.Same(tab, moved.WindowTabs.ActiveTab.CurrentValue);
        Assert.Same(moved, tab.ParentWindowContext);
        Assert.DoesNotContain(tab, first.WindowTabs.Tabs.CurrentValue);
    }

    [AvaloniaFact]
    public async Task OpenForMovedTabAsync_TabWithALoadedDockedGallery_ShowsItsItemsInTheNewWindow()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var a = await WriteImageAsync("a.jpg");
        var b = await WriteImageAsync("b.jpg");
        // The gallery view loads its XAML only when the application has the core, as it does in PicView
        Application.Current!.DataContext = _core;
        try
        {
            var tab = ViewModelOf(first).WindowTabs.CreateTab();
            await SourceOpener.OpenAsync(first, _core, a, tab: tab);
            await tab.Gallery.Switcher.DockAt(GalleryDockPosition.Bottom);
            await WaitUntilAsync(() => tab.Gallery.LoadingState is GalleryLoadingState.Loaded);

            ViewModelOf(first).WindowTabs.MoveOut(tab);
            var moved = await app.MainWindows.OpenForMovedTabAsync(tab, new PixelPoint(40, 40), 800, 600);
            // A headless window has no content of its own, so it is given what its tab strip would show
            moved.Content = ViewOf(moved);
            var gallery = Assert.IsType<NavigableView>(ViewOf(moved)).GalleryView;
            await WaitUntilAsync(() => gallery.IsLoaded);
            await tab.GalleryCoordinator!.Idle;
            Dispatcher.UIThread.RunJobs();
            moved.UpdateLayout();

            Assert.True(gallery.IsVisible);
            Assert.Equal(GalleryDefaults.GetDockedGalleryHeight(Settings.Gallery.DockedGalleryItemSize),
                gallery.Height);
            var viewer = gallery.FindControl<NavigateAbleItemsViewer>("GalleryItemsControl")!;
            Assert.Equal([a, b], viewer.Items.Cast<GalleryItemViewModel>().Select(static item => item.FileLocation));
            Assert.Equal(2, Assert.IsType<VirtualizingGallery>(viewer.ItemsPanelRoot).RealizedItems.Count);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task ShowAboutWindow_FromTwoMainWindows_OpensOneAboutWindow()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);

        first.MainWindowInitializer.ShowAboutWindow();
        second.MainWindowInitializer.ShowAboutWindow();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Equal(1, _provider.AboutWindowsCreated);
    }

    [AvaloniaFact]
    public async Task ShowEffectsWindow_FromTwoMainWindows_OpensAnEffectsWindowForEach()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);

        await first.MainWindowInitializer.ShowEffectsWindow();
        await second.MainWindowInitializer.ShowEffectsWindow();

        Assert.Equal(2, _provider.EffectsWindows.Count);
    }

    [AvaloniaFact]
    public async Task CloseAsync_MainWindow_ClosesItsEffectsAndKeepsTheOtherOpen()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        await first.MainWindowInitializer.ShowEffectsWindow();
        await second.MainWindowInitializer.ShowEffectsWindow();
        Assert.Equal(2, _provider.EffectsWindows.Count);
        var firstEffects = _provider.EffectsWindows[0];
        var secondEffects = _provider.EffectsWindows[1];

        await app.MainWindows.CloseAsync(first);

        Assert.False(firstEffects.IsVisible);
        Assert.True(secondEffects.IsVisible);
    }

    [AvaloniaFact]
    public async Task CloseAsync_LastMainWindowWithEffectsOpen_ClosesEffectsAndRunsAppShutdown()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var main = app.MainWindows.Open[0];
        await main.MainWindowInitializer.ShowEffectsWindow();
        var effects = Assert.Single(_provider.EffectsWindows);

        await app.MainWindows.CloseAsync(main);

        Assert.False(effects.IsVisible);
        Assert.Equal(1, _exits);
    }

    [AvaloniaFact]
    public async Task CloseAsync_MainWindow_ClosesItsToolWindows()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        second.MainWindowInitializer.ShowImageInfoWindow(second.ViewModel!);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        var imageInfo = Assert.Single(_provider.ImageInfoWindows);
        var closed = false;
        imageInfo.Closed += (_, _) => closed = true;

        await app.MainWindows.CloseAsync(second);

        Assert.True(closed);
    }

    [AvaloniaFact]
    public async Task ShowBatchResizeWindow_FromTwoMainWindows_OpensOneThatOutlivesTheFirst()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);

        await first.MainWindowInitializer.ShowBatchResizeWindow();
        await second.MainWindowInitializer.ShowBatchResizeWindow();
        await app.MainWindows.CloseAsync(first);

        var batchResize = Assert.Single(_provider.BatchResizeWindows);
        Assert.True(batchResize.IsVisible);
        Assert.NotNull(_core.BatchResize);
    }

    [AvaloniaFact]
    public async Task CloseAsync_LastMainWindowWithBatchResizeOpen_KeepsRunningUntilBatchResizeCloses()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var main = app.MainWindows.Open[0];
        main.MainWindowInitializer.ShowAboutWindow();
        await main.MainWindowInitializer.ShowBatchResizeWindow();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        var about = Assert.Single(_provider.AboutWindows);
        var aboutClosed = false;
        about.Closed += (_, _) => aboutClosed = true;

        await app.MainWindows.CloseAsync(main);
        var exitsWhileOpen = _exits;
        Assert.Single(_provider.BatchResizeWindows).Close();
        // App Shutdown saves files with asynchronous writes, so it can end after more than one dispatcher pass
        var waited = Stopwatch.StartNew();
        while (_exits == 0 && waited.Elapsed < WaitLimit)
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            if (_exits == 0)
            {
                await Task.Delay(10);
            }
        }

        Assert.True(aboutClosed);
        Assert.Equal(0, exitsWhileOpen);
        Assert.True(_exits == 1, $"App Shutdown ran {_exits} times within {WaitLimit.TotalSeconds}s; expected once");
        Assert.Null(_core.BatchResize);
    }

    [AvaloniaFact]
    public async Task CtrlTabAndCtrlShiftTab_InAMainWindow_SwitchTabsAndLeaveTheFocus()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var main = app.MainWindows.Open[0];
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        var tabs = ViewModelOf(main).WindowTabs;
        var first = tabs.ActiveTab.Value;
        var second = tabs.InsertTab(1);
        var keymap = Keymaps.Current;
        var focused = new Button { Focusable = true };
        var other = new Button { Focusable = true };
        main.Content = new StackPanel { Children = { focused, other } };
        Dispatcher.UIThread.RunJobs();
        focused.Focus();
        Assert.True(focused.IsFocused);
        try
        {
            Keymaps.Replace(Keymap.Empty
                .Assign(new Keybind(Key.Tab, KeyModifiers.Control), Actions.NextTab)
                .Assign(new Keybind(Key.Tab, KeyModifiers.Control | KeyModifiers.Shift), Actions.PrevTab));

            main.KeyPress(Key.Tab, RawInputModifiers.Control, PhysicalKey.Tab, null);
            Assert.Same(second, tabs.ActiveTab.Value);
            Assert.True(focused.IsFocused);
            main.KeyPress(Key.Tab, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Tab, null);
            Assert.Same(first, tabs.ActiveTab.Value);
            Assert.True(focused.IsFocused);

            // Tab alone still moves the focus
            main.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
            Assert.Same(first, tabs.ActiveTab.Value);
            Assert.True(other.IsFocused);
        }
        finally
        {
            Keymaps.Replace(keymap);
        }
    }

    [AvaloniaFact]
    public async Task CloseAsync_TheActiveMainWindow_MakesAnOpenOneActive()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        await ActivateAsync(first);
        await ActivateAsync(second);
        Assert.Same(ViewModelOf(second), _core.MainWindows.ActiveWindow.Value);

        await app.MainWindows.CloseAsync(second);

        Assert.Same(ViewModelOf(first), _core.MainWindows.ActiveWindow.Value);
    }

    // In a headless test OnActivated returns before BecomeActive, as the app has no desktop lifetime, so the test calls
    // what the activation runs
    [AvaloniaFact]
    public async Task Activated_AWindowThatIsClosingOrClosed_DoesNotBecomeTheActiveMainWindow()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        await ActivateAsync(second);
        await ActivateAsync(first);
        bool? becameActiveWhileClosing = null;
        MainWindowViewModel? activeWhileClosing = null;
        second.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.IsVisibleProperty && !second.IsVisible && becameActiveWhileClosing is null)
            {
                becameActiveWhileClosing = second.BecomeActive(_core.MainWindows);
                activeWhileClosing = _core.MainWindows.ActiveWindow.Value;
            }
        };

        await app.MainWindows.CloseAsync(second);
        var becameActiveOnceClosed = second.BecomeActive(_core.MainWindows);

        Assert.False(becameActiveWhileClosing);
        Assert.Same(ViewModelOf(first), activeWhileClosing);
        Assert.False(becameActiveOnceClosed);
        Assert.Same(ViewModelOf(first), _core.MainWindows.ActiveWindow.Value);
    }

    [AvaloniaFact]
    public async Task CloseAsync_TheLastMainWindowWithBatchResizeOpen_LeavesNoActiveWindow()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var main = app.MainWindows.Open[0];
        await main.MainWindowInitializer.ShowBatchResizeWindow();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Assert.Same(ViewModelOf(main), _core.MainWindows.ActiveWindow.Value);

        await app.MainWindows.CloseAsync(main);

        Assert.Null(_core.MainWindows.ActiveWindow.Value);
        Assert.Single(_provider.BatchResizeWindows).Close();
    }

    [AvaloniaFact]
    public async Task ShutdownAsync_WithBatchResizeOpen_ClosesIt()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        await app.MainWindows.Open[0].MainWindowInitializer.ShowBatchResizeWindow();
        var closed = false;
        Assert.Single(_provider.BatchResizeWindows).Closed += (_, _) => closed = true;

        await app.ShutdownAsync();

        Assert.True(closed);
        Assert.Equal(1, _exits);
    }

    [AvaloniaFact]
    public async Task ShutdownAsync_ClosesEveryMainWindowAndRemembersTheMostRecentlyActiveOne()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        var firstFile = Path.Combine(_folder, "first.jpg");
        ViewModelOf(first).WindowTabs.ActiveTab.CurrentValue.Display(new ImageModel { FileInfo = new FileInfo(firstFile) });
        ViewModelOf(second).WindowTabs.ActiveTab.CurrentValue
            .Display(new ImageModel { FileInfo = new FileInfo(Path.Combine(_folder, "second.jpg")) });
        first.Activate();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        await app.ShutdownAsync();

        Assert.Empty(app.MainWindows.Open);
        Assert.Equal(firstFile, FileHistoryManager.LastFile);
        Assert.Equal(1, _sharedFiles.Saves);
        Assert.Equal(1, _exits);
    }

    [AvaloniaFact]
    public async Task CloseAsync_NotTheLastMainWindow_StoresItsWindowSettings()
    {
        Settings.WindowProperties.AutoFit = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        second.WindowModeSwitcher.SetAutoFit(true);
        var recordBeforeClose = Settings.WindowProperties.AutoFit;
        var savesBeforeClose = _sharedFiles.Saves;

        await app.MainWindows.CloseAsync(second);

        Assert.False(recordBeforeClose);
        Assert.True(Settings.WindowProperties.AutoFit);
        Assert.Equal(savesBeforeClose + 1, _sharedFiles.Saves);
    }

    [AvaloniaFact]
    public async Task CloseAsync_TheLastToCloseWins()
    {
        Settings.WindowProperties.AutoFit = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        second.WindowModeSwitcher.SetAutoFit(false);
        first.WindowModeSwitcher.SetAutoFit(true);

        await app.MainWindows.CloseAsync(first);
        await app.MainWindows.CloseAsync(second);

        Assert.False(Settings.WindowProperties.AutoFit);
    }

    [AvaloniaFact]
    public async Task ShutdownAsync_SeveralMainWindows_StoresTheMostRecentlyActiveOne()
    {
        Settings.WindowProperties.AutoFit = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        first.WindowModeSwitcher.SetAutoFit(true);
        var second = await app.MainWindows.OpenNewAsync(first);
        second.WindowModeSwitcher.SetAutoFit(false);
        await ActivateAsync(first);

        await app.ShutdownAsync();

        Assert.True(Settings.WindowProperties.AutoFit);
    }

    [AvaloniaFact]
    public async Task ShutdownAsync_SeveralMainWindows_StoresTheMostRecentlyActiveOnesNineSettings()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        // Every one of the nine differs between the two windows
        SetTheNine(ViewModelOf(first).WindowSettings, on: true, (int)BackgroundType.DarkGray);
        SetTheNine(ViewModelOf(second).WindowSettings, on: false, (int)BackgroundType.White);
        await ActivateAsync(second);
        await ActivateAsync(first);

        await app.ShutdownAsync();

        Assert.True(Settings.ImageScaling.ShowImageSideBySide);
        Assert.True(Settings.UIProperties.Looping);
        Assert.True(Settings.ImageScaling.ZoomToFit);
        Assert.True(Settings.Zoom.ScrollEnabled);
        Assert.True(Settings.UIProperties.ShowInterface);
        Assert.True(Settings.UIProperties.ShowBottomNavBar);
        Assert.True(Settings.UIProperties.ShowHoverNavigationBar);
        Assert.Equal((int)BackgroundType.DarkGray, Settings.UIProperties.BgColorChoice);
        Assert.True(Settings.UIProperties.IsConstrainBackgroundColorEnabled);
        return;

        static void SetTheNine(WindowSettings settings, bool on, int background)
        {
            settings.IsSideBySide.Value = on;
            settings.IsLooping.Value = on;
            settings.IsZoomedToFit.Value = on;
            settings.IsScrollingEnabled.Value = on;
            settings.ShowInterface.Value = on;
            settings.ShowBottomBar.Value = on;
            settings.ShowHoverBar.Value = on;
            settings.BackgroundChoice.Value = background;
            settings.IsConstrainingBackgroundColor.Value = on;
        }
    }

    [AvaloniaFact]
    public async Task ModeChange_WithoutAClose_LeavesTheRecordAlone()
    {
        var maximizedBefore = Settings.WindowProperties.Maximized;
        var autoFitBefore = Settings.WindowProperties.AutoFit;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];

        window.WindowModeSwitcher.ToggleMaximized();
        window.WindowModeSwitcher.SetAutoFit(!autoFitBefore);
        var remembered = ViewModelOf(window).WindowModeState.CurrentValue.Remembered;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new RememberedWindowMode(false, !maximizedBefore, !autoFitBefore), remembered);
        Assert.Equal(maximizedBefore, Settings.WindowProperties.Maximized);
        Assert.Equal(autoFitBefore, Settings.WindowProperties.AutoFit);
    }

    [AvaloniaFact]
    public async Task CloseAsync_MaximizedWindow_StoresItsModeAndKeepsTheLastNormalBounds()
    {
        Settings.WindowProperties.AutoFit = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(first);
        Dispatcher.UIThread.RunJobs();
        second.Position = new PixelPoint(123, 45);

        second.WindowModeSwitcher.ToggleMaximized();
        // Where a maximized window sits, at the origin of its work area
        second.Position = new PixelPoint(0, 0);
        await app.MainWindows.CloseAsync(second);

        Assert.True(Settings.WindowProperties.Maximized);
        Assert.Equal(123, Settings.WindowProperties.Left);
        Assert.Equal(45, Settings.WindowProperties.Top);
        Assert.NotEqual(-32000, Settings.WindowProperties.Left);
    }

    [AvaloniaFact]
    public async Task ShutdownAsync_StartsNoNewPicView()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);

        await app.ShutdownAsync();

        Assert.Equal(["exit"], _steps);
    }

    [AvaloniaFact]
    public async Task RestartAsync_RunsAppShutdownBeforeStartingANewPicView()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        var firstFile = Path.Combine(_folder, "first.jpg");
        ViewModelOf(first).WindowTabs.ActiveTab.CurrentValue.Display(new ImageModel { FileInfo = new FileInfo(firstFile) });
        first.Activate();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        var tempFile = TempFileManager.GetNewTempFilePath("download.jpg");
        await File.WriteAllTextAsync(tempFile, "image");
        var savesBeforeStart = 0;
        var tempFileKept = true;

        await app.RestartAsync(() =>
        {
            savesBeforeStart = _sharedFiles.Saves;
            tempFileKept = File.Exists(tempFile);
            _steps.Add("before start");
            return Task.CompletedTask;
        });

        Assert.Empty(app.MainWindows.Open);
        Assert.Equal(firstFile, FileHistoryManager.LastFile);
        Assert.Equal(1, savesBeforeStart);
        Assert.False(tempFileKept);
        Assert.Equal(["before start", "start new PicView", "exit"], _steps);
    }

    [AvaloniaFact]
    public async Task RestartAsync_WhileASettingIsBeingSaved_WaitsForThatSave()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        _heldSave = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _core.AppSettings.Activate().IsShowingFullPathInTitleBar.Value ^= true;
        var reset = false;

        var restarting = app.RestartAsync(() => { reset = true; return Task.CompletedTask; });
        await Task.Delay(EarlyEndWait);
        Assert.Equal(1, _sharedFiles.Saves);
        Assert.False(reset);
        _heldSave.SetResult(true);
        await restarting.WaitAsync(WaitLimit);

        Assert.True(reset);
    }

    [AvaloniaFact]
    public async Task RestartAsync_ASettingChangesAsTheSaveEnds_WaitsForThatSaveToo()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _heldSave = first;
        var settings = _core.AppSettings.Activate();
        settings.IsShowingFullPathInTitleBar.Value ^= true;
        var reset = false;

        var restarting = app.RestartAsync(() => { reset = true; return Task.CompletedTask; });
        await Task.Delay(EarlyEndWait);
        Assert.False(reset);
        first.SetResult(true);
        // Without yielding the UI thread, so App Shutdown has not gone on when the next save starts
        Assert.True(SpinWait.SpinUntil(() => _core.SettingsSave.Saving.IsCompleted, WaitLimit));
        var second = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _heldSave = second;
        settings.IsShowingFullPathInTitleBar.Value ^= true;
        await Task.Delay(EarlyEndWait);
        Assert.False(reset);
        second.SetResult(true);
        await restarting.WaitAsync(WaitLimit);

        Assert.True(reset);
    }

    [AvaloniaFact]
    public async Task RestartAsync_AfterAppShutdownBegan_StartsNoNewPicView()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);

        await app.ShutdownAsync();
        await app.RestartAsync();

        Assert.Equal(["exit"], _steps);
    }

    [AvaloniaFact]
    public async Task OpenLaunchFileAsync_AfterAppStart_OpensInTheMostRecentlyActiveMainWindow()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.SameWindow;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        first.Activate();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        var firstView = ViewOf(first);
        var secondView = ViewOf(second);
        // A file that loads, so the window it opens in shows its viewer
        var launched = await WriteImageAsync("launched.jpg");

        await app.OpenLaunchFileAsync(launched);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.NotSame(firstView, ViewOf(first));
        Assert.Same(secondView, ViewOf(second));
    }

    [AvaloniaFact]
    public async Task OpenLaunchFileAsync_AfterAppStartWithSameWindowOff_OpensInANewMainWindowOfThisPicView()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.NewWindow;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var firstView = ViewOf(first);
        var launched = await WriteImageAsync("launched.jpg");

        await app.OpenLaunchFileAsync(launched);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Equal(2, app.MainWindows.Open.Count);
        Assert.Same(firstView, ViewOf(first));
        Assert.Equal(launched, ShownFileOf(app.MainWindows.Open[1]));
        Assert.Empty(_steps);
    }

    [AvaloniaFact]
    public async Task OpenHandOverAsync_SameWindowOffWithASource_OpensItInANewMainWindow()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.NewWindow;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var firstView = ViewOf(first);
        var handedOver = await WriteImageAsync("handed over.jpg");
        // The first window may still be coming to the front, which would then be the later activation
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        await app.OpenHandOverAsync(handedOver);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Equal(2, app.MainWindows.Open.Count);
        var opened = app.MainWindows.Open[1];
        Assert.True(opened.IsVisible);
        Assert.Same(opened, app.MainWindows.MostRecentlyActive);
        Assert.Equal(handedOver, ShownFileOf(opened));
        Assert.Same(firstView, ViewOf(first));
        Assert.Empty(_steps);
    }

    [AvaloniaFact]
    public async Task OpenHandOverAsync_SameWindowOffWithASourceThatCannotBeOpened_LeavesTheNewMainWindowNotLoading()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.NewWindow;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);

        await app.OpenHandOverAsync(Path.Combine(_folder, "missing.jpg"));
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Equal(2, app.MainWindows.Open.Count);
        var tab = ViewModelOf(app.MainWindows.Open[1]).WindowTabs.ActiveTab.CurrentValue;
        Assert.NotEqual(TitlePhase.Loading, tab.Titles.Phase);
    }

    [AvaloniaFact]
    public async Task OpenHandOverAsync_SameWindowOffWithoutASource_OpensANewMainWindowWithAFreshTab()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.NewWindow;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        Dispatcher.UIThread.RunJobs();
        var first = app.MainWindows.Open[0];
        first.Position = new PixelPoint(123, 45);

        await app.OpenHandOverAsync(null);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Equal(2, app.MainWindows.Open.Count);
        var opened = app.MainWindows.Open[1];
        Assert.True(opened.IsVisible);
        Assert.IsType<StartUpMenu>(ViewOf(opened));
        Assert.False(ViewModelOf(opened).WindowTabs.ActiveTab.CurrentValue.IsInitialized);
        // On top of the Active Main Window, as a new window opens on its opener
        Assert.Equal(first.Position, opened.Position);
    }

    [AvaloniaFact]
    public async Task OpenHandOverAsync_SameWindowOnWithASource_OpensItInTheActiveMainWindow()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.SameWindow;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        first.Activate();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        var secondView = ViewOf(second);
        var handedOver = await WriteImageAsync("handed over.jpg");

        await app.OpenHandOverAsync(handedOver);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Equal(2, app.MainWindows.Open.Count);
        Assert.Equal(handedOver, ShownFileOf(first));
        Assert.Same(secondView, ViewOf(second));
    }

    [AvaloniaFact]
    public async Task HandOver_NewTab_OpensInNewTabOfActiveWindow()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.NewTab;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        first.Activate();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        var tabs = ViewModelOf(first).WindowTabs;
        var browsing = tabs.ActiveTab.CurrentValue;
        var viewed = await WriteImageAsync("viewed.jpg");
        await SourceOpener.OpenAsync(first, _core, viewed);
        var handedOver = await WriteImageAsync("handed over.jpg");

        await app.OpenHandOverAsync(handedOver);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Equal(2, app.MainWindows.Open.Count);
        Assert.Equal(2, tabs.Tabs.Value.Count);
        var opened = tabs.ActiveTab.CurrentValue;
        Assert.NotSame(browsing, opened);
        Assert.Same(opened, tabs.Tabs.Value[^1]);
        Assert.Equal(handedOver, opened.Model?.FileInfo?.FullName);
        Assert.Equal(viewed, browsing.Model?.FileInfo?.FullName);
        Assert.Single(ViewModelOf(second).WindowTabs.Tabs.Value);
    }

    [AvaloniaFact]
    public async Task HandOver_NewTab_FreshActiveTab_OpensInIt()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.NewTab;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        await WaitUntilOpenedAsync(first);
        var tabs = ViewModelOf(first).WindowTabs;
        var fresh = tabs.ActiveTab.CurrentValue;
        var handedOver = await WriteImageAsync("handed over.jpg");

        await app.OpenHandOverAsync(handedOver);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Same(first, Assert.Single(app.MainWindows.Open));
        Assert.Same(fresh, Assert.Single(tabs.Tabs.Value));
        Assert.Equal(handedOver, ShownFileOf(first));
    }

    // The other files of a drop of several; the first opens before them as the mode says
    [AvaloniaFact]
    public async Task Drop_OtherFilesUnderNewTab_OpenInBackgroundTabs()
    {
        const OpeningMode mode = OpeningMode.NewTab;
        Settings.UIProperties.OpeningMode = mode;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var tabs = ViewModelOf(window).WindowTabs;
        var active = tabs.ActiveTab.CurrentValue;
        var a = await WriteImageAsync("a.jpg");
        var b = await WriteImageAsync("b.jpg");
        var items = new[]
        {
            await window.StorageProvider.TryGetFileFromPathAsync(new Uri(a)),
            await window.StorageProvider.TryGetFileFromPathAsync(new Uri(b))
        };

        await DragAndDropManager.HandleAdditionalFiles(items!, window, _core, mode);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(window, Assert.Single(app.MainWindows.Open));
        Assert.Equal(3, tabs.Tabs.Value.Count);
        Assert.Same(active, tabs.ActiveTab.CurrentValue);
        Assert.Equal(a, tabs.Tabs.Value[1].Model?.FileInfo?.FullName);
        Assert.Equal(b, tabs.Tabs.Value[2].Model?.FileInfo?.FullName);
    }

    [AvaloniaTheory]
    [InlineData(OpeningMode.NewWindow)]
    [InlineData(OpeningMode.SameWindow)]
    public async Task Drop_OtherFilesUnderNewWindowOrSameWindow_OpenInNewMainWindows(OpeningMode mode)
    {
        Settings.UIProperties.OpeningMode = mode;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var a = await WriteImageAsync("a.jpg");
        var items = new[] { await window.StorageProvider.TryGetFileFromPathAsync(new Uri(a)) };

        await DragAndDropManager.HandleAdditionalFiles(items!, window, _core, mode);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Equal(2, app.MainWindows.Open.Count);
        Assert.Single(ViewModelOf(window).WindowTabs.Tabs.Value);
        Assert.Equal(a, ShownFileOf(app.MainWindows.Open[1]));
    }

    [AvaloniaFact]
    public async Task OpenHandOverAsync_SameWindowOnWithoutASource_BringsTheActiveMainWindowToTheFrontAndOpensNothing()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.SameWindow;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        await WaitUntilOpenedAsync(first);
        var firstView = ViewOf(first);
        // The window's own activation on opening has passed; the headless platform keeps no window in front of
        // another, so being activated again is what can be seen
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Dispatcher.UIThread.RunJobs();
        var activations = 0;
        first.Activated += (_, _) => activations++;

        await app.OpenHandOverAsync(null);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Equal(1, activations);
        Assert.Same(first, Assert.Single(app.MainWindows.Open));
        Assert.Same(firstView, ViewOf(first));
        Assert.Empty(_steps);
    }

    // Wayland lets PicView come to the front from behind another program only with the token the desktop gave to the
    // PicView that the other program started
    [AvaloniaTheory]
    [InlineData(OpeningMode.SameWindow, true)]
    [InlineData(OpeningMode.SameWindow, false)]
    [InlineData(OpeningMode.NewTab, true)]
    public async Task ReceiveHandOver_WithAnActivationToken_BringsTheActiveMainWindowToTheFrontWithIt(OpeningMode mode,
        bool withSource)
    {
        Settings.UIProperties.OpeningMode = mode;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        await WaitUntilOpenedAsync(first);
        var handedOver = withSource ? await WriteImageAsync("handed over.jpg") : null;
        var platform = new ActivatingPlatform();
        var previous = Application.Current!.DataContext;
        Application.Current.DataContext = new CoreViewModel(platform, _ => new ImageModel());
        try
        {
            Assert.True(app.ReceiveHandOver(handedOver, "token"));
            await WaitUntilAsync(() => platform.Activated.Count > 0 && ShownFileOf(first) == handedOver);
        }
        finally
        {
            Application.Current.DataContext = previous;
        }

        Assert.Equal([(first, "token")], platform.Activated);
    }

    private sealed class ActivatingPlatform : TestTabServices.OrdinalPlatform, IWindowActivator
    {
        public List<(Window Window, string? Token)> Activated { get; } = [];

        public void Activate(Window window, string? token) => Activated.Add((window, token));
    }

    // That it comes back in the Window Mode it had is the switcher's rule, tested with it; the headless platform
    // reports a maximized window back as Normal
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OpenHandOverAsync_SameWindowOnWithTheActiveMainWindowMinimized_ShowsItAgain(bool withSource)
    {
        Settings.UIProperties.OpeningMode = OpeningMode.SameWindow;
        _provider.EntersNativeStates = true;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        await WaitUntilOpenedAsync(first);
        var vm = ViewModelOf(first);
        first.WindowState = WindowState.Minimized;
        await WaitUntilAsync(() => vm.WindowModeState.CurrentValue.Mode is WindowMode.Minimized);
        var modeWhenMinimized = vm.WindowModeState.CurrentValue.Mode;
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Dispatcher.UIThread.RunJobs();
        var activations = 0;
        first.Activated += (_, _) => activations++;
        var handedOver = withSource ? await WriteImageAsync("handed over.jpg") : null;

        await app.OpenHandOverAsync(handedOver);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Equal(WindowMode.Minimized, modeWhenMinimized);
        Assert.Equal(WindowMode.Normal, vm.WindowModeState.CurrentValue.Mode);
        Assert.Equal(WindowState.Normal, first.WindowState);
        Assert.Equal(1, activations);
        Assert.Same(first, Assert.Single(app.MainWindows.Open));
        Assert.Equal(handedOver, ShownFileOf(first));
    }

    [AvaloniaFact]
    public async Task OpenHandOverAsync_SameWindowOffWithTheActiveMainWindowMinimized_OpensAVisibleWindowWhereTheLastOneWas()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.NewWindow;
        Settings.WindowProperties.AutoFit = false;
        // Where the window was last in Normal mode, which it opens at
        Settings.WindowProperties.Left = 123;
        Settings.WindowProperties.Top = 45;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        await WaitUntilOpenedAsync(first);
        var openedAt = first.Position;
        first.WindowState = WindowState.Minimized;
        await WaitUntilAsync(() => ViewModelOf(first).WindowModeState.CurrentValue.Mode is WindowMode.Minimized);
        // Where Windows says a minimized window is
        first.Position = new PixelPoint(-32000, -32000);

        await app.OpenHandOverAsync(null);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Equal(2, app.MainWindows.Open.Count);
        var opened = app.MainWindows.Open[1];
        Assert.True(opened.IsVisible);
        Assert.Equal(WindowMode.Normal, ViewModelOf(opened).WindowModeState.CurrentValue.Mode);
        Assert.NotEqual(WindowState.Minimized, opened.WindowState);
        Assert.Equal(new PixelPoint(123, 45), openedAt);
        Assert.Equal(new PixelPoint(123, 45), opened.Position);
        // The opener is left as the user had it
        Assert.Equal(WindowMode.Minimized, ViewModelOf(first).WindowModeState.CurrentValue.Mode);
    }

    [AvaloniaFact]
    public async Task OpenNewAsync_WithASourceFromAPoolThread_OpensItOnTheUiThread()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var dropped = await WriteImageAsync("dropped.jpg");

        // As the further files of a drop are opened
        var opening = Task.Run(() => app.MainWindows.OpenNewAsync(first, dropped),
            TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => opening.IsCompleted);

        var opened = await opening;
        Assert.Equal(2, app.MainWindows.Open.Count);
        Assert.True(opened.IsVisible);
        Assert.Equal(dropped, ShownFileOf(opened));
    }

    [AvaloniaFact]
    public async Task StartAsync_StartedAsItsOwnProcess_OpensTheSourceAfterThatArgument()
    {
        Settings.WindowProperties.AutoFit = false;
        _provider.GivesBars = true;
        var a = WritePng("a.png");
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, ["PicView", SingleProcess.OwnProcessArgument, a]);

        await WaitUntilAsync(() => ShownFileOf(app.MainWindows.Open[0]) == a);
    }

    [AvaloniaFact]
    public async Task StartAsync_StartedAsItsOwnProcessWithoutASource_ShowsTheStartUpMenu()
    {
        var app = CreateApp();

        await app.StartAsync(settingsExists: true, ["PicView", SingleProcess.OwnProcessArgument]);
        Dispatcher.UIThread.RunJobs();

        Assert.IsType<StartUpMenu>(ViewOf(app.MainWindows.Open[0]));
    }

    [AvaloniaFact]
    public async Task ShutdownAsync_AHandOverTakenAndNotOpenedYet_StartsANewPicViewWithItBeforeExiting()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var handedOver = Path.Combine(_folder, "a.jpg");

        // Taken, and App Shutdown begins before the UI thread gets to it
        Assert.True(app.ReceiveHandOver(handedOver));
        Assert.True(app.ReceiveHandOver(null));
        await app.ShutdownAsync();
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(app.MainWindows.Open);
        Assert.Equal(
            ["start new PicView with " + handedOver, "start new PicView without a Source", "exit"], _steps);
    }

    [AvaloniaFact]
    public async Task ShutdownAsync_AHandOverHeldForAnAppStartThatNeverTookIt_StartsANewPicViewWithIt()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS(), MacOSTakesNoHandOvers);
        var pipe = "PicViewTests-" + Guid.NewGuid().ToString("N");
        var listener = new HandOverListener(pipe);
        Assert.True(listener.TryStart());
        var app = CreateApp(listener);
        var handedOver = Path.Combine(_folder, "a.jpg");
        Assert.True(await HandOverSender.TrySendAsync(pipe, handedOver, TimeSpan.FromSeconds(2), WaitLimit));
        // Held once the PicView that sent it has confirmed, a moment after it was answered
        await WaitUntilAsync(() => listener.Held == 1);

        // App Shutdown without App Start having opened a Main Window, as when the first one closes before it opens
        await app.ShutdownAsync();

        Assert.Equal(["start new PicView with " + handedOver, "exit"], _steps);
    }

    [AvaloniaFact]
    public async Task OpenHandOverAsync_SameWindowOnWithOnlyBatchResizeOpen_OpensItInANewMainWindow()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.SameWindow;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var main = app.MainWindows.Open[0];
        await main.MainWindowInitializer.ShowBatchResizeWindow();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        await app.MainWindows.CloseAsync(main);
        var handedOver = await WriteImageAsync("handed over.jpg");

        await app.OpenHandOverAsync(handedOver);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Equal(handedOver, ShownFileOf(Assert.Single(app.MainWindows.Open)));
        Assert.Equal(0, _exits);
    }

    [AvaloniaFact]
    public async Task ReceiveHandOver_WhilePicViewRuns_TakesItAndOpensItOnTheUiThread()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.NewWindow;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var handedOver = await WriteImageAsync("handed over.jpg");

        // From a pool thread, as the listener calls it
        var taken = await Task.Run(() => app.ReceiveHandOver(handedOver), TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => app.MainWindows.Open.Count == 2 && ShownFileOf(app.MainWindows.Open[1]) == handedOver);

        Assert.True(taken);
        Assert.Equal(handedOver, ShownFileOf(app.MainWindows.Open[1]));
    }

    [AvaloniaFact]
    public async Task ReceiveHandOver_AfterAppShutdownBegan_RefusesIt()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        await app.ShutdownAsync();

        var taken = app.ReceiveHandOver(Path.Combine(_folder, "a.jpg"));
        Dispatcher.UIThread.RunJobs();

        Assert.False(taken);
        Assert.Empty(app.MainWindows.Open);
        Assert.Equal(["exit"], _steps);
    }

    [AvaloniaFact]
    public async Task OpenHandOverAsync_TakenJustBeforeAppShutdownBegan_StartsANewPicViewWithIt()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var handedOver = Path.Combine(_folder, "a.jpg");
        await app.ShutdownAsync();

        await app.OpenHandOverAsync(handedOver);

        Assert.Empty(app.MainWindows.Open);
        Assert.Equal(["exit", "start new PicView with " + handedOver], _steps);
    }

    [AvaloniaFact]
    public async Task StartAsync_WithAListener_OpensWhatAnotherPicViewHandsOver()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS(), MacOSTakesNoHandOvers);
        Settings.UIProperties.OpeningMode = OpeningMode.NewWindow;
        var pipe = "PicViewTests-" + Guid.NewGuid().ToString("N");
        var listener = new HandOverListener(pipe);
        Assert.True(listener.TryStart());
        var app = CreateApp(listener);
        var early = await WriteImageAsync("early.jpg");
        var later = await WriteImageAsync("later.jpg");
        // Handed over while App Start has not opened the first Main Window yet
        var earlyTaken = await HandOverSender.TrySendAsync(pipe, early, TimeSpan.FromSeconds(2), WaitLimit);

        await app.StartAsync(settingsExists: true, []);
        await WaitUntilAsync(() => app.MainWindows.Open.Count == 2 && ShownFileOf(app.MainWindows.Open[1]) == early);
        var laterTaken = await HandOverSender.TrySendAsync(pipe, later, TimeSpan.FromSeconds(2), WaitLimit);
        await WaitUntilAsync(() => app.MainWindows.Open.Count == 3 && ShownFileOf(app.MainWindows.Open[2]) == later);

        Assert.True(earlyTaken);
        Assert.True(laterTaken);
        Assert.Equal(3, app.MainWindows.Open.Count);
        Assert.Equal(early, ShownFileOf(app.MainWindows.Open[1]));
        Assert.Equal(later, ShownFileOf(app.MainWindows.Open[2]));
    }

    [AvaloniaFact]
    public async Task RestartAsync_WithAListener_TakesNoHandOverFromThePicViewItStarts()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS(), MacOSTakesNoHandOvers);
        var pipe = "PicViewTests-" + Guid.NewGuid().ToString("N");
        var listener = new HandOverListener(pipe);
        Assert.True(listener.TryStart());
        var app = CreateApp(listener);
        await app.StartAsync(settingsExists: true, []);
        bool? listeningBeforeTheNewPicViewStarted = null;

        await app.RestartAsync(() =>
        {
            listeningBeforeTheNewPicViewStarted = listener.IsListening;
            return Task.CompletedTask;
        });
        var taken = await HandOverSender.TrySendAsync(pipe, null, TimeSpan.Zero, WaitLimit);

        Assert.False(listeningBeforeTheNewPicViewStarted);
        Assert.False(taken);
        Assert.Equal(["start new PicView", "exit"], _steps);
    }

    [AvaloniaFact]
    public async Task SourceOpenerOpenAsync_IntoMainWindowThatIsNotActive_OpensInThatMainWindow()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        await ActivateAsync(first);
        var firstView = ViewOf(first);
        var secondView = ViewOf(second);
        // A file that loads, so the window it opens in shows its viewer
        var opened = await WriteImageAsync("opened.jpg");

        await SourceOpener.OpenAsync(second, _core, opened);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Same(firstView, ViewOf(first));
        Assert.NotSame(secondView, ViewOf(second));
    }

    [AvaloniaFact]
    public async Task SourceOpenerOpenAsync_AtStartupIntoMainWindowThatIsNotActive_LeavesTheActiveOneAlone()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        await ActivateAsync(first);
        var firstView = ViewOf(first);

        await SourceOpener.OpenAsync(second, _core, Path.Combine(_folder, "missing.jpg"), new OpenOptions(IsStartup: true));
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Same(firstView, ViewOf(first));
    }

    [AvaloniaFact]
    public async Task FileSearchDialog_FilePickedInMainWindowThatIsNotActive_LoadsInThatMainWindow()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var first = app.MainWindows.Open[0];
        var second = await app.MainWindows.OpenNewAsync(app.MainWindows.Open[0]);
        var path = Path.Combine(_folder, "found.jpg");
        await File.WriteAllTextAsync(path, "image");
        // The dialog is only shown while browsing
        OpenActiveTab(first);
        OpenActiveTab(second);
        // The dialog reads the core from the app, as it does in PicView
        Application.Current!.DataContext = _core;
        try
        {
            var dialog = new FileSearchDialog();
            second.Content = dialog;
            await ActivateAsync(first);

            await dialog.LoadSelectedFileAsync(path, CancellationToken.None);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Assert.Null(ViewModelOf(first).WindowTabs.ActiveTab.CurrentValue.Model.FileInfo);
            Assert.Equal(path, ViewModelOf(second).WindowTabs.ActiveTab.CurrentValue.Model.FileInfo?.FullName);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task FileSearchDialog_FilePickedWhileShowingSingleImage_LoadsIt()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var path = Path.Combine(_folder, "found.jpg");
        await File.WriteAllTextAsync(path, "image");
        OpenActiveTab(window);
        var tab = ViewModelOf(window).WindowTabs.ActiveTab.CurrentValue;
        // Showing a single image, such as a clipboard image or a URL, drops the iterator
        tab.DisposeImageIterator();
        Application.Current!.DataContext = _core;
        try
        {
            var dialog = new FileSearchDialog();
            window.Content = dialog;

            await dialog.LoadSelectedFileAsync(path, CancellationToken.None);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

            Assert.NotNull(tab.ImageIterator);
            Assert.Equal(path, tab.Model.FileInfo?.FullName);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task FileHistoryPrev_AfterAClipboardImage_ShowsTheFile_AndFileHistoryNextTheSameImageAgain()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var file = Path.Combine(_folder, "viewed.png");
        await File.WriteAllBytesAsync(file, [0x89, 0x50, 0x4E, 0x47], TestContext.Current.CancellationToken);
        Application.Current!.DataContext = _core;
        try
        {
            await SourceOpener.OpenAsync(window, _core, file);
            var bitmap = new WriteableBitmap(new PixelSize(4, 4), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            UpdateImage.SetSingleImage(vm, bitmap, SingleImageType.Clipboard, "Clipboard image");
            var pasted = tab.Model;

            await vm.ActionRunner!.Run(Actions.FileHistoryPrev);
            var shownAfterBack = tab.Model.FileInfo?.FullName;
            await vm.ActionRunner.Run(Actions.FileHistoryNext);

            Assert.Equal(file, shownAfterBack);
            Assert.Same(pasted, tab.Model);
            Assert.Equal(SingleImageType.Clipboard, tab.SingleImageType);
            Assert.Equal(2, tab.ViewHistory.Count);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task PasteText_SvgMarkup_ShowsItAsATempFileSingleImageTitledSvgImage()
    {
        TranslationManager.LoadLanguage("en");
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var service = new ClipboardPasteService(clipboard: null, window, _core);
        const string svg = "<svg xmlns='http://www.w3.org/2000/svg' width='40' height='20'>" +
                           "<rect x='5' y='5' width='10' height='10' fill='red'/></svg>";
        Application.Current!.DataContext = _core;
        try
        {
            var pasted = await service.PasteTextAsync(svg, vm);

            Assert.True(pasted);
            Assert.Equal(SingleImageType.TempFile, tab.SingleImageType);
            Assert.IsType<SvgDrawing>(tab.Model.Image);
            Assert.Equal(40u, tab.Model.PixelWidth);
            Assert.Null(tab.Model.FileInfo);
            Assert.Equal("SVG image", TranslationManager.Translation.SvgImage);
            Assert.Equal("SVG image", tab.Titles.TabTitle);
            Assert.Contains("SVG image", tab.Titles.WindowTitle);
            Assert.Null(tab.ImageIterator);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task PasteText_SvgMarkupWithXmlDeclarationAndWhitespace_ShowsIt()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var service = new ClipboardPasteService(clipboard: null, window, _core);
        const string svg = """

                             <?xml version='1.0' encoding='UTF-8'?>
                           <!-- copied -->
                           <svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24'><circle cx='12' cy='12' r='6'/></svg>

                           """;
        Application.Current!.DataContext = _core;
        try
        {
            Assert.True(await service.PasteTextAsync(svg, vm));
            Assert.Equal(SingleImageType.TempFile, tab.SingleImageType);
            Assert.IsType<SvgDrawing>(tab.Model.Image);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task PasteText_SvgMarkupAfterAFile_StopsTheTaskbarProgress()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var file = Path.Combine(_folder, "viewed.png");
        using (var image = new MagickImage(MagickColors.Red, 4, 3))
        {
            await image.WriteAsync(file, MagickFormat.Png, TestContext.Current.CancellationToken);
        }

        var service = new ClipboardPasteService(clipboard: null, window, _core);
        var wasEnabled = Settings.UIProperties.IsTaskbarProgressEnabled;
        Settings.UIProperties.IsTaskbarProgressEnabled = true;
        Application.Current!.DataContext = _core;
        try
        {
            await SourceOpener.OpenAsync(window, _core, file);
            UpdateImage.SetTaskbarProgress(vm, tab);
            var shownForTheFile = _platform.IsTaskbarProgressShown;

            await service.PasteTextAsync(
                "<svg xmlns='http://www.w3.org/2000/svg' width='40' height='20'><rect width='10' height='10'/></svg>",
                vm);
            Dispatcher.UIThread.RunJobs();

            Assert.True(shownForTheFile);
            Assert.Equal(SingleImageType.TempFile, tab.SingleImageType);
            Assert.False(_platform.IsTaskbarProgressShown);
        }
        finally
        {
            Application.Current.DataContext = null;
            Settings.UIProperties.IsTaskbarProgressEnabled = wasEnabled;
        }
    }

    [AvaloniaFact]
    public async Task SetTaskbarProgress_SingleImageInABackgroundTab_LeavesTheProgressAlone()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var vm = ViewModelOf(app.MainWindows.Open[0]);
        var background = vm.WindowTabs.ActiveTab.CurrentValue;
        vm.WindowTabs.SelectTab(vm.WindowTabs.CreateTab());
        background.DisplaySingleImage(new ImageModel { Image = new object() }, SingleImageType.Clipboard, "Pasted");
        var wasEnabled = Settings.UIProperties.IsTaskbarProgressEnabled;
        Settings.UIProperties.IsTaskbarProgressEnabled = true;
        try
        {
            Dispatcher.UIThread.RunJobs();
            var before = _platform.IsTaskbarProgressShown;

            UpdateImage.SetTaskbarProgress(vm, background);

            Assert.Equal(before, _platform.IsTaskbarProgressShown);
        }
        finally
        {
            Settings.UIProperties.IsTaskbarProgressEnabled = wasEnabled;
        }
    }

    [AvaloniaFact]
    public async Task PasteText_SvgMarkup_CanBeCopiedAsAxaml()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var service = new ClipboardPasteService(clipboard: null, window, _core);
        var copy = new ClipboardCopyService(window.Clipboard);
        Application.Current!.DataContext = _core;
        try
        {
            await service.PasteTextAsync(
                "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24'><rect width='10' height='10' fill='red'/></svg>",
                vm);

            var path = ClipboardCopyService.SvgPathOf(tab);
            var copied = await copy.CopyAxamlAsync(path);

            Assert.NotNull(path);
            Assert.Null(tab.Model.FileInfo);
            Assert.True(copied);
            Assert.StartsWith("<DrawingImage Viewbox=\"0 0 24 24\">", await window.Clipboard!.TryGetTextAsync());
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task SvgPathOf_FileAndNoImage_ReturnsTheFileAndNull()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var tab = ViewModelOf(app.MainWindows.Open[0]).WindowTabs.ActiveTab.CurrentValue;
        var file = new FileInfo(Path.Combine(_folder, "icon.svg"));

        var withoutImage = ClipboardCopyService.SvgPathOf(tab);
        tab.Display(new ImageModel { FileInfo = file, SvgSourcePath = "ignored.svg" });

        Assert.Null(withoutImage);
        Assert.Null(ClipboardCopyService.SvgPathOf(null));
        Assert.Equal(file.FullName, ClipboardCopyService.SvgPathOf(tab));
    }

    [AvaloniaTheory]
    [InlineData(Actions.CopySvg, "<svg xmlns=")]
    [InlineData(Actions.CopyAxaml, "<DrawingImage ")]
    public async Task PasteText_SvgMarkup_TheCopyActionCopiesItsSource(string action, string expectedStart)
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var service = new ClipboardPasteService(clipboard: null, window, _core);
        window.SetClipboardCopyService(_platform);
        Application.Current!.DataContext = _core;
        try
        {
            await service.PasteTextAsync(
                "  <?xml version='1.0'?><svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24'><rect width='10' height='10' fill='red'/></svg>",
                vm);
            await window.Clipboard!.SetTextAsync("before");

            await vm.ActionRunner!.Run(action);

            Assert.Equal(ImageType.Svg, tab.ImageType.Value);
            Assert.StartsWith(expectedStart, await window.Clipboard.TryGetTextAsync());
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task PasteText_SvgMarkupDeclaringUtf16_ShowsIt()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var service = new ClipboardPasteService(clipboard: null, window, _core);
        // The text of an SVG file saved as UTF-16: the clipboard holds the decoded text, declaration included
        const string svg = "<?xml version='1.0' encoding='UTF-16' standalone='no'?>" +
                           "<svg xmlns='http://www.w3.org/2000/svg' width='40' height='20'>" +
                           "<rect x='5' y='5' width='10' height='10' fill='red'/></svg>";
        Application.Current!.DataContext = _core;
        try
        {
            Assert.True(await service.PasteTextAsync(svg, vm));
            Assert.IsType<SvgDrawing>(tab.Model.Image);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task TempFileSingleImage_ShowAsyncWithATab_ShowsInThatTabEvenWhenAnotherIsActive()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var vm = ViewModelOf(app.MainWindows.Open[0]);
        var started = vm.WindowTabs.ActiveTab.CurrentValue;
        var other = vm.WindowTabs.CreateTab();
        vm.WindowTabs.SelectTab(other);
        var path = TempFileManager.GetNewTempFilePath("tab.svg");
        await File.WriteAllTextAsync(path,
            "<svg xmlns='http://www.w3.org/2000/svg' width='40' height='20'><rect width='10' height='10'/></svg>",
            TestContext.Current.CancellationToken);
        Application.Current!.DataContext = _core;
        try
        {
            Assert.NotSame(started, vm.WindowTabs.ActiveTab.CurrentValue);

            Assert.True(await TempFileSingleImage.ShowAsync(vm, new FileInfo(path), "Pasted", started));

            Assert.Equal(SingleImageType.TempFile, started.SingleImageType);
            Assert.IsType<SvgDrawing>(started.Model.Image);
            Assert.Equal(SingleImageType.None, other.SingleImageType);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaTheory]
    [InlineData("<div><svg")]
    [InlineData("<div><svg width='10' height='10'></div>")]
    [InlineData("<svg></svg>")]
    public async Task PasteText_MarkupThatCannotBeDrawn_DoesNotShowASingleImage(string text)
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var service = new ClipboardPasteService(clipboard: null, window, _core);
        Application.Current!.DataContext = _core;
        try
        {
            var pasted = await service.PasteTextAsync(text, vm);

            Assert.False(pasted);
            Assert.Equal(SingleImageType.None, tab.SingleImageType);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task Paste_NewTab_NothingToPaste_ClosesCreatedTab()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.NewTab;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tabs = vm.WindowTabs;
        var browsing = tabs.ActiveTab.CurrentValue;
        var viewed = await WriteImageAsync("viewed.jpg");
        var service = new ClipboardPasteService(window.Clipboard, window, _core);
        Application.Current!.DataContext = _core;
        try
        {
            await SourceOpener.OpenAsync(window, _core, viewed);
            await window.Clipboard!.ClearAsync();

            var pasted = await service.PasteAsync(vm);
            Dispatcher.UIThread.RunJobs();

            Assert.False(pasted);
            Assert.Same(browsing, Assert.Single(tabs.Tabs.Value));
            Assert.Same(browsing, tabs.ActiveTab.CurrentValue);
            Assert.Equal(viewed, browsing.Model?.FileInfo?.FullName);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task Paste_NewTab_InvalidBase64_ClosesCreatedTab()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.NewTab;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tabs = vm.WindowTabs;
        var browsing = tabs.ActiveTab.CurrentValue;
        var viewed = await WriteImageAsync("viewed.jpg");
        var service = new ClipboardPasteService(window.Clipboard, window, _core);
        Application.Current!.DataContext = _core;
        try
        {
            await SourceOpener.OpenAsync(window, _core, viewed);
            // Base64, but of bytes that are no image
            await window.Clipboard!.SetTextAsync("data:image/png;base64,AAAAAAAAAAAAAAAA");

            var pasted = await service.PasteAsync(vm);
            Dispatcher.UIThread.RunJobs();

            Assert.False(pasted);
            Assert.Same(browsing, Assert.Single(tabs.Tabs.Value));
            Assert.Same(browsing, tabs.ActiveTab.CurrentValue);
            Assert.Equal(viewed, browsing.Model?.FileInfo?.FullName);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task PasteText_InvalidBase64_ReturnsFalseAndShowsNothing()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var service = new ClipboardPasteService(clipboard: null, window, _core);
        Application.Current!.DataContext = _core;
        try
        {
            var pasted = await service.PasteTextAsync("data:image/png;base64,AAAAAAAAAAAAAAAA", vm);

            Assert.False(pasted);
            Assert.Equal(SingleImageType.None, tab.SingleImageType);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task Paste_SeveralFilesUnderNewTab_FirstStaysActive_OthersInTabs()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.NewTab;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tabs = vm.WindowTabs;
        var first = tabs.ActiveTab.CurrentValue;
        var a = await WriteImageAsync("a.jpg");
        var b = await WriteImageAsync("b.jpg");
        var c = await WriteImageAsync("c.jpg");
        var service = new ClipboardPasteService(window.Clipboard, window, _core);

        var pasted = await service.PasteFilesAsync([a, b, c], vm);
        await WaitUntilAsync(() => tabs.Tabs.Value.Count == 3 &&
                                   tabs.Tabs.Value.All(static tab => tab.Model?.FileInfo is not null));

        Assert.True(pasted);
        Assert.Same(first, tabs.ActiveTab.CurrentValue);
        Assert.Same(first, tabs.Tabs.Value[0]);
        Assert.Equal([a, b, c], tabs.Tabs.Value.Select(static tab => tab.Model?.FileInfo?.FullName));
    }

    // Pasting several files under New Window or Same Window opens each further file in a Main Window of its own
    [AvaloniaTheory]
    [InlineData(OpeningMode.NewWindow)]
    [InlineData(OpeningMode.SameWindow)]
    public async Task Paste_SeveralFilesUnderNewWindowOrSameWindow_OpensOthersInNewMainWindows(OpeningMode mode)
    {
        Settings.UIProperties.OpeningMode = mode;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tabs = vm.WindowTabs;
        var first = tabs.ActiveTab.CurrentValue;
        var a = await WriteImageAsync("a.jpg");
        var b = await WriteImageAsync("b.jpg");
        var c = await WriteImageAsync("c.jpg");
        var service = new ClipboardPasteService(window.Clipboard, window, _core);

        var pasted = await service.PasteFilesAsync([a, b, c], vm);
        await WaitUntilAsync(() => app.MainWindows.Open.Count == 3 &&
                                   app.MainWindows.Open.Skip(1).All(w => ShownFileOf(w) is not null));

        Assert.True(pasted);
        Assert.Same(first, Assert.Single(tabs.Tabs.Value));
        Assert.Equal(a, first.Model?.FileInfo?.FullName);
        Assert.Equal([b, c], app.MainWindows.Open.Skip(1).Select(ShownFileOf));
    }

    [AvaloniaFact]
    public async Task Paste_NewTab_File_OpensInNewActiveTab()
    {
        Settings.UIProperties.OpeningMode = OpeningMode.NewTab;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tabs = vm.WindowTabs;
        var browsing = tabs.ActiveTab.CurrentValue;
        var viewed = await WriteImageAsync("viewed.jpg");
        var copied = await WriteImageAsync("copied.jpg");
        var service = new ClipboardPasteService(window.Clipboard, window, _core);
        Application.Current!.DataContext = _core;
        try
        {
            await SourceOpener.OpenAsync(window, _core, viewed);
            var file = await window.StorageProvider.TryGetFileFromPathAsync(new Uri(copied));
            Assert.NotNull(file);
            await window.Clipboard!.SetFileAsync(file);

            var pasted = await service.PasteAsync(vm);
            Dispatcher.UIThread.RunJobs();

            Assert.True(pasted);
            Assert.Equal(2, tabs.Tabs.Value.Count);
            var opened = tabs.ActiveTab.CurrentValue;
            Assert.NotSame(browsing, opened);
            Assert.Same(opened, tabs.Tabs.Value[^1]);
            Assert.Equal(copied, opened.Model?.FileInfo?.FullName);
            Assert.Equal(viewed, browsing.Model?.FileInfo?.FullName);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task FileHistoryPrevAndNext_AtTheEndsOfTheViewHistory_DoNotOpenTheLastFile()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var file = Path.Combine(_folder, "viewed.png");
        var lastFile = Path.Combine(_folder, "last.png");
        await File.WriteAllBytesAsync(file, [0x89, 0x50, 0x4E, 0x47], TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(lastFile, [0x89, 0x50, 0x4E, 0x47], TestContext.Current.CancellationToken);
        Application.Current!.DataContext = _core;
        try
        {
            await SourceOpener.OpenAsync(window, _core, file);
            FileHistoryManager.LastFile = lastFile;

            // The only entry is both the oldest and the newest
            await vm.ActionRunner!.Run(Actions.FileHistoryPrev);
            await vm.ActionRunner.Run(Actions.FileHistoryNext);

            Assert.Equal(file, tab.Model.FileInfo?.FullName);
            Assert.Equal(1, tab.ViewHistory.Count);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task FileHistoryPrev_AfterCloseImage_ShowsTheClosedImageAgain()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var file = Path.Combine(_folder, "closed.png");
        await File.WriteAllBytesAsync(file, [0x89, 0x50, 0x4E, 0x47], TestContext.Current.CancellationToken);
        Application.Current!.DataContext = _core;
        try
        {
            await SourceOpener.OpenAsync(window, _core, file);
            await tab.CloseImageAsync();
            Assert.Null(tab.Model.FileInfo);

            await vm.ActionRunner!.Run(Actions.FileHistoryPrev);

            Assert.Equal(file, tab.Model.FileInfo?.FullName);
            Assert.Equal(1, tab.ViewHistory.Count);
            Assert.Equal(0, tab.ViewHistory.Cursor);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task FileHistoryPrev_AfterTwoDownloads_ShowsTheFirstAgainWithItsUrl()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        const string firstUrl = "https://example.com/first.png";
        const string secondUrl = "https://example.com/second.png";
        // A download sets its URL before it shows the image
        tab.SourceURL = firstUrl;
        UpdateImage.SetSingleImage(vm, NewBitmap(), SingleImageType.Url, firstUrl);
        var first = tab.Model;
        tab.SourceURL = secondUrl;
        UpdateImage.SetSingleImage(vm, NewBitmap(), SingleImageType.Url, secondUrl);

        await vm.ActionRunner!.Run(Actions.FileHistoryPrev);
        // The Fit that start-up queued runs now, since nothing here lets the dispatcher idle before the window closes
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Same(first, tab.Model);
        Assert.Equal(firstUrl, tab.SourceURL);
        Assert.Equal(0, tab.ViewHistory.Cursor);
        Assert.Equal(2, tab.ViewHistory.Count);
    }

    [AvaloniaFact]
    public async Task FileHistoryPrev_WhenTheUserSwitchesTabsMidStep_ShowsNothingInTheOtherTab()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var first = Path.Combine(_folder, "first.png");
        var second = Path.Combine(_folder, "second.png");
        await File.WriteAllBytesAsync(first, [0x89, 0x50, 0x4E, 0x47], TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(second, [0x89, 0x50, 0x4E, 0x47], TestContext.Current.CancellationToken);
        var tabA = vm.WindowTabs.ActiveTab.CurrentValue;
        tabA.Display(new ImageModel { FileInfo = new FileInfo(first) });
        tabA.Display(new ImageModel { FileInfo = new FileInfo(second) });
        var tabB = vm.WindowTabs.CreateTab();
        vm.WindowTabs.SelectTab(tabA);
        Application.Current!.DataContext = _core;
        try
        {
            ValueTask stepping;
            // BeginStep waits for this lock on its pool thread, after the step has taken tab A and before it can show
            var gate = LockOf(tabA);
            gate.Enter();
            try
            {
                stepping = vm.ActionRunner!.Run(Actions.FileHistoryPrev);
                Assert.False(stepping.IsCompleted);
                vm.WindowTabs.SelectTab(tabB);
            }
            finally
            {
                gate.Exit();
            }

            await stepping;

            Assert.Null(tabB.Model.FileInfo);
            Assert.Equal(0, tabB.ViewHistory.Count);
            Assert.Equal(second, tabA.Model.FileInfo?.FullName);
            Assert.Equal(1, tabA.ViewHistory.Cursor);
            // The dropped step ended, so the next one counts from the cursor again
            Assert.Equal(first, tabA.ViewHistory.BeginStep(forwards: false)?.Target.Path);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task FileHistoryPrevAndNext_BetweenPagesOfTheShownTiff_TurnThePageWithoutOpeningTheFile()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var tiff = Path.Combine(_folder, "pages.tif");
        await File.WriteAllBytesAsync(tiff, [0x49, 0x49, 0x2A, 0x00], TestContext.Current.CancellationToken);
        Application.Current!.DataContext = _core;
        try
        {
            await SourceOpener.OpenAsync(window, _core, tiff);
            var model = tab.Model;
            tab.ShowPage(1);
            tab.ShowPage(2);
            // A load that begins after this one makes it stale, which tells whether a step opened the file
            var load = tab.BeginLoad();

            await vm.ActionRunner!.Run(Actions.FileHistoryPrev);
            var pageAfterBack = model.TiffNavigation!.CurrentPage;
            var imageAfterBack = model.Image;
            await vm.ActionRunner.Run(Actions.FileHistoryPrev);
            var pageAfterSecondBack = model.TiffNavigation.CurrentPage;
            await vm.ActionRunner.Run(Actions.FileHistoryNext);

            Assert.Equal(1, pageAfterBack);
            Assert.Same(model.TiffNavigation.Pages![1], imageAfterBack);
            Assert.Equal(0, pageAfterSecondBack);
            Assert.Equal(1, model.TiffNavigation.CurrentPage);
            Assert.Same(model, tab.Model);
            Assert.True(tab.IsLatestLoad(load));
            Assert.Equal(1, tab.ViewHistory.Cursor);
            Assert.Equal([0, 1, 2], tab.ViewHistory.Entries.Select(entry => entry.Page));
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task FileHistoryPrev_FromAnotherFileToATiffPage_OpensTheFileAtThatPage()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var tiff = Path.Combine(_folder, "pages.tif");
        var other = Path.Combine(_folder, "other.png");
        await File.WriteAllBytesAsync(tiff, [0x49, 0x49, 0x2A, 0x00], TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(other, [0x89, 0x50, 0x4E, 0x47], TestContext.Current.CancellationToken);
        Application.Current!.DataContext = _core;
        try
        {
            await SourceOpener.OpenAsync(window, _core, tiff);
            tab.ShowPage(1);
            await SourceOpener.OpenAsync(window, _core, other);
            // Opening a file from a page of a TIFF goes to that file, it doesn't turn the page
            Assert.Equal(other, tab.Model.FileInfo?.FullName);

            await vm.ActionRunner!.Run(Actions.FileHistoryPrev);

            Assert.Equal(tiff, tab.Model.FileInfo?.FullName);
            Assert.Equal(1, tab.Model.TiffNavigation!.CurrentPage);
            Assert.Same(tab.Model.TiffNavigation.Pages![1], tab.Model.Image);
            Assert.Equal(1, tab.ViewHistory.Cursor);
            // The file opened at page 1 at once. Page 0 would have been recorded as something else showing, and ended the step
            Assert.Equal([tiff, tiff, other], tab.ViewHistory.Entries.Select(entry => entry.Path));
            Assert.Equal([0, 1, -1], tab.ViewHistory.Entries.Select(entry => entry.Page));
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task FileHistoryPrevAndNext_BetweenFilesInOtherFolders_ShowThemWithoutRecordingThemAsNewViews()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var a = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, "one")).FullName, "a.png");
        var c = Path.Combine(Directory.CreateDirectory(Path.Combine(_folder, "two")).FullName, "c.png");
        await File.WriteAllBytesAsync(a, [0x89, 0x50, 0x4E, 0x47], TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(c, [0x89, 0x50, 0x4E, 0x47], TestContext.Current.CancellationToken);
        Application.Current!.DataContext = _core;
        try
        {
            await SourceOpener.OpenAsync(window, _core, a);
            await SourceOpener.OpenAsync(window, _core, c);
            // Back loads a again, slowly, as it does once the cache has let go of its image
            _core.SharedCache.Invalidate(a);
            _heldPath = a;

            var back = vm.ActionRunner!.Run(Actions.FileHistoryPrev).AsTask();
            await _heldRequested.Task.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
            // A step that ends before the file shows ends within moments of the load being asked for. The file is then
            // recorded as a new view when it shows, which drops the entries after it
            await Task.WhenAny(back, Task.Delay(EarlyEndWait, TestContext.Current.CancellationToken));
            _held.SetResult(new ImageModel { FileInfo = new FileInfo(a) });
            await back.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
            var shownAfterBack = tab.Model.FileInfo?.FullName;
            var countAfterBack = tab.ViewHistory.Count;
            var cursorAfterBack = tab.ViewHistory.Cursor;

            await vm.ActionRunner.Run(Actions.FileHistoryNext);

            Assert.Equal(a, shownAfterBack);
            Assert.Equal(2, countAfterBack);
            Assert.Equal(0, cursorAfterBack);
            Assert.Equal(c, tab.Model.FileInfo?.FullName);
            Assert.Equal(2, tab.ViewHistory.Count);
            Assert.Equal(1, tab.ViewHistory.Cursor);
        }
        finally
        {
            Application.Current.DataContext = null;
        }
    }

    [AvaloniaFact]
    public async Task OpenAsync_WhileTheTitlebarIsHidden_ShowsTheIndicatorOnlyWhileLoading()
    {
        Settings.UIProperties.ShowInterface = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var a = await WriteImageAsync("a.jpg");
        var held = Hold(a);
        Assert.False(vm.IsTopToolbarShown.Value);

        var opening = SourceOpener.OpenAsync(window, _core, a).AsTask();
        await held.Requested.Task.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        var shownWhileHeld = vm.IsLoadingIndicatorShown.Value;
        held.Model.SetResult(new ImageModel { FileInfo = new FileInfo(a) });
        var result = await opening.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        Assert.True(shownWhileHeld);
        Assert.True(result.IsLoaded);
        Assert.False(vm.IsLoadingIndicatorShown.Value);
    }

    [AvaloniaFact]
    public async Task OpenAsync_WhileTheTitlebarShows_NeverShowsTheIndicator()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var a = await WriteImageAsync("a.jpg");
        var held = Hold(a);
        Assert.True(vm.IsTopToolbarShown.Value);
        var seen = new List<bool>();
        using var watching = vm.IsLoadingIndicatorShown.AsObservable().Subscribe(seen.Add);

        var opening = SourceOpener.OpenAsync(window, _core, a).AsTask();
        await held.Requested.Task.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        var shownWhileHeld = vm.IsLoadingIndicatorShown.Value;
        held.Model.SetResult(new ImageModel { FileInfo = new FileInfo(a) });
        await opening.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        Assert.False(shownWhileHeld);
        Assert.DoesNotContain(true, seen);
    }

    [AvaloniaFact]
    public async Task TwoOverlappingLoads_KeepTheIndicatorUntilTheNewerEnds()
    {
        Settings.UIProperties.ShowInterface = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var a = await WriteImageAsync("a.jpg");
        var b = await WriteImageAsync("b.jpg");
        // Both held before any load, so a neighbour that is preloaded cannot cache one unheld for the other
        var heldA = Hold(a);
        var heldB = Hold(b);

        var openingA = SourceOpener.OpenAsync(window, _core, a).AsTask();
        await heldA.Requested.Task.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        var openingB = SourceOpener.OpenAsync(window, _core, b).AsTask();
        await heldB.Requested.Task.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        // The older load gives up first, and the newer one is still loading
        heldA.Model.SetResult(new ImageModel { FileInfo = new FileInfo(a) });
        await openingA.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        var shownAfterOlderEnded = vm.IsLoadingIndicatorShown.Value;
        heldB.Model.SetResult(new ImageModel { FileInfo = new FileInfo(b) });
        await openingB.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        Assert.True(shownAfterOlderEnded);
        Assert.False(vm.IsLoadingIndicatorShown.Value);
    }

    [AvaloniaFact]
    public async Task HidingTheTitlebarMidLoad_ShowsTheIndicator()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var a = await WriteImageAsync("a.jpg");
        var held = Hold(a);

        var opening = SourceOpener.OpenAsync(window, _core, a).AsTask();
        await held.Requested.Task.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        var shownWithTitlebar = vm.IsLoadingIndicatorShown.Value;
        vm.WindowSettings.ShowInterface.Value = false;
        var shownWithoutTitlebar = vm.IsLoadingIndicatorShown.Value;
        held.Model.SetResult(new ImageModel { FileInfo = new FileInfo(a) });
        await opening.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        Assert.False(shownWithTitlebar);
        Assert.True(shownWithoutTitlebar);
        Assert.False(vm.IsLoadingIndicatorShown.Value);
    }

    [AvaloniaFact]
    public async Task SwitchingTabsWhileTheTitlebarIsHidden_ShowsTheIndicatorOfTheActiveTab()
    {
        Settings.UIProperties.ShowInterface = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        var tabs = vm.WindowTabs;
        var tabA = tabs.ActiveTab.CurrentValue;
        var a = await WriteImageAsync("a.jpg");
        var held = Hold(a);

        var opening = SourceOpener.OpenAsync(window, _core, a).AsTask();
        await held.Requested.Task.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        var shownInA = vm.IsLoadingIndicatorShown.Value;
        // A new tab is selected, and it is not loading
        tabs.CreateTab();
        var shownInB = vm.IsLoadingIndicatorShown.Value;
        tabs.SelectTab(tabA);
        var shownBackInA = vm.IsLoadingIndicatorShown.Value;
        held.Model.SetResult(new ImageModel { FileInfo = new FileInfo(a) });
        await opening.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        Assert.True(shownInA);
        Assert.False(shownInB);
        Assert.True(shownBackInA);
        Assert.False(vm.IsLoadingIndicatorShown.Value);
    }

    [AvaloniaFact]
    public async Task OpenAsync_IntoAConsecutiveTab_LoadsThatTabAndLeavesTheActiveOne()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var tabs = ViewModelOf(window).WindowTabs;
        var a = await WriteImageAsync("a.jpg");
        var b = await WriteImageAsync("b.jpg");
        await SourceOpener.OpenAsync(window, _core, a);
        var first = tabs.ActiveTab.CurrentValue;
        var second = tabs.CreateTab();
        // The new tab loads in the background while the first is the active one again
        tabs.SelectTab(first);

        var result = await SourceOpener.OpenAsync(window, _core, b, tab: second);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.True(result.IsLoaded);
        Assert.Equal(b, second.Model.FileInfo?.FullName);
        Assert.IsType<ImageViewer>(Assert.IsType<NavigableView>(second.CurrentView.Value).Viewer);
        Assert.True(second.IsInitialized);
        Assert.NotNull(second.Hookups);
        Assert.Same(first, tabs.ActiveTab.CurrentValue);
        Assert.Equal(a, first.Model.FileInfo?.FullName);
    }

    [AvaloniaFact]
    public async Task OpenAsync_OvertakenByANewerOpen_LeavesTheViewToIt()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        var tab = ViewModelOf(window).WindowTabs.ActiveTab.CurrentValue;
        var a = await WriteImageAsync("a.jpg");
        var b = await WriteImageAsync("b.jpg");
        var heldA = Hold(a);
        Assert.IsType<StartUpMenu>(tab.CurrentView.Value);

        // Opened from the start-up menu, then overtaken by a newer open while its image is held
        var openingA = SourceOpener.OpenAsync(window, _core, a).AsTask();
        await heldA.Requested.Task.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        var resultB = await SourceOpener.OpenAsync(window, _core, b).AsTask()
            .WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        heldA.Model.SetResult(new ImageModel { FileInfo = new FileInfo(a) });
        var resultA = await openingA.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        Assert.Equal(LoadOutcome.Superseded, resultA.Outcome);
        Assert.True(resultB.IsLoaded);
        Assert.IsType<ImageViewer>(Assert.IsType<NavigableView>(tab.CurrentView.Value).Viewer);
        Assert.Equal(b, tab.Model.FileInfo?.FullName);
    }

    [AvaloniaFact]
    public async Task StartUp_WithAFile_ListsItsFilesThroughTheTabsLoad()
    {
        var watcher = new RecordingWatcher();
        // Composed before App Start, which keeps them, so the test sees what the startup open watches
        _core.InitializeNavigation(
            TestTabServices.For(_core.SharedCache, null,
                watcher, platform: new NoPlatform()),
            new NavigationService());
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        // Showing the window at startup lays out its bars
        window.SharedTitleBar = new CustomTitleBar();
        window.SharedBottomBar = new BottomBar();
        var tab = ViewModelOf(window).WindowTabs.ActiveTab.CurrentValue;
        var a = WritePng("a.png");
        var b = WritePng("b.png");

        var result = await SourceOpener.OpenAsync(window, _core, a, new OpenOptions(IsStartup: true)).AsTask()
            .WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        Assert.True(result.IsLoaded);
        Assert.Equal(a, tab.Model.FileInfo?.FullName);
        Assert.Equal([a, b], tab.ImageIterator!.Files.Select(f => f.FullName));
        Assert.Same(_core.Services, tab.Services);
        Assert.Same(tab, watcher.WatchedTab);
    }

    [AvaloniaFact]
    public async Task StartUp_WhileTheOpenIsHeld_SaysLoading()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        // Showing the window at startup lays out its bars
        window.SharedTitleBar = new CustomTitleBar();
        window.SharedBottomBar = new BottomBar();
        var tab = ViewModelOf(window).WindowTabs.ActiveTab.CurrentValue;
        WritePng("a.png");
        WritePng("b.png");
        // Opening a folder at startup sorts its names before any image shows, which waits while the gate is closed
        _platform.CompareGate.Reset();

        var opening = Task.Run(() =>
            SourceOpener.OpenAsync(window, _core, _folder, new OpenOptions(IsStartup: true)).AsTask());
        await _platform.Comparing.Task.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        var phaseWhileHeld = tab.Titles.Phase;
        _platform.CompareGate.Set();
        var result = await opening.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        Assert.Equal(TitlePhase.Loading, phaseWhileHeld);
        Assert.True(result.IsLoaded);
        Assert.Equal(TitlePhase.None, tab.Titles.Phase);
    }

    [AvaloniaFact]
    public async Task StartUp_WhileTheInterfaceIsHiddenAndTheOpenIsHeld_ShowsTheIndicator()
    {
        Settings.UIProperties.ShowInterface = false;
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var vm = ViewModelOf(window);
        window.SharedTitleBar = new CustomTitleBar();
        window.SharedBottomBar = new BottomBar();
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        WritePng("a.png");
        WritePng("b.png");
        // Held before the startup path decodes and before its Load begins: opening a folder sorts its names first,
        // which waits while the gate is closed, so only the startup path's own Loading covers this time
        _platform.CompareGate.Reset();

        var opening = Task.Run(() =>
            SourceOpener.OpenAsync(window, _core, _folder, new OpenOptions(IsStartup: true)).AsTask());
        await _platform.Comparing.Task.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
        var shownWhileHeld = vm.IsLoadingIndicatorShown.Value;
        var loadingWhileHeld = tab.Load.IsLoading.Value;
        _platform.CompareGate.Set();
        var result = await opening.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        Assert.False(vm.IsTopToolbarShown.Value);
        Assert.False(loadingWhileHeld);
        Assert.True(shownWhileHeld);
        Assert.True(result.IsLoaded);
        Assert.False(vm.IsLoadingIndicatorShown.Value);
    }

    [AvaloniaFact]
    public async Task StartUp_OfAMissingFile_LeavesNoLoadingPhase()
    {
        var app = CreateApp();
        await app.StartAsync(settingsExists: true, []);
        var window = app.MainWindows.Open[0];
        var tab = ViewModelOf(window).WindowTabs.ActiveTab.CurrentValue;

        var result = await SourceOpener.OpenAsync(window, _core, Path.Combine(_folder, "missing.jpg"),
            new OpenOptions(IsStartup: true));

        Assert.False(result.IsLoaded);
        Assert.Equal(TitlePhase.None, tab.Titles.Phase);
    }

    private async Task<string> WriteImageAsync(string name)
    {
        var path = Path.Combine(_folder, name);
        await File.WriteAllBytesAsync(path, [0xFF, 0xD8, 0xFF], TestContext.Current.CancellationToken);
        return path;
    }

    // A real image, for the startup path, which decodes it itself
    private string WritePng(string name, uint width = 2, uint height = 2)
    {
        var path = Path.Combine(_folder, name);
        using var image = new MagickImage(MagickColors.Red, width, height);
        image.Write(path, MagickFormat.Png);
        return path;
    }

    // The first window opens through the dispatcher, after App Start has returned
    private static async Task WaitUntilOpenedAsync(MainWindow window)
    {
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Opened += (_, _) => opened.TrySetResult();
        if (window.IsVisible)
        {
            opened.TrySetResult();
        }

        var deadline = DateTime.UtcNow + WaitLimit;
        while (!opened.Task.IsCompleted && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.True(opened.Task.IsCompleted, "The first window did not open in time");
    }

    // Records the tab it was last asked to watch
    private sealed class RecordingWatcher : IFileWatcherService
    {
        public TabViewModel? WatchedTab { get; private set; }

        public void Watch(TabViewModel tab, string? directory = null) => WatchedTab = tab;
        public void Unwatch(TabViewModel tab) { }
        public void RestartWatches()
        {
            Restarts++;
            StoredWhenRestarted = Settings.Sorting.IncludeSubDirectories;
        }

        public int Restarts { get; private set; }
        public bool? StoredWhenRestarted { get; private set; }
    }

    // Holds the load of the file at path until the test sets its model
    private HeldLoad Hold(string path) => _holds.GetOrAdd(path, static _ => new HeldLoad());

    private sealed class HeldLoad
    {
        public TaskCompletionSource<ImageModel> Model { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Requested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private static WriteableBitmap NewBitmap() =>
        new(new PixelSize(4, 4), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);

    // A 4Ã—4 bitmap as the image loader returns it, so every file given one is the same pixel size
    private static ImageModel SizedModel(string path) => new()
    {
        FileInfo = new FileInfo(path),
        Image = NewBitmap(),
        PixelWidth = 4,
        PixelHeight = 4,
        ImageType = ImageType.Bitmap
    };

    /// <summary>
    /// A multi-page TIFF as the image loader returns it: one bitmap per page, shown at the first.
    /// </summary>
    private static ImageModel ThreePageTiff(FileInfo file)
    {
        object[] pages = [NewBitmap(), NewBitmap(), NewBitmap()];
        return new ImageModel
        {
            FileInfo = file,
            Image = pages[0],
            PixelWidth = 4,
            PixelHeight = 4,
            ImageType = ImageType.Bitmap,
            TiffNavigation = new TiffNavigationInfo { PageCount = pages.Length, Pages = pages }
        };
    }

    /// <summary>
    /// The lock a tab's View History takes for each of its operations. A test holds it to stop <c>BeginStep</c> on its
    /// pool thread at a known point, which nothing else in the View History allows.
    /// </summary>
    private static Lock LockOf(TabViewModel tab) =>
        (Lock)tab.ViewHistory.GetType().GetField("_lock", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(tab.ViewHistory)!;

    /// <summary>
    /// Makes <paramref name="window"/> the Active Main Window. The headless app has no core to set it from when a
    /// window is activated.
    /// </summary>
    private async Task ActivateAsync(MainWindow window)
    {
        window.Activate();
        _core.MainWindows.ActiveWindow.Value = ViewModelOf(window);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }

    private static object? ViewOf(MainWindow window) =>
        ViewModelOf(window).WindowTabs.ActiveTab.CurrentValue.CurrentView.Value;

    private static MainWindowViewModel ViewModelOf(MainWindow window) => (MainWindowViewModel)window.DataContext!;

    // Opens the active tab of the window for the first time, as its first source does
    private void OpenActiveTab(MainWindow window)
    {
        var vm = ViewModelOf(window);
        TabNavigationInitializer.Initialize(_core, vm, vm.WindowTabs.ActiveTab.CurrentValue);
    }

    private static string? ShownFileOf(MainWindow window) =>
        ViewModelOf(window).WindowTabs.ActiveTab.CurrentValue.Model?.FileInfo?.FullName;

    // What a hand-over opens is posted to the UI thread, and its Source loads on another
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + WaitLimit;
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.True(condition(), "What was waited for did not happen in time");
    }

    private AppLifecycle CreateApp(HandOverListener? handOvers = null)
    {
        var app = new AppLifecycle(_core, _provider, _sharedFiles, () =>
        {
            _exits++;
            _steps.Add("exit");
        }, (source, ownProcess) => _steps.Add(source is not null
            ? "start new PicView with " + source
            : ownProcess
                ? "start new PicView"
                : "start new PicView without a Source"), handOvers);
        _apps.Add(app);
        return app;
    }

    /// <summary>
    /// Keeps file history and favorites in a temp folder, and leaves the user's settings and Keymap alone.
    /// </summary>
    private sealed class FolderSharedFiles(string folder) : ISharedFiles
    {
        public int Saves { get; private set; }

        public Task LoadAsync()
        {
            FileHistoryManager.Initialize(Path.Combine(folder, "history.json"));
            FavoritesManager.Initialize(Path.Combine(folder, "favorites.json"));
            return Task.CompletedTask;
        }

        public async Task SaveAsync()
        {
            Saves++;
            await FileHistoryManager.SaveToFileAsync();
        }
    }

    /// <summary>
    /// Creates headless main windows, each with its own view model, and plain windows for everything else.
    /// </summary>
    private sealed class LifecycleWindowProvider(CoreViewModel core) : IWindowProvider
    {
        public List<Window> Created { get; } = [];
        public bool GivesBars { get; set; }
        public List<Fitted> Fits { get; } = [];

        // Called with each main window as it is created, before the lifecycle sizes, places or shows it
        public Action<MainWindow>? OnCreated { get; set; }
        public int AboutWindowsCreated => AboutWindows.Count;
        public List<Window> AboutWindows { get; } = [];
        public List<Window> BatchResizeWindows { get; } = [];
        public List<Window> ImageInfoWindows { get; } = [];
        public List<Window> EffectsWindows { get; } = [];

        public MainWindow CreateMainWindow(TabViewModel? firstTab = null, WindowSettings? windowSettings = null)
        {
            var window = new TestMainWindow(new NoOpModeAdapter(), this);
            window.DataContext = new MainWindowViewModel(core, core.Translation, core.AppSettings,
                core.GallerySettings, firstTab, windowSettings);
            Created.Add(window);
            if (GivesBars)
            {
                // Showing the window at startup lays out its bars, which the open thread does before a test can set them;
                // the Fits are recorded from the start for the same reason
                window.SharedTitleBar = new CustomTitleBar();
                window.SharedBottomBar = new BottomBar();
                window.WindowFitter.Fits.Subscribe(Fits.Add);
            }

            OnCreated?.Invoke(window);
            return window;
        }

        // Whether a window enters its native states as on Windows, for a test that minimizes one
        public bool EntersNativeStates { get; set; }

        public IWindowModeAdapter CreateWindowModeAdapter() =>
            EntersNativeStates ? new NativeModeAdapter() : new NoOpModeAdapter();
        public Window CreateAboutWindow()
        {
            var window = Track(new Window());
            AboutWindows.Add(window);
            return window;
        }

        public Window CreateBatchResizeWindow()
        {
            var window = Track(new Window());
            BatchResizeWindows.Add(window);
            return window;
        }
        public Window CreateFileAssociationsWindow() => Track(new Window());

        public Window CreateCropWindow(MainWindowViewModel vm) => Track(new ToolShellWindow());
        public Window CreateEffectsWindow(MainWindowViewModel vm)
        {
            var window = Track(new ToolShellWindow());
            EffectsWindows.Add(window);
            return window;
        }
        public Window CreateImageInfoWindow(MainWindowViewModel vm)
        {
            var window = Track(new ToolShellWindow());
            ImageInfoWindows.Add(window);
            return window;
        }

        public Window CreateKeybindingsWindow() => Track(new Window());
        public Window CreateSettingsWindow(SettingsWindowConfig config) => Track(new Window());
        public Window CreateSingleImageResizeWindow(MainWindowViewModel vm) => Track(new ToolShellWindow());
        public Window CreatePrintPreviewWindow() => Track(new Window());

        // The Windowed host of a Tool Window that has a Tool Window State, which shows the tool's view
        private sealed class ToolShellWindow : Window, IToolWindowShell
        {
            public Control? ToolView
            {
                get => Content as Control;
                set => Content = value;
            }
        }

        public ISystemPrinters CreateSystemPrinters() => throw new NotSupportedException();

        public Task HandlePlatformUpdate(UpdateInfo updateInfo, string tempPath) => Task.CompletedTask;

        private Window Track(Window window)
        {
            Created.Add(window);
            return window;
        }
    }

    /// <summary>
    /// A platform that does nothing natively, and finds no files around the one it is asked about.
    /// </summary>
    private sealed class NoPlatform : IPlatformSpecificService
    {
        /// <summary>Whether the last taskbar call left a progress showing; null before any call.</summary>
        public bool? IsTaskbarProgressShown { get; private set; }

        public void SetTaskbarProgress(ulong progress, ulong maximum) => IsTaskbarProgressShown = true;
        public void StopTaskbarProgress() => IsTaskbarProgressShown = false;
        public void SetCursorPos(int x, int y) { }
        // While closed, every name comparison waits for it, so a test can hold a listing while it sorts; Comparing says
        // when one waits
        public ManualResetEventSlim CompareGate { get; } = new(initialState: true);
        public TaskCompletionSource Comparing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int CompareStrings(string str1, string str2)
        {
            if (!CompareGate.IsSet)
            {
                Comparing.TrySetResult();
                CompareGate.Wait(WaitLimit);
            }

            return string.CompareOrdinal(str1, str2);
        }
        public void OpenWith(string path) { }
        public void LocateOnDisk(string path) { }
        public void ShowFileProperties(string path) { }
        public Task SetAsWallpaper(string path, WallpaperStyle style) => Task.CompletedTask;
        public Task<bool> SetAsLockScreen(string path) => Task.FromResult(false);
        public Task<bool> ExtractWithLocalSoftwareAsync(string path, string tempDirectory) => Task.FromResult(false);
        public string DefaultJsonKeyMap() => "{}";
        public void InitiateFileAssociationService() { }
        public Task<bool> DeleteFile(string path, bool recycle) => Task.FromResult(false);
        public bool CanMoveToRecycleBin(string path) => true;
        public Task<bool> CutFile(string path) => Task.FromResult(false);

        public byte[]? GetShellThumbnail(string path, int width, int height, out int pixelWidth, out int pixelHeight)
        {
            pixelWidth = pixelHeight = 0;
            return null;
        }

        public byte[]? GetPixelsFromNativeImagingComponent(string path, out int pixelWidth, out int pixelHeight)
        {
            pixelWidth = pixelHeight = 0;
            return null;
        }
    }

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }

    // What the Windows adapter does
    private sealed class NativeModeAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state) =>
            WindowModeSwitcher.SetNativeState(window, state.Mode);
    }

    private sealed class NoOpModeAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
        }
    }
}
