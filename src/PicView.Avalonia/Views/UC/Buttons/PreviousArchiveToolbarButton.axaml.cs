using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Menu;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class PreviousArchiveToolbarButton : TextIconButton
{
    public PreviousArchiveToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<NavigationContextMenu>(this);
    }
}