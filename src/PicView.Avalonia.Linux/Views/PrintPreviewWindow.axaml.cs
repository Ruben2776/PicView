using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Linux.Views;

public partial class PrintPreviewWindow : GenericWindow
{
    public PrintPreviewWindow()
    {
        InitializeComponent();
        ThemeManager.ApplyBackdrop(this, ParentBorder);
        WindowEdgeResizing.Attach(this);
    }
}