using Avalonia.Controls;

namespace PicView.Avalonia.Views.UC.Menus;

/// <summary>
/// The bottom bar's menu for navigation toolbar buttons; see <see cref="ToolbarContextMenu"/>.
/// </summary>
public partial class NavigationContextMenu : ContextMenu
{
    public NavigationContextMenu()
    {
        InitializeComponent();
    }

    protected override Type StyleKeyOverride => typeof(ContextMenu);
}
