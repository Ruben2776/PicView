using Avalonia.Controls;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Win32.Views;

public partial class CropWindow : GenericWindow, IToolWindowShell
{
    public CropWindow(MainWindowViewModel vm)
    {
        DataContext = vm;
        InitializeComponent();
        WindowMenuButton.Click += (_, _) => ToolView?.ContextMenu?.Open();
        ThemeManager.ApplyBackdrop(this, ToolHost);
    }

    public Control? ToolView
    {
        get => ToolHost.Child;
        set => ToolHost.Child = value;
    }
}
