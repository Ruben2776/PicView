using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Menus;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class CopyImageToolbarButton : IconButton
{
    public CopyImageToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<OpenContextMenu>(this);
    }
}