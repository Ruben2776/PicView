using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Menus;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class PrintToolbarButton : IconButton
{
    public PrintToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<OpenContextMenu>(this);
    }
}