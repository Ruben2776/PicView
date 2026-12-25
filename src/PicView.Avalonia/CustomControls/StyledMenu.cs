using Avalonia.Controls;
using PicView.Avalonia.ColorManagement;

namespace PicView.Avalonia.CustomControls;

public class StyledMenu : Menu
{
    protected override Type StyleKeyOverride => typeof(Menu);
    public StyledMenu()
    {
        if (ThemeManager.IsDark)
        {
            Classes.Add("AccentHighLight");
            return;
        }
        Classes.Add("SubtleHighLight");
    }
}
