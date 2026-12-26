using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Core.Gallery;
using GalleryDockPreview = PicView.Avalonia.Views.UC.Previews.GalleryDockPreview;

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

    [AvaloniaFact]
    public void Icon_ReplacesTheLogo_AndNullBringsItBack()
    {
        var preview = new GalleryDockPreview();
        var logo = preview.FindControl<Image>("Logo")!;
        var startUpLogo = logo.Source;
        var icon = new DrawingImage();

        preview.Icon = icon;
        Assert.Same(icon, logo.Source);

        preview.Icon = null;
        Assert.Same(startUpLogo, logo.Source);
    }

    [AvaloniaFact]
    public void IconSize_SizesThePicture_AndByDefaultItFillsTheWindowContent()
    {
        var preview = new GalleryDockPreview();
        var box = preview.FindControl<Viewbox>("IconBox")!;
        Assert.True(double.IsNaN(box.Width));
        Assert.True(double.IsNaN(box.Height));

        preview.IconSize = 26;
        Assert.Equal(26, box.Width);
        Assert.Equal(26, box.Height);

        preview.IconSize = double.NaN;
        Assert.True(double.IsNaN(box.Width));
    }

    [AvaloniaFact]
    public void Strip_LineIsOnTheEdgeFacingTheWindowContent()
    {
        foreach (var (position, line) in new[]
                 {
                     (GalleryDockPosition.Bottom, new Thickness(0, 1, 0, 0)),
                     (GalleryDockPosition.Top, new Thickness(0, 0, 0, 1)),
                     (GalleryDockPosition.Left, new Thickness(0, 0, 1, 0)),
                     (GalleryDockPosition.Right, new Thickness(1, 0, 0, 0))
                 })
        {
            var preview = new GalleryDockPreview { Position = position };
            var window = new Window { Content = preview };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                Assert.Equal(line, preview.FindControl<Border>("Strip")!.BorderThickness);
            }
            finally
            {
                window.Close();
            }
        }
    }

    [AvaloniaFact]
    public void Strip_ChangingThePosition_MovesTheLine()
    {
        var preview = new GalleryDockPreview { Position = GalleryDockPosition.Bottom };
        var window = new Window { Content = preview };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            preview.Position = GalleryDockPosition.Left;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(new Thickness(0, 0, 1, 0), preview.FindControl<Border>("Strip")!.BorderThickness);
        }
        finally
        {
            window.Close();
        }
    }
}
