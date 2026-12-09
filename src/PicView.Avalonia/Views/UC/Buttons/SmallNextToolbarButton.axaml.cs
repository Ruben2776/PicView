using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Menus;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class SmallNextToolbarButton : IconButton
{
    public SmallNextToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<NavigationContextMenu>(this);
    }
}