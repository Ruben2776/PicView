using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Linux.Views;

public partial class BatchResizeWindow : GenericWindow
{
    public BatchResizeWindow()
    {
        InitializeComponent();
        ThemeManager.ApplyBackdrop(this, ParentBorder);
        WindowEdgeResizing.Attach(this);
    }
}