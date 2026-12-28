using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Views.Gallery;
using PicView.Core.DragAndDrop;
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
/// Shows the gallery of a tab that browses real files, for tests that press and drag its items. A test class makes one,
/// which gives it default settings, and disposes it to delete the files.
/// </summary>
internal sealed class ShownGalleryHarness : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("PicViewShownGallery").FullName;

    public ShownGalleryHarness()
    {
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        SetDefaults();
        TranslationManager.LoadLanguage("en");
    }

    public void Dispose()
    {
        for (var attempt = 1;; attempt++)
        {
            try
            {
                Directory.Delete(_directory, recursive: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 100)
            {
                // The gallery reads its files in the background, and may not be done with them
                Thread.Sleep(20);
            }
        }
    }

    public static async Task SettleAsync()
    {
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(30, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// A shown window whose tab browses real files at the first of them, with its gallery shown.
    /// </summary>
    public async Task WithGalleryAsync(bool expanded, GalleryDisplayMode displayMode, Func<ShownGallery, Task> test,
        int fileCount = 3)
    {
        Settings.Gallery.DockPosition = GalleryDockPosition.Bottom;
        Settings.Gallery.ExpandedGalleryDisplayMode = displayMode;
        var files = Enumerable.Range(0, fileCount).Select(index =>
        {
            var path = Path.Combine(_directory, $"{index:00}.jpg");
            File.WriteAllBytes(path, [1]);
            return new FileInfo(path);
        }).ToArray();

        var dragger = new DraggingPlatform();
        var core = new CoreViewModel(dragger, static file => new ImageModel { FileInfo = file },
            saveSettings: static () => ValueTask.FromResult(true));
        var cache = new SharedImageCache(static file => new ImageModel { FileInfo = file });
        core.InitializeNavigation(TestTabServices.For(cache, platform: dragger), new NavigationService());
        var window = new TestMainWindow(new NoOpModeAdapter());
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        window.DataContext = vm;
        var tab = vm.WindowTabs.ActiveTab.Value;
        var application = Application.Current!;
        var previous = application.DataContext;
        application.DataContext = core;
        try
        {
            tab.Gallery.Initialize(core.GallerySettings);
            tab.Initialize();
            if (expanded)
            {
                tab.Gallery.Switcher.ToggleExpanded();
                tab.Gallery.Switcher.SetHidden(true);
            }
            else
            {
                tab.Gallery.Switcher.Start(docked: true);
            }

            var view = new GalleryView { DataContext = tab };
            view.Initialize(tab);
            window.Content = new DockPanel { Children = { view } };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            tab.Gallery.Switcher.SetHidden(false);
            tab.ImageIterator.Initialize([.. files]);

            // More files than the view has room for are not all realized
            var viewer = view.FindControl<NavigateAbleItemsViewer>("GalleryItemsControl")!;
            await TabViewsHarness.WaitUntilAsync(() =>
            {
                Render();
                return viewer.ItemCount == fileCount &&
                       viewer.ItemsPanelRoot is VirtualizingGallery { RealizedItems.Count: >= 3 };
            });

            // The items may only be laid out by now, and a press finds what was rendered
            Render();

            var panel = (VirtualizingGallery)viewer.ItemsPanelRoot!;
            await test(new ShownGallery(window, tab, viewer, panel, panel.FindAncestorOfType<ScrollViewer>()!, files,
                dragger));
        }
        finally
        {
            window.Close();
            application.DataContext = previous;
        }

        void Render()
        {
            window.InvalidateVisual();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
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

internal sealed record ShownGallery(TestMainWindow Window, TabViewModel Tab, NavigateAbleItemsViewer Viewer,
    VirtualizingGallery Panel, ScrollViewer Scroller, FileInfo[] Files, DraggingPlatform Dragger)
{
    public GalleryItem ItemAt(int index) => Assert.IsType<GalleryItem>(
        Assert.IsType<ContentPresenter>(Panel.RealizedItems.Single(x => x.Index == index).Element).Child);

    public Point CenterOf(int index)
    {
        var item = ItemAt(index);
        return item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), Window)!.Value;
    }

    public Task DragAsync(int index, Vector by, RawInputModifiers keys = RawInputModifiers.None) =>
        DragAsync(CenterOf(index), by, keys);

    public async Task DragAsync(Point from, Vector by, RawInputModifiers keys = RawInputModifiers.None)
    {
        Window.MouseDown(from, MouseButton.Left, keys);
        Window.MouseMove(from + by, RawInputModifiers.LeftMouseButton | keys);
        await ShownGalleryHarness.SettleAsync();
        Window.MouseUp(from + by, MouseButton.Left, keys);
        await ShownGalleryHarness.SettleAsync();
    }
}

/// <summary>A platform that notes the drags it is asked for, which end at once unless one is held.</summary>
internal sealed class DraggingPlatform : TestTabServices.OrdinalPlatform, IGalleryItemDragger
{
    private TaskCompletionSource? _held;

    public List<(string Path, DragImage? Image)> Drags { get; } = [];

    public TaskCompletionSource HoldNext() => _held = new TaskCompletionSource();

    public async Task<bool> TryDragAsync(Window window, PointerPressedEventArgs press, string path,
        DragImage? image)
    {
        Drags.Add((path, image));
        if (_held is { } held)
        {
            await held.Task;
        }

        return true;
    }
}
