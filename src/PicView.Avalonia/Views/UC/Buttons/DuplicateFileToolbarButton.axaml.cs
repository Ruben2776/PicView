using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Menus;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class DuplicateFileToolbarButton : IconButton
{
    public DuplicateFileToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<OpenContextMenu>(this);
    }
}