using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using ImageMagick;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Functions;
using PicView.Avalonia.Services;
using PicView.Avalonia.Views.Main;
using PicView.Core.Config;
using PicView.Core.ImageDecoding;
using PicView.Core.Keybindings;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ToolWindows;
using PicView.Core.ViewModels;
using PicView.Tests.UI;
using PicView.Tests.WindowBehavior;

namespace PicView.Tests.Resizing;

/// <summary>
/// The Resize tool as a Main Window opens it.
/// </summary>
[Collection("Sequential")]
public class ResizeToolTests : IDisposable
{
    // Closing the tool saves where it was
    private readonly ConfigFileBackup _configBackup = new(new ResizeWindowConfig());

    public ResizeToolTests()
    {
        SetDefaults();
        TranslationManager.Init();
    }

    public void Dispose() => _configBackup.Dispose();

    [AvaloniaFact]
    public Task Open_AnotherTabBecomesActive_ShowsItsSize() =>
        WithResizeAsync(async (window, vm, tab) =>
        {
            tab.Display(BitmapModel(8, 4));
            await window.MainWindowInitializer.ShowSingleImageResizeWindow();
            TabViewsHarness.Settle(window);
            var view = Assert.IsType<SingleImageResizeView>(
                window.MainWindowInitializer.ToolWindows.ViewOf(SecondaryWindowKind.SingleImageResize));
            var width = view.FindControl<TextBox>("PixelWidthTextBox")!;
            Assert.Equal("8", width.Text);

            var other = vm.WindowTabs.CreateTab();
            TabViewsHarness.Settle(window);
            Assert.True(string.IsNullOrEmpty(width.Text));
            Assert.False(width.IsEffectivelyEnabled);
            Assert.False(view.FindControl<Control>("SaveButton")!.IsEffectivelyEnabled);

            other.Display(BitmapModel(2, 3));
            TabViewsHarness.Settle(window);
            Assert.Equal("2", width.Text);
            Assert.True(width.IsEffectivelyEnabled);
            Assert.True(view.FindControl<Control>("SaveButton")!.IsEffectivelyEnabled);
        });

    [AvaloniaFact]
    public Task Close_ReleasesItsViewModel_AndOpensAgainWithANewOne() =>
        WithResizeAsync(async (window, vm, tab) =>
        {
            tab.Display(BitmapModel(8, 4));
            await window.MainWindowInitializer.ShowSingleImageResizeWindow();
            var first = vm.ResizeImageViewModel!;

            await window.MainWindowInitializer.ToolWindows.CloseAsync(SecondaryWindowKind.SingleImageResize);

            Assert.True(first.DesiredPixelWidth.IsDisposed);
            Assert.Null(vm.ResizeImageViewModel);

            await window.MainWindowInitializer.ShowSingleImageResizeWindow(toConvert: true);
            TabViewsHarness.Settle(window);
            Assert.NotSame(first, vm.ResizeImageViewModel);
            Assert.True(vm.ResizeImageViewModel!.IsNoResize.Value);
            Assert.False(vm.ResizeImageViewModel.ShowReset.Value);
        });

    [AvaloniaTheory]
    [InlineData(Actions.ResizeWindow)]
    [InlineData(Actions.ResizeImage)]
    public Task ResizeAction_SideBySide_OpensOnlyOnceItIsOff(string action) =>
        WithResizeAsync(async (window, vm, tab) =>
        {
            tab.Display(BitmapModel(8, 4));
            var tools = window.MainWindowInitializer.ToolWindows;
            var actions = new FunctionsMapper(vm, window);

            vm.WindowSettings.IsSideBySide.Value = true;
            await actions.Run(action);
            TabViewsHarness.Settle(window);
            Assert.False(tools.IsOpen(SecondaryWindowKind.SingleImageResize));

            vm.WindowSettings.IsSideBySide.Value = false;
            await actions.Run(action);
            TabViewsHarness.Settle(window);
            Assert.True(tools.IsOpen(SecondaryWindowKind.SingleImageResize));
        });

    [AvaloniaTheory]
    [InlineData(ToolWindowMode.Windowed, false)]
    [InlineData(ToolWindowMode.Docked, true)]
    public Task Save_StaysOpenOnlyWhenDocked(ToolWindowMode mode, bool staysOpen) =>
        WithResizeAsync(async (window, vm, tab) =>
        {
            var path = Path.Combine(Path.GetTempPath(), "PicViewResizeTool_" + Guid.NewGuid() + ".png");
            using (var image = new MagickImage(MagickColors.Red, 8, 4))
            {
                await image.WriteAsync(path, TestContext.Current.CancellationToken);
            }

            try
            {
                var model = BitmapModel(8, 4);
                model.FileInfo = new FileInfo(path);
                tab.Display(model);
                var tools = window.MainWindowInitializer.ToolWindows;
                await window.MainWindowInitializer.ShowSingleImageResizeWindow();
                await tools.ChangeStateAsync(SecondaryWindowKind.SingleImageResize, mode, ToolWindowEdge.Left);
                TabViewsHarness.Settle(window);
                vm.ResizeImageViewModel!.DesiredPixelWidth.Value = "4";

                await vm.ResizeImageViewModel.SaveImage();
                TabViewsHarness.Settle(window);

                Assert.Equal(4u, new MagickImageInfo(path).Width);
                Assert.Equal(staysOpen, tools.IsOpen(SecondaryWindowKind.SingleImageResize));
            }
            finally
            {
                File.Delete(path);
            }
        });

    // A Main Window that can dock a tool
    private static Task WithResizeAsync(Func<TestMainWindow, MainWindowViewModel, TabViewModel, Task> test) =>
        TabViewsHarness.WithWindowAsync((window, vm, tab) =>
        {
            window.ViewModel = vm;
            var dock = new ToolWindowDock();
            dock.Children.Add(new Border());
            window.Content = dock;
            window.SharedToolDock = dock;
            TabViewsHarness.Settle(window);
            return test(window, vm, tab);
        });

    private static ImageModel BitmapModel(int width, int height) => new()
    {
        Image = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96)),
        PixelWidth = (uint)width,
        PixelHeight = (uint)height,
        ImageType = ImageType.Bitmap
    };
}
