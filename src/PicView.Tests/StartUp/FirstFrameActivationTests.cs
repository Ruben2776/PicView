using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Navigation;
using PicView.Avalonia.StartUp;
using PicView.Core.Navigation;
using PicView.Core.ViewModels;
using PicView.Tests.UI;
using PicView.Tests.WindowBehavior;

namespace PicView.Tests.StartUp;

[Collection("Sequential")]
public class FirstFrameActivationTests
{
    public FirstFrameActivationTests() => SetDefaults();

    [AvaloniaFact]
    public Task Settle_WhileLoading_WaitsForTheMenu() => WithFrame(async (window, vm, tab, _) =>
    {
        var ticket = tab.SetLoading();
        window.Content = TabViewsHarness.ViewOf(tab);
        FirstFrameActivation.Settle(window);
        await RenderAsync(window);
        Assert.False(vm.AppSettings.IsActive);

        tab.EndLoading(ticket);
        window.Content = TabViewsHarness.ViewOf(tab);
        FirstFrameActivation.Settle(window);
        await RenderAsync(window);
        Assert.True(vm.AppSettings.IsActive);
    });

    [AvaloniaFact]
    public Task Settle_Downloading_WaitsForTheDecodeError() => WithFrame(async (window, vm, tab, _) =>
    {
        tab.SetDownloading("10%");
        window.Content = TabViewsHarness.ViewOf(tab);
        FirstFrameActivation.Settle(window);
        await RenderAsync(window);
        Assert.False(vm.AppSettings.IsActive);

        tab.Display(new() { FileInfo = new FileInfo("corrupt.jpg") });
        FirstFrameActivation.Settle(window);
        await RenderAsync(window);
        Assert.True(vm.AppSettings.IsActive);
    });

    [AvaloniaFact]
    public Task Open_ReplacementFails_ActivatesAtTheMenu() => WithFrame(async (window, vm, tab, _) =>
    {
        window.Content = TabViewsHarness.ViewOf(tab);
        var empty = Directory.CreateTempSubdirectory();
        try
        {
            var result = await SourceOpener.OpenAsync(window, vm.Core, empty.FullName);
            Assert.Equal(LoadOutcome.Failed, result.Outcome);
            await RenderAsync(window);
            Assert.True(vm.AppSettings.IsActive);
        }
        finally
        {
            empty.Delete();
        }
    });

    [AvaloniaFact]
    public Task Draw_StandIn_WaitsForTheRealImage() => WithFrame(async (window, vm, tab, _) =>
    {
        var calls = 0;
        var onDispatcher = false;
        using var registration = vm.AppSettings.WhenActive(settings =>
        {
            calls++;
            onDispatcher = window.Dispatcher.CheckAccess();
            return R3.Disposable.Empty;
        });

        var model = TabViewsHarness.BitmapModel("one.jpg");
        tab.Display(model);
        tab.ShowStandIn(TabViewsHarness.BitmapModel("thumbnail.jpg").Image);
        var viewer = Viewer(tab);
        window.Content = viewer;
        await RenderAsync(window);
        Assert.False(vm.AppSettings.IsActive);

        tab.Display(model);
        viewer.Source = model.Image;
        await RenderAsync(window);
        Assert.True(vm.AppSettings.IsActive);
        Assert.Equal(1, calls);
        Assert.True(onDispatcher);
    });

    [AvaloniaFact]
    public Task Draw_SelectionChangesBeforeCommit_UsesTheSecondDraw() =>
        WithFrame(async (window, vm, first, frame) =>
        {
            frame.Disarm();
            var second = vm.WindowTabs.InsertTab(1);
            first.Display(TabViewsHarness.BitmapModel("a.jpg"));
            second.Display(TabViewsHarness.BitmapModel("b.jpg"));
            var a = Viewer(first);
            var b = Viewer(second);
            window.Content = new Grid { Children = { a, b } };
            await RenderAsync(window);
            Assert.True(a.Bounds.Width > 0 && b.Bounds.Width > 0);

            // Queue exactly two reports with the selection change between them, before either batch completes.
            frame.Arm();
            FirstFrameActivation.ReportDrawn(a);
            window.Dispatcher.Post(() => vm.WindowTabs.SelectTab(second), DispatcherPriority.Background);
            FirstFrameActivation.ReportDrawn(b);
            await RenderAsync(window);
            Assert.Same(second, vm.WindowTabs.ActiveTab.Value);
            Assert.True(vm.AppSettings.IsActive);
        });

    private static PicBox Viewer(TabViewModel tab) =>
        new() { IsViewerImage = true, DataContext = tab, Source = tab.Image.CurrentValue };

    private static async Task RenderAsync(TestMainWindow window)
    {
        TabViewsHarness.Settle(window);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        window.Dispatcher.RunJobs();
        var compositor = ElementComposition.GetElementVisual(window)!.Compositor;
        await compositor.RequestCompositionBatchCommitAsync().Rendered.WaitAsync(TimeSpan.FromSeconds(3));
        await window.Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.Background);
    }

    private static Task WithFrame(Func<TestMainWindow, MainWindowViewModel, TabViewModel, FirstFrameActivation, Task> test) =>
        TabViewsHarness.WithWindowAsync(async (window, vm, tab) =>
        {
            window.ViewModel = vm;
            Assert.False(vm.AppSettings.IsActive);
            var frame = new FirstFrameActivation(vm.AppSettings);
            frame.Arm();
            try
            {
                await test(window, vm, tab, frame);
            }
            finally
            {
                frame.Disarm();
            }
        });
}
