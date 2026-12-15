using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Menu;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class SaveAsPdfToolbarButton : IconButton
{
    public SaveAsPdfToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<OpenContextMenu>(this);
    }
}