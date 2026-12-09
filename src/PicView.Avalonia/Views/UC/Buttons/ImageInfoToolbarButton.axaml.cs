using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.Menus;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class ImageInfoToolbarButton : IconButton
{
    public ImageInfoToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<SettingsContextMenu>(this);
    }
}