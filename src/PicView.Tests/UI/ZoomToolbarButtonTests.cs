using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using PicView.Avalonia.Input;
using PicView.Avalonia.Views.UC.Buttons;
using PicView.Core.ImageDecoding;
using PicView.Core.IPlatform;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Tests.UI;

/// <summary>
/// The zoom toolbar button's box shows the active tab's Zoom Level and zooms to a level typed into it.
/// </summary>
[Collection("Sequential")]
public class ZoomToolbarButtonTests
{
    public ZoomToolbarButtonTests() => SetDefaults();

    [Theory]
    [InlineData("150", 150)]
    [InlineData("150%", 150)]
    [InlineData(" 75 % ", 75)]
    [InlineData("1", 1)]
    public void TryParseLevel_AWholePercent_IsThatLevel(string text, int expected)
    {
        Assert.True(ZoomToolbarButton.TryParseLevel(text, out var level));
        Assert.Equal(expected, level);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-50")]
    [InlineData("12.5")]
    [InlineData("100000")]
    public void TryParseLevel_NotAUsableLevel_IsRejected(string? text)
    {
        Assert.False(ZoomToolbarButton.TryParseLevel(text, out _));
    }

    [AvaloniaFact]
    public void Box_FollowsTheActiveTabsZoomLevel()
    {
        var (vm, _) = TabShowingAnImage();
        var (window, button) = Shown(vm);
        try
        {
            vm.WindowTabs.ActiveTab.CurrentValue.Zoom.SetFitScale(0.49);

            Assert.Equal("49%", button.ZoomPercentBox.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Enter_WithAValidLevel_ZoomsTheViewerToIt()
    {
        var (vm, viewer) = TabShowingAnImage();
        vm.WindowTabs.ActiveTab.CurrentValue.Zoom.SetFitScale(0.5);
        var (window, button) = Shown(vm);
        try
        {
            button.ZoomPercentBox.Text = "200";
            PressEnter(button.ZoomPercentBox);

            Assert.Equal(["ZoomToFactor(4)"], viewer.Calls);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Enter_WithAnInvalidValue_ShowsTheLevelAgainAndDoesNotZoom()
    {
        var (vm, viewer) = TabShowingAnImage();
        vm.WindowTabs.ActiveTab.CurrentValue.Zoom.SetFitScale(0.5);
        var (window, button) = Shown(vm);
        try
        {
            button.ZoomPercentBox.Text = "abc";
            PressEnter(button.ZoomPercentBox);

            Assert.Empty(viewer.Calls);
            Assert.Equal("50%", button.ZoomPercentBox.Text);
        }
        finally
        {
            window.Close();
        }
    }

    private static void PressEnter(Control box) =>
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });

    private static (Window Window, ZoomToolbarButton Button) Shown(MainWindowViewModel vm)
    {
        var button = new ZoomToolbarButton();
        var window = new Window { Content = button, DataContext = vm };
        window.Show();
        return (window, button);
    }

    private static (MainWindowViewModel Vm, RecordingViewer Viewer) TabShowingAnImage()
    {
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

        public bool IsImageTallerThanViewer => false;

        public void ScrollLine(bool down) { }

        public void ScrollToHome() { }

        public void ScrollToEnd() { }

        public void ZoomIn() { }

        public void ZoomOut() { }

        public void ZoomAt(bool zoomIn, Point pointer) { }

        public void ZoomToFactor(double factor, bool showsPreview = true) =>
            Calls.Add($"ZoomToFactor({factor.ToString(CultureInfo.InvariantCulture)})");
    }
}
