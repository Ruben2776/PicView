using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Views.UC.Buttons;

/// <summary>
/// Not a button to press: on the bottom bar it takes all the room the other buttons leave, so the buttons before it
/// sit at the left edge and the buttons after it at the right edge. It is only drawn while the bar is edited, so it
/// can be dragged; otherwise it is empty bar, and a press on it moves the window like the rest of the bar.
/// </summary>
public partial class DividerToolbarButton : IconButton
{
    public DividerToolbarButton()
    {
        InitializeComponent();
    }
}
