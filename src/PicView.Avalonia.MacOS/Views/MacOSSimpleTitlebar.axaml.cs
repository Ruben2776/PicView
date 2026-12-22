using Avalonia;
using Avalonia.Media;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.UI;

namespace PicView.Avalonia.MacOS.Views;

/// <summary>
/// The simple titlebar of macOS: room for the system's window buttons and the title centered across the bar, with
/// no search, new-tab or drop-down button.
/// </summary>
public partial class MacOSSimpleTitlebar : MainTitleBar
{
    public MacOSSimpleTitlebar()
    {
        InitializeComponent();
        IsSimple = true;
        SharedEditableTitlebar = EditableTitlebar;

        Loaded += (_, _) =>
        {
            if (!Settings.Theme.GlassTheme)
            {
                return;
            }

            // As the standard macOS titlebar dresses its rename box in the glass theme
            TopWindowBorder.Background = Brushes.Transparent;
            EditableTitlebar.BorderThickness = new Thickness(0);
            EditableTitlebar.Foreground = UIHelper.GetBrush("SecondaryTextColor");
        };
    }
}
