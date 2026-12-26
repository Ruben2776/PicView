using Avalonia;
using Avalonia.Controls;
using PicView.Core.Gallery;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// Docks the gallery, comparison bar and viewer in that order. With auto-hide the bar keeps its own
/// edge and the gallery overlays the remaining viewer area. The gallery stays in the same visual tree.
/// </summary>
public sealed class GalleryDockPanel : DockPanel
{
    // The three direct children of NavigableView's GalleryLayout, in docking order.
    private Control Gallery => Children[0];
    private Control Bar => Children[1];
    private Control Viewer => Children[2];

    internal bool OverlaysViewer
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!OverlaysViewer)
        {
            return base.MeasureOverride(availableSize);
        }

        Bar.Measure(availableSize);
        var inset = BarInset();
        var viewerSize = availableSize.Deflate(inset);
        Gallery.Measure(viewerSize);
        Viewer.Measure(viewerSize);
        var desired = Viewer.DesiredSize.Inflate(inset);
        return new Size(Math.Max(desired.Width, Bar.DesiredSize.Width), Math.Max(desired.Height, Bar.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (!OverlaysViewer)
        {
            return base.ArrangeOverride(finalSize);
        }

        var bounds = new Rect(finalSize);
        ArrangeAtEdge(Bar, bounds);
        var viewer = bounds.Deflate(BarInset());
        Viewer.Arrange(viewer);
        ArrangeAtEdge(Gallery, viewer);
        return finalSize;
    }

    internal static Thickness OverlayInset(GalleryAppearance gallery) =>
        gallery.IsOverlay ? DockInset(GalleryDock(gallery.Dock), gallery.Extent) : default;

    internal static Dock GalleryDock(GalleryDockPosition dock) => dock switch
    {
        GalleryDockPosition.Top => Dock.Top,
        GalleryDockPosition.Left => Dock.Left,
        GalleryDockPosition.Right => Dock.Right,
        _ => Dock.Bottom
    };

    private Thickness BarInset()
    {
        var dock = GetDock(Bar);
        return DockInset(dock, dock is Dock.Left or Dock.Right ? Bar.DesiredSize.Width : Bar.DesiredSize.Height);
    }

    private static Thickness DockInset(Dock dock, double extent) => dock switch
    {
        Dock.Left => new Thickness(extent, 0, 0, 0),
        Dock.Top => new Thickness(0, extent, 0, 0),
        Dock.Right => new Thickness(0, 0, extent, 0),
        _ => new Thickness(0, 0, 0, extent)
    };

    private static void ArrangeAtEdge(Control child, Rect bounds)
    {
        var width = Math.Min(child.DesiredSize.Width, bounds.Width);
        var height = Math.Min(child.DesiredSize.Height, bounds.Height);
        child.Arrange(GetDock(child) switch
        {
            Dock.Left => new Rect(bounds.X, bounds.Y, width, bounds.Height),
            Dock.Top => new Rect(bounds.X, bounds.Y, bounds.Width, height),
            Dock.Right => new Rect(bounds.Right - width, bounds.Y, width, bounds.Height),
            _ => new Rect(bounds.X, bounds.Bottom - height, bounds.Width, height)
        });
    }
}
