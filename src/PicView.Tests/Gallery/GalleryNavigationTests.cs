using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Views.Gallery;
using PicView.Core.Gallery;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using PicView.Tests.Navigation;
using PicView.Tests.UI;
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
    public async Task NavigateDirectionalAsync_WhenGalleryIsExpanded_MovesTheSelectionAndKeepsTheViewedFile()
    {
        await WithShownGalleryAsync(expanded: true, async (tabs, tab, viewer) =>
        {
            // The selection starts at the viewed file, b.jpg
            await tabs.NavigateDirectionalAsync(false, NavigateTo.Next);
            Assert.Equal(2, viewer.SelectedItemIndex);
            Assert.Equal(2, tab.Gallery.SelectedGalleryItemIndex.Value);
            AssertViewedFileIsB(tab);

            await tabs.NavigateDirectionalAsync(false, NavigateTo.Previous);
            await tabs.NavigateDirectionalAsync(false, NavigateTo.Previous);
            Assert.Equal(0, viewer.SelectedItemIndex);
            Assert.Equal(0, tab.Gallery.SelectedGalleryItemIndex.Value);
            AssertViewedFileIsB(tab);
        });
    }

    [AvaloniaFact]
    public async Task NavigateDirectionalAsync_WhenGalleryIsExpanded_StopsAtTheEdgeWithoutChangingTheViewedFile()
    {
        await WithShownGalleryAsync(expanded: true, async (tabs, tab, viewer) =>
        {
            await tabs.NavigateDirectionalAsync(false, NavigateTo.Next);
            await tabs.NavigateDirectionalAsync(false, NavigateTo.Next);

            Assert.Equal(2, viewer.SelectedItemIndex);
            AssertViewedFileIsB(tab);
        });
    }

    [AvaloniaFact]
    public async Task NavigateDirectionalAsync_WhenGalleryIsNotExpanded_ChangesTheViewedFileAndNotTheSelection()
    {
        await WithShownGalleryAsync(expanded: false, async (tabs, tab, viewer) =>
        {
            var wasCalled = false;
            using var subscription = tab.Gallery.NavigateGalleryCommand.Subscribe(_ => wasCalled = true);

            await tabs.NavigateDirectionalAsync(false, NavigateTo.Next);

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

    // A 1000 by 600 window showing the gallery of a tab that views b.jpg of a.jpg, b.jpg and c.jpg, in one grid row
    private static async Task WithShownGalleryAsync(bool expanded,
        Func<TabOverviewViewModel, TabViewModel, NavigateAbleItemsViewer, Task> test)
    {
        Settings.Gallery.ExpandedGalleryDisplayMode = GalleryDisplayMode.Grid;
        Settings.Gallery.DockPosition = GalleryDockPosition.Bottom;
        var core = new CoreViewModel(null, _ => new ImageModel(),
            saveGallerySettings: static () => ValueTask.FromResult(true));
        core.InitializeNavigation(
            TestTabServices.For(new SharedImageCache(static f => new ImageModel { FileInfo = f })),
            new NavigationService());
        var window = new TestMainWindow(new NoOpModeAdapter()) { Width = 1000, Height = 600 };
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        window.DataContext = vm;
        core.MainWindows.ActiveWindow.Value = vm;
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Initialize();
        tab.Gallery.Initialize(core.GallerySettings);
        tab.Gallery.Switcher.Start(GalleryThumbDockMode.AlwaysVisible);
        if (expanded)
        {
            tab.Gallery.Switcher.ToggleExpanded();
        }

        var application = Application.Current!;
        var previous = application.DataContext;
        application.DataContext = core;
        try
        {
            // Subscribe before listing the files. The coordinator adds the items asynchronously.
            using var view = new GalleryView { DataContext = tab };
            view.Initialize(tab);
            tab.GalleryCoordinator!.ReadDetails = static _ => new GalleryFileDetails(100, 100);
            tab.ImageIterator!.Initialize(Files);
            await tab.ImageIterator.IterateToIndexAsync(1, tab.GetTabCancellation());
            await TabViewsHarness.WaitUntilAsync(() => tab.Gallery.LoadingState is GalleryLoadingState.Loaded);

            window.Content = new DockPanel { Children = { view } };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            RenderFrame(window);

            Assert.Equal(expanded, tab.Gallery.IsGalleryExpanded.Value);
            var viewer = view.FindControl<NavigateAbleItemsViewer>("GalleryItemsControl")!;
            Assert.Equal(Files, viewer.Items.OfType<GalleryItemViewModel>().Select(item => item.FileInfo));
            Assert.Equal(1, viewer.CurrentItemIndex);
            Assert.Equal(-1, viewer.SelectedItemIndex);
            await test(vm.WindowTabs, tab, viewer);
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
