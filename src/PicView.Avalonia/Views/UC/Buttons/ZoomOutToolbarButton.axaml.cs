using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Menu;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class ZoomOutToolbarButton : IconButton
{
    public ZoomOutToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<RotationContextMenu>(this);
    }
}