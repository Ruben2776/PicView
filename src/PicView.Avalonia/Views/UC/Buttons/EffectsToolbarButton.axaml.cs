using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Menu;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class EffectsToolbarButton : IconButton
{
    public EffectsToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<SettingsContextMenu>(this);
    }
}