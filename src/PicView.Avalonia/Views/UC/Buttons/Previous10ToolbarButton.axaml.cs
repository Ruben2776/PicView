using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Menus;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class Previous10ToolbarButton : TextIconButton
{
    public Previous10ToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<NavigationContextMenu>(this);
    }
}