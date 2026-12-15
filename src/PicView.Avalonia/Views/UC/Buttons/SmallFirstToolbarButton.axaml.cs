using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Menu;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class SmallFirstToolbarButton : IconButton
{
    public SmallFirstToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<NavigationContextMenu>(this);
    }
}