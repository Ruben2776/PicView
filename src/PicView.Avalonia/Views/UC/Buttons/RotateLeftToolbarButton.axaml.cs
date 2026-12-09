using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Menus;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class RotateLeftToolbarButton : IconButton
{
    public RotateLeftToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<RotationContextMenu>(this);
    }
}