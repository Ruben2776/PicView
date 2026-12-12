using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Menus;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class Previous100ToolbarButton : TextIconButton
{
    public Previous100ToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<NavigationContextMenu>(this);
    }
}