using Avalonia;
using Avalonia.Controls;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// Centers the buttons across the entire bar until they reach the resize grip.
/// The right margin reserves the grip. The matching space on the left can be reclaimed.
/// </summary>
public sealed class ToolbarHostPanel : Panel
{
    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in Children)
        {
            if (child is ResponsiveToolbarPanel)
            {
                var width = Math.Min(child.DesiredSize.Width, finalSize.Width);
                var free = finalSize.Width - width;
                var left = Math.Min(free, (free + Margin.Right) / 2);
                child.Arrange(new Rect(left, 0, width, finalSize.Height));
            }
            else
            {
                child.Arrange(new Rect(finalSize));
            }
        }

        return finalSize;
    }
}
