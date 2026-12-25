using Avalonia;
using Avalonia.Controls;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// A <see cref="DockPanel"/> whose overlay children float over the docked layout without taking space from sibling
/// controls. Used by <see cref="Views.Components.NavigableView"/> so an Auto-hide gallery can sit at any edge over the
/// image without resizing or repositioning it, and without reparenting the gallery view.
/// </summary>
public class GalleryOverlayDockPanel : DockPanel
{
    public static readonly AttachedProperty<bool> IsOverlayProperty =
        AvaloniaProperty.RegisterAttached<GalleryOverlayDockPanel, Control, bool>("IsOverlay");

    static GalleryOverlayDockPanel()
    {
        AffectsParentMeasure<GalleryOverlayDockPanel>(IsOverlayProperty);
        AffectsParentArrange<GalleryOverlayDockPanel>(IsOverlayProperty);
    }

    public static bool GetIsOverlay(Control element) => element.GetValue(IsOverlayProperty);

    public static void SetIsOverlay(Control element, bool value) => element.SetValue(IsOverlayProperty, value);

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!HasOverlayChild())
        {
            return base.MeasureOverride(availableSize);
        }

        var parentWidth = 0d;
        var parentHeight = 0d;
        var accumulatedWidth = 0d;
        var accumulatedHeight = 0d;
        var lastDockedIndex = LastChildFill ? FindLastNonOverlayIndex() : -1;

        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            if (GetIsOverlay(child))
            {
                // Overlay children measure against the full panel bounds and never inflate or shrink siblings
                child.Measure(availableSize);
                continue;
            }

            var remaining = new Size(
                Math.Max(0, availableSize.Width - accumulatedWidth),
                Math.Max(0, availableSize.Height - accumulatedHeight));
            child.Measure(remaining);
            var desired = child.DesiredSize;

            if (i == lastDockedIndex)
            {
                parentWidth = Math.Max(parentWidth, accumulatedWidth + desired.Width);
                parentHeight = Math.Max(parentHeight, accumulatedHeight + desired.Height);
                continue;
            }

            switch (GetDock(child))
            {
                case Dock.Left:
                case Dock.Right:
                    parentHeight = Math.Max(parentHeight, accumulatedHeight + desired.Height);
                    accumulatedWidth += desired.Width;
                    break;
                case Dock.Top:
                case Dock.Bottom:
                    parentWidth = Math.Max(parentWidth, accumulatedWidth + desired.Width);
                    accumulatedHeight += desired.Height;
                    break;
            }
        }

        parentWidth = Math.Max(parentWidth, accumulatedWidth);
        parentHeight = Math.Max(parentHeight, accumulatedHeight);
        return new Size(parentWidth, parentHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (!HasOverlayChild())
        {
            return base.ArrangeOverride(finalSize);
        }

        var accumulatedLeft = 0d;
        var accumulatedTop = 0d;
        var accumulatedRight = 0d;
        var accumulatedBottom = 0d;
        var lastDockedIndex = LastChildFill ? FindLastNonOverlayIndex() : -1;

        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            var desired = child.DesiredSize;

            if (GetIsOverlay(child))
            {
                child.Arrange(OverlayRect(GetDock(child), desired, finalSize));
                continue;
            }

            var rc = new Rect(
                accumulatedLeft,
                accumulatedTop,
                Math.Max(0, finalSize.Width - (accumulatedLeft + accumulatedRight)),
                Math.Max(0, finalSize.Height - (accumulatedTop + accumulatedBottom)));

            if (i != lastDockedIndex)
            {
                switch (GetDock(child))
                {
                    case Dock.Left:
                        accumulatedLeft += desired.Width;
                        rc = rc.WithWidth(desired.Width);
                        break;
                    case Dock.Right:
                        accumulatedRight += desired.Width;
                        rc = rc.WithX(Math.Max(0, finalSize.Width - accumulatedRight)).WithWidth(desired.Width);
                        break;
                    case Dock.Top:
                        accumulatedTop += desired.Height;
                        rc = rc.WithHeight(desired.Height);
                        break;
                    case Dock.Bottom:
                        accumulatedBottom += desired.Height;
                        rc = rc.WithY(Math.Max(0, finalSize.Height - accumulatedBottom)).WithHeight(desired.Height);
                        break;
                }
            }

            child.Arrange(rc);
        }

        return finalSize;
    }

    private bool HasOverlayChild()
    {
        for (var i = 0; i < Children.Count; i++)
        {
            if (GetIsOverlay(Children[i]))
            {
                return true;
            }
        }

        return false;
    }

    private int FindLastNonOverlayIndex()
    {
        for (var i = Children.Count - 1; i >= 0; i--)
        {
            if (!GetIsOverlay(Children[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private static Rect OverlayRect(Dock dock, Size desired, Size finalSize)
    {
        switch (dock)
        {
            case Dock.Top:
            {
                var height = Math.Min(desired.Height, finalSize.Height);
                return new Rect(0, 0, finalSize.Width, height);
            }
            case Dock.Left:
            {
                var width = Math.Min(desired.Width, finalSize.Width);
                return new Rect(0, 0, width, finalSize.Height);
            }
            case Dock.Right:
            {
                var width = Math.Min(desired.Width, finalSize.Width);
                return new Rect(Math.Max(0, finalSize.Width - width), 0, width, finalSize.Height);
            }
            default:
            {
                var height = Math.Min(desired.Height, finalSize.Height);
                return new Rect(0, Math.Max(0, finalSize.Height - height), finalSize.Width, height);
            }
        }
    }
}
