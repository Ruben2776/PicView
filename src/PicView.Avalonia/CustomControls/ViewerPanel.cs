using Avalonia;
using Avalonia.Controls;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// The first child is the viewer. Keep the controls over it clear of the gallery during arrangement only.
/// Adding that space during measurement would make AutoFit grow the window for a small image.
/// </summary>
public sealed class ViewerPanel : Panel
{
    internal Thickness OverlayInset
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            InvalidateArrange();
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var viewer = new Rect(finalSize);
        var controls = viewer.Deflate(OverlayInset);
        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].Arrange(i == 0 ? viewer : controls);
        }

        return finalSize;
    }
}
