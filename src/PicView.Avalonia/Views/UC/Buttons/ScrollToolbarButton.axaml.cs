using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Menu;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class ScrollToolbarButton : ToggleIconButton
{
    public ScrollToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<SettingsContextMenu>(this);
    }
}