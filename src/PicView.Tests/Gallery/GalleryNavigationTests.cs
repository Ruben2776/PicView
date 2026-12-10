using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.UI;
using PicView.Avalonia.Views.Gallery;
using PicView.Core.Gallery;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using PicView.Tests.Navigation;
using PicView.Tests.WindowBehavior;
using R3;

namespace PicView.Tests.Gallery;

/// <summary>
/// Next and Previous move the Expanded Gallery's selection while it is expanded, and change the viewed file only
/// while it is not.
/// </summary>
[Collection("Sequential")]
public class GalleryNavigationTests
{
    private static readonly FileInfo[] Files = [new("a.jpg"), new("b.jpg"), new("c.jpg")];

    public GalleryNavigationTests()
    {
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        SetDefaults();
        TranslationManager.Init();
    }

    [AvaloniaFact]
    public void NavigateDirectionalAsync_WhenGalleryIsExpanded_MovesTheSelectionAndKeepsTheViewedFile()
    {
        WithShownGallery(expanded: true, (tabs, tab, viewer) =>
        {
            // The selection starts at the viewed file, b.jpg
            Navigate(tabs, NavigateTo.Next);
            Assert.Equal(2, viewer.SelectedItemIndex);
            Assert.Equal(2, tab.Gallery.SelectedGalleryItemIndex.Value);
            AssertViewedFileIsB(tab);

            Navigate(tabs, NavigateTo.Previous);
            Navigate(tabs, NavigateTo.Previous);
            Assert.Equal(0, viewer.SelectedItemIndex);
            Assert.Equal(0, tab.Gallery.SelectedGalleryItemIndex.Value);
            AssertViewedFileIsB(tab);
        });
    }

    [AvaloniaFact]
    public void NavigateDirectionalAsync_WhenGalleryIsExpanded_StopsAtTheEdgeWithoutChangingTheViewedFile()
    {
        WithShownGallery(expanded: true, (tabs, tab, viewer) =>
        {
            Navigate(tabs, NavigateTo.Next);
            Navigate(tabs, NavigateTo.Next);

            Assert.Equal(2, viewer.SelectedItemIndex);
            AssertViewedFileIsB(tab);
        });
    }

    [AvaloniaFact]
    public void NavigateDirectionalAsync_WhenGalleryIsNotExpanded_ChangesTheViewedFileAndNotTheSelection()
    {
        WithShownGallery(expanded: false, (tabs, tab, viewer) =>
        {
            var wasCalled = false;
            using var subscription = tab.Gallery.NavigateGalleryCommand.Subscribe(_ => wasCalled = true);

            Navigate(tabs, NavigateTo.Next);

            Assert.False(wasCalled);
            Assert.Equal(-1, viewer.SelectedItemIndex);
            Assert.Equal(2, tab.ImageIterator!.CurrentIndex);
            Assert.Equal(2, tab.NavigationIndex.Value);
        });
    }

    private static void AssertViewedFileIsB(TabViewModel tab)
    {
        Assert.Equal(1, tab.ImageIterator!.CurrentIndex);
        Assert.Equal(1, tab.NavigationIndex.Value);
    }

    // Navigation may wait for the cache off the UI thread, so the UI thread runs its jobs until it ends
    private static void Navigate(TabOverviewViewModel tabs, NavigateTo direction) =>
        RunUntilDone(tabs.NavigateDirectionalAsync(false, direction).AsTask());

    private static void RunUntilDone(Task task)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!task.IsCompleted && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        Dispatcher.UIThread.RunJobs();
        Assert.True(task.IsCompletedSuccessfully);
    }

    // A 1000 by 600 window showing the gallery of a tab that views b.jpg of a.jpg, b.jpg and c.jpg, in one grid row
    private static void WithShownGallery(bool expanded,
        Action<TabOverviewViewModel, TabViewModel, NavigateAbleItemsViewer> test)
    {
        Settings.Gallery.ExpandedGalleryDisplayMode = GalleryDisplayMode.Grid;
        Settings.Gallery.DockPosition = GalleryDockPosition.Bottom;
        var core = new CoreViewModel(null, _ => new ImageModel(),
            saveGallerySettings: static () => ValueTask.FromResult(true));
        core.InitializeNavigation(
            TestTabServices.For(new SharedImageCache(static f => new ImageModel { FileInfo = f })),
            new NavigationService());
        var window = new TestMainWindow(new NoOpModeAdapter()) { Width = 1000, Height = 600 };
        var vm = new MainWindowViewModel(core, core.Translation, core.GlobalSettings!, core.GallerySettings);
        window.DataContext = vm;
        core.MainWindows.ActiveWindow.Value = vm;
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Initialize();
        tab.Gallery.Initialize(core.GallerySettings);
        tab.Gallery.Switcher.Start(docked: true);
        if (expanded)
        {
            tab.Gallery.Switcher.ToggleExpanded();
        }

        var application = Application.Current!;
        var previous = application.DataContext;
        application.DataContext = core;
        try
        {
            tab.ImageIterator!.Initialize(Files);
            RunUntilDone(tab.ImageIterator.IterateToIndexAsync(1, new CancellationTokenSource()).AsTask());

            var view = new GalleryView { DataContext = tab };
            view.Initialize(tab);
            tab.Gallery.GalleryItems.AddRange(Files.Select(f => new GalleryItemViewModel { FileInfo = f }));
            window.Content = new DockPanel { Children = { view } };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            RenderFrame(window);

            Assert.Equal(expanded, tab.Gallery.IsGalleryExpanded.Value);
            var viewer = view.FindControl<NavigateAbleItemsViewer>("GalleryItemsControl")!;
            Assert.Equal(1, viewer.CurrentItemIndex);
            Assert.Equal(-1, viewer.SelectedItemIndex);
            test(vm.WindowTabs, tab, viewer);
        }
        finally
        {
            window.Close();
            application.DataContext = previous;
        }
    }

    private static void RenderFrame(Window window)
    {
        window.InvalidateVisual();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class NoOpModeAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
        }
    }

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }
}
