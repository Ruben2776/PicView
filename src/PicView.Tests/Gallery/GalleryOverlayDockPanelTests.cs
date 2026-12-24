using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;

namespace PicView.Tests.Gallery;

[Collection("Sequential")]
public class GalleryOverlayDockPanelTests
{
    private const double WindowWidth = 800;
    private const double WindowHeight = 600;
    private const double GalleryExtent = 120;

    private static (Window Window, GalleryOverlayDockPanel Panel, Border Gallery, Border Bar, Border Content)
        CreateHost(Dock galleryDock, bool isOverlay, bool showBar = false, Dock barDock = Dock.Top)
    {
        var panel = new GalleryOverlayDockPanel { LastChildFill = true };

        var gallery = new Border
        {
            Width = galleryDock is Dock.Left or Dock.Right ? GalleryExtent : double.NaN,
            Height = galleryDock is Dock.Top or Dock.Bottom ? GalleryExtent : double.NaN,
            ZIndex = 1
        };
        DockPanel.SetDock(gallery, galleryDock);
        GalleryOverlayDockPanel.SetIsOverlay(gallery, isOverlay);

        var bar = new Border
        {
            IsVisible = showBar,
            Width = showBar && barDock is Dock.Left or Dock.Right ? 40 : double.NaN,
            Height = showBar && barDock is Dock.Top or Dock.Bottom ? 40 : double.NaN
        };
        DockPanel.SetDock(bar, barDock);

        var content = new Border();

        panel.Children.Add(gallery);
        panel.Children.Add(bar);
        panel.Children.Add(content);

        var window = new Window
        {
            Width = WindowWidth,
            Height = WindowHeight,
            Content = panel
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        return (window, panel, gallery, bar, content);
    }

    [AvaloniaTheory]
    [InlineData(Dock.Bottom, 0, 0, WindowWidth, WindowHeight - GalleryExtent)]
    [InlineData(Dock.Top, 0, GalleryExtent, WindowWidth, WindowHeight - GalleryExtent)]
    [InlineData(Dock.Left, GalleryExtent, 0, WindowWidth - GalleryExtent, WindowHeight)]
    [InlineData(Dock.Right, 0, 0, WindowWidth - GalleryExtent, WindowHeight)]
    public void Arrange_NonOverlayDocked_ShrinksContentOnDockedEdge(
        Dock dock, double expectedX, double expectedY, double expectedWidth, double expectedHeight)
    {
        var (window, _, _, _, content) = CreateHost(dock, isOverlay: false);
        try
        {
            Assert.Equal(new Rect(expectedX, expectedY, expectedWidth, expectedHeight), content.Bounds);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(Dock.Bottom, 0, WindowHeight - GalleryExtent, WindowWidth, GalleryExtent)]
    [InlineData(Dock.Top, 0, 0, WindowWidth, GalleryExtent)]
    [InlineData(Dock.Left, 0, 0, GalleryExtent, WindowHeight)]
    [InlineData(Dock.Right, WindowWidth - GalleryExtent, 0, GalleryExtent, WindowHeight)]
    public void Arrange_OverlayDocked_LeavesContentFullSizeAndSnapsOverlayToEdge(
        Dock dock, double overlayX, double overlayY, double overlayWidth, double overlayHeight)
    {
        var (window, _, gallery, _, content) = CreateHost(dock, isOverlay: true);
        try
        {
            Assert.Equal(new Rect(0, 0, WindowWidth, WindowHeight), content.Bounds);
            Assert.Equal(new Rect(overlayX, overlayY, overlayWidth, overlayHeight), gallery.Bounds);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Arrange_OverlayWithDockedBar_ShrinksContentOnlyForBar()
    {
        var (window, _, gallery, bar, content) =
            CreateHost(Dock.Bottom, isOverlay: true, showBar: true, barDock: Dock.Top);
        try
        {
            Assert.Equal(new Rect(0, 0, WindowWidth, 40), bar.Bounds);
            Assert.Equal(new Rect(0, 40, WindowWidth, WindowHeight - 40), content.Bounds);
            Assert.Equal(new Rect(0, WindowHeight - GalleryExtent, WindowWidth, GalleryExtent), gallery.Bounds);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ToggleIsOverlay_UpdatesContentBoundsWithoutReparentingGallery()
    {
        var (window, panel, gallery, _, content) = CreateHost(Dock.Bottom, isOverlay: false);
        try
        {
            Assert.Equal(new Rect(0, 0, WindowWidth, WindowHeight - GalleryExtent), content.Bounds);

            GalleryOverlayDockPanel.SetIsOverlay(gallery, true);
            Dispatcher.UIThread.RunJobs();

            Assert.Same(panel, gallery.Parent);
            Assert.Equal(new Rect(0, 0, WindowWidth, WindowHeight), content.Bounds);
            Assert.Equal(new Rect(0, WindowHeight - GalleryExtent, WindowWidth, GalleryExtent), gallery.Bounds);

            GalleryOverlayDockPanel.SetIsOverlay(gallery, false);
            Dispatcher.UIThread.RunJobs();

            Assert.Same(panel, gallery.Parent);
            Assert.Equal(new Rect(0, 0, WindowWidth, WindowHeight - GalleryExtent), content.Bounds);
        }
        finally
        {
            window.Close();
        }
    }
}
