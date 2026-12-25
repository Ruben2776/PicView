using PicView.Avalonia.CustomControls;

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
    }
}
