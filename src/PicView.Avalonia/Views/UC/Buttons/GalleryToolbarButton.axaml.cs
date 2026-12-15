using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Menu;

namespace PicView.Avalonia.Views.UC.Buttons;

public partial class GalleryToolbarButton : IconButton
{
    public GalleryToolbarButton()
    {
        InitializeComponent();
        ToolbarContextMenu.Use<SettingsContextMenu>(this);
    }
}