using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.UI;
using PicView.Core.ImageDecoding;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Sizing;
using PicView.Core.Thumbnailing;
using PicView.Core.ViewModels;
using PicView.Tests.Navigation;
using PicView.Tests.WindowBehavior;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;

namespace PicView.Tests.UI;

/// <summary>
/// A shown test Main Window whose tabs get their views from a real <see cref="TabViews"/>, for the suites that test
/// the controls a tab shows.
/// </summary>
internal static class TabViewsHarness
{
    public static object? ViewOf(TabViewModel tab) => tab.Views!.View.Value;

    public static INavigableContent? ViewerOf(TabViewModel tab) => (ViewOf(tab) as NavigableView)?.Viewer;

    // Loaded is raised by a layout pass, which the headless window runs when asked
    public static void Settle(TestMainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    public static void WithWindow(Action<TestMainWindow, MainWindowViewModel, TabViewModel> test)
        => WithWindowAsync((window, vm, tab) =>
        {
            test(window, vm, tab);
            return Task.CompletedTask;
        }).GetAwaiter().GetResult();

    // The gallery view loads its XAML only when the application's DataContext is a CoreViewModel with its navigation.
    // Thumbnails give none unless the test makes its own from the shared cache
    public static async Task WithWindowAsync(Func<TestMainWindow, MainWindowViewModel, TabViewModel, Task> test,
        Func<SharedImageCache, Thumbnails>? thumbnails = null)
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), saveSettings: static () => ValueTask.FromResult(true));
        var cache = new SharedImageCache(static f => new ImageModel { FileInfo = f });
        core.InitializeNavigation(
            TestTabServices.For(cache, thumbnails?.Invoke(cache)),
            new NavigationService());
        var window = new TestMainWindow(new NoOpModeAdapter());
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        window.DataContext = vm;
        vm.WindowTabs.SetViewFactory(new TabViews(window));
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        tab.IsSelected = true;
        var application = Application.Current!;
        var previous = application.DataContext;
        application.DataContext = core;
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            await test(window, vm, tab);
        }
        finally
        {
            window.Close();
            application.DataContext = previous;
        }
    }

    public static ImageModel BitmapModel(string name) => new()
    {
        FileInfo = new FileInfo(name),
        Image = new WriteableBitmap(new PixelSize(2, 2), new Vector(96, 96)),
        PixelWidth = 2,
        PixelHeight = 2,
        ImageType = ImageType.Bitmap
    };

    /// <summary>
    /// Waits until <paramref name="condition"/> holds, checking every 10 ms, and fails the test after 5 seconds.
    /// </summary>
    public static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = Environment.TickCount64 + 5000;
        while (!condition())
        {
            if (Environment.TickCount64 >= deadline)
            {
                Assert.Fail("The condition did not hold within 5 seconds.");
            }
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private sealed class NoOpModeAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
        }
    }
}
