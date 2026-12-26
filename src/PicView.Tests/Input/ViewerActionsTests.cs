using System.Globalization;
using Avalonia;
using PicView.Avalonia.Input;
using PicView.Core.ImageDecoding;
using PicView.Core.IPlatform;
using PicView.Core.Keybindings;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Tests.Input;

// Its fixture shows files in a tab, which records them in the app-wide File History
[Collection("Sequential")]
public class ViewerActionsTests
{
    [Fact]
    public void ScrollLine_Down_CallsScrollLineDown()
    {
        var viewer = new RecordingViewer();

        ViewerActions.ScrollLine(viewer, down: true);

        Assert.Equal(["ScrollLine(down)"], viewer.Calls);
    }

    [Fact]
    public void ScrollLine_Up_CallsScrollLineUp()
    {
        var viewer = new RecordingViewer();

        ViewerActions.ScrollLine(viewer, down: false);

        Assert.Equal(["ScrollLine(up)"], viewer.Calls);
    }

    [Fact]
    public void ScrollToTop_CallsScrollToHome()
    {
        var viewer = new RecordingViewer();

        ViewerActions.ScrollToTop(viewer);

        Assert.Equal(["ScrollToHome"], viewer.Calls);
    }

    [Fact]
    public void ScrollToBottom_CallsScrollToEnd()
    {
        var viewer = new RecordingViewer();

        ViewerActions.ScrollToBottom(viewer);

        Assert.Equal(["ScrollToEnd"], viewer.Calls);
    }

    [Fact]
    public void ZoomIn_CallsZoomIn()
    {
        var viewer = new RecordingViewer();

        ViewerActions.ZoomIn(viewer);

        Assert.Equal(["ZoomIn"], viewer.Calls);
    }

    [Fact]
    public void ZoomOut_CallsZoomOut()
    {
        var viewer = new RecordingViewer();

        ViewerActions.ZoomOut(viewer);

        Assert.Equal(["ZoomOut"], viewer.Calls);
    }

    [Fact]
    public void AnyAction_NoViewer_DoesNothingAndDoesNotThrow()
    {
        IZoomScrollTarget? none = null;

        ViewerActions.ScrollLine(none, down: true);
        ViewerActions.ScrollLine(none, down: false);
        ViewerActions.ScrollToTop(none);
        ViewerActions.ScrollToBottom(none);
        ViewerActions.ZoomIn(none);
        ViewerActions.ZoomOut(none);
        ViewerActions.ZoomToFactor(none, 2);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Zoom_WithoutScrolling_ZoomsTheActiveTabsViewer(bool zoomIn)
    {
        var (vm, viewer) = WindowShowing();

        await (zoomIn ? ViewerActions.ZoomIn(vm) : ViewerActions.ZoomOut(vm));

        Assert.Equal([zoomIn ? "ZoomIn" : "ZoomOut"], viewer.Calls);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Zoom_WhileScrolling_DoesNothing(bool zoomIn)
    {
        var (vm, viewer) = WindowShowing();
        vm.WindowSettings.IsScrollingEnabled.Value = true;

        await (zoomIn ? ViewerActions.ZoomIn(vm) : ViewerActions.ZoomOut(vm));

        Assert.Empty(viewer.Calls);
    }

    [AvaloniaFact]
    public async Task ZoomToLevel_WithoutScrolling_ZoomsTheViewerToTheLevelsFactor()
    {
        var (vm, viewer) = WindowShowing();
        vm.WindowTabs.ActiveTab.CurrentValue.Zoom.SetFitScale(0.25);

        await ViewerActions.ZoomToLevel(vm, Actions.ZoomTo100, 100);

        Assert.Equal(["ZoomToFactor(4)"], viewer.Calls);
    }

    [AvaloniaFact]
    public async Task ZoomToLevel_WhileScrolling_DoesNothing()
    {
        var (vm, viewer) = WindowShowing();
        vm.WindowSettings.IsScrollingEnabled.Value = true;

        await ViewerActions.ZoomToLevel(vm, Actions.ZoomTo100, 100);

        Assert.Empty(viewer.Calls);
    }

    private static (MainWindowViewModel Vm, RecordingViewer Viewer) WindowShowing()
    {
        SetDefaults();
        var vm = new MainWindowViewModel(null!, null!, null!, null!);
        var viewer = new RecordingViewer();
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        // Zoom needs a shown image (ADR-0054)
        tab.Display(new ImageModel
        {
            FileInfo = new FileInfo("a.jpg"), Image = new object(), ImageType = ImageType.Bitmap
        });
        tab.SetViews(new FakeViews(viewer));
        return (vm, viewer);
    }

    private sealed class FakeViews(object view) : ITabViews
    {
        public IReadOnlyBindableReactiveProperty<object?> View { get; } = new BindableReactiveProperty<object?>(view);

        public void Dispose() { }
    }

    private sealed class RecordingViewer : IZoomScrollTarget
    {
        public List<string> Calls { get; } = [];

        public bool CanScrollVertically => false;

        public bool IsImageTallerThanViewer => CanScrollVertically;

        public void ScrollLine(bool down) => Calls.Add(down ? "ScrollLine(down)" : "ScrollLine(up)");

        public void ScrollToHome() => Calls.Add("ScrollToHome");

        public void ScrollToEnd() => Calls.Add("ScrollToEnd");

        public void ZoomIn() => Calls.Add("ZoomIn");

        public void ZoomOut() => Calls.Add("ZoomOut");

        public void ZoomAt(bool zoomIn, Point pointer)
        {
        }

        public void ZoomToFactor(double factor, bool showsPreview = true) =>
            Calls.Add($"ZoomToFactor({factor.ToString(CultureInfo.InvariantCulture)})");
    }
}
