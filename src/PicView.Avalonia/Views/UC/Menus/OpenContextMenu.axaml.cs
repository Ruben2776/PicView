using Avalonia.Controls;

namespace PicView.Avalonia.Views.UC.Menus;

/// <summary>
/// The bottom bar's menu for file related toolbar buttons; see <see cref="ToolbarContextMenu"/>.
/// </summary>
public partial class OpenContextMenu : ContextMenu
{
    public OpenContextMenu()
    {
        InitializeComponent();
    }

    protected override Type StyleKeyOverride => typeof(ContextMenu);
}
