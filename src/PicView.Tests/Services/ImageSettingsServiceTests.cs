using Avalonia.Media;
using Avalonia.Media.Imaging;
using PicView.Avalonia.Services;
using PicView.Avalonia.Views.Components;
using PicView.Core.ViewModels;
using PicView.Tests.UI;
using static PicView.Tests.UI.TabViewsHarness;

namespace PicView.Tests.Services;

[Collection("Sequential")]
public class ImageSettingsServiceTests
{
    public ImageSettingsServiceTests()
    {
        SetDefaults();
    }

    [AvaloniaFact]
    public void ApplyScaling_NoMainWindow_DoesNothing()
    {
        var exception = Record.Exception(new ImageSettingsService(new MainWindowOverviewViewModel()).ApplyScaling);

        Assert.Null(exception);
    }

    [AvaloniaFact]
    public void ApplyScaling_ReachesTheViewerOfEveryTabInEveryMainWindow()
        => WithWindow((firstWindow, first, firstTab) => WithWindow((secondWindow, second, secondTab) =>
        {
            var backgroundTab = first.WindowTabs.CreateTab();
            var viewers = new List<ImageViewer>();
            foreach (var tab in new[] { firstTab, backgroundTab, secondTab })
            {
                tab.Display(BitmapModel("a.jpg"));
                viewers.Add(Assert.IsType<ImageViewer>(ViewerOf(tab)));
            }

            Settle(firstWindow);
            Settle(secondWindow);
            var mainWindows = new MainWindowOverviewViewModel();
            mainWindows.MainWindows.Add(first);
            mainWindows.MainWindows.Add(second);
            var service = new ImageSettingsService(mainWindows);

            Settings.ImageScaling.IsScalingSetToNearestNeighbor = true;
            service.ApplyScaling();

            Assert.All(viewers, viewer => Assert.Equal(BitmapInterpolationMode.None, ScalingOf(viewer)));

            Settings.ImageScaling.IsScalingSetToNearestNeighbor = false;
            service.ApplyScaling();

            Assert.All(viewers, viewer => Assert.Equal(BitmapInterpolationMode.HighQuality, ScalingOf(viewer)));
        }));

    private static BitmapInterpolationMode ScalingOf(ImageViewer viewer) =>
        RenderOptions.GetBitmapInterpolationMode(viewer.MainImage);
}
