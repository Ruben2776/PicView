using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Menus;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class SaveAsToolbarButton : IconButton
{
    public SaveAsToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<OpenContextMenu>(this);
    }
}