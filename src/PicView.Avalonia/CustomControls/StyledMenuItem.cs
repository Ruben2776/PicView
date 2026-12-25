using Avalonia.Controls;
using PicView.Avalonia.ColorManagement;

namespace PicView.Avalonia.CustomControls;

public class StyledMenuItem : MenuItem
{
    protected override Type StyleKeyOverride => typeof(MenuItem);
    public StyledMenuItem()
    {
        if (ThemeManager.IsDark)
        {
            Classes.Add("AccentHighLight");
            return;
        }
        Classes.Add("SubtleHighLight");
    }
}
