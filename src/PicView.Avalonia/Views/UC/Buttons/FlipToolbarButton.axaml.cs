using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Menu;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class FlipToolbarButton : IconButton
{
    public FlipToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<RotationContextMenu>(this);
    }
}