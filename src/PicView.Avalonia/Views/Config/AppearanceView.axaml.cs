using Avalonia.Controls;
using PicView.Avalonia.ColorManagement;
using PicView.Core.ColorHandling;

namespace PicView.Avalonia.Views.Config;

public partial class AppearanceView : UserControl
{
    public AppearanceView()
    {
        InitializeComponent();
        CheckerboardButton.Background = BackgroundManager.CreateCheckerboardBrush(default, default,10);
        CheckerboardAltButton.Background = BackgroundManager.CreateCheckerboardBrushAlt(25);
        if (!WindowBackdrops.IsMicaSupported)
        {
            // Hiding it is not enough: the list makes all its entries visible when it opens. It is the last one, so the
            // others keep their index
            WindowBackdropBox.Items.Remove(BackdropMicaBox);
        }
    }
}