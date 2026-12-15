using Avalonia.Controls;

namespace PicView.Avalonia.Views.Menu;

/// <summary>
/// The bottom bar's menu for tool and settings toolbar buttons; see <see cref="ToolbarContextMenu"/>.
/// </summary>
public partial class SettingsContextMenu : ContextMenu
{
    public SettingsContextMenu()
    {
        InitializeComponent();
    }

    protected override Type StyleKeyOverride => typeof(ContextMenu);
}
