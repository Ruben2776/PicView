using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Menus;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class RotateRightToolbarButton : IconButton
{
    public RotateRightToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<RotationContextMenu>(this);
    }
}