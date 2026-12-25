using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Win32.Views;

public partial class PrintPreviewWindow : GenericWindow
{
    public PrintPreviewWindow()
    {
        InitializeComponent();
        ThemeManager.ApplyBackdrop(this, PrintPreviewView);
    }
}