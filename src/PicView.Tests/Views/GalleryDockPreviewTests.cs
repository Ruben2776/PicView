using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Core.Gallery;

namespace PicView.Tests.Views;

/// <summary>
/// The mini window that shows where a gallery dock position puts the docked gallery: a strip of dots along that edge.
/// </summary>
[Collection("Sequential")]
public class GalleryDockPreviewTests
{
    [AvaloniaFact]
    public void Position_PutsStripOnThatEdge()
    {
        foreach (var (position, dock, orientation) in new[]
                 {
                     (GalleryDockPosition.Bottom, Dock.Bottom, Orientation.Horizontal),
                     (GalleryDockPosition.Top, Dock.Top, Orientation.Horizontal),
                     (GalleryDockPosition.Left, Dock.Left, Orientation.Vertical),
                     (GalleryDockPosition.Right, Dock.Right, Orientation.Vertical)
                 })
        {
            var preview = new GalleryDockPreview { Position = position };
            Assert.Equal(dock, DockPanel.GetDock(preview.FindControl<Border>("Strip")!));
            Assert.Equal(orientation, preview.FindControl<GalleryDockDots>("Dots")!.Orientation);
        }
    }

    [AvaloniaFact]
    public void Preview_BackgroundResolves()
    {
        var preview = new GalleryDockPreview();
        var window = new Window { Content = preview };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.NotNull(preview.FindControl<Border>("Frame")!.Background);
            Assert.NotNull(preview.FindControl<Image>("Logo")!.Source);
        }
        finally
        {
            window.Close();
        }
    }
}
