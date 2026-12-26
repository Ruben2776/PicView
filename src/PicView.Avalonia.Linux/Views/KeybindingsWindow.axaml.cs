using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Linux.Views;

public partial class KeybindingsWindow : GenericWindow
{
    public KeybindingsWindow()
    {
        InitializeComponent();
        ThemeManager.ApplyBackdrop(this, ParentBorder);
        WindowEdgeResizing.Attach(this);
        KeyDown += (_, e) => KeybindingsView.Controller?.HandleKeyPressed(e);
    }
}