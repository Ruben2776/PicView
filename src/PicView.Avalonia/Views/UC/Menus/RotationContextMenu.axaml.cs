using Avalonia.Controls;

namespace PicView.Avalonia.Views.UC.Menus;

/// <summary>
/// The bottom bar's menu for zoom and rotation toolbar buttons; see <see cref="ToolbarContextMenu"/>.
/// </summary>
public partial class RotationContextMenu : ContextMenu
{
    public RotationContextMenu()
    {
        InitializeComponent();
    }

    protected override Type StyleKeyOverride => typeof(ContextMenu);
}
