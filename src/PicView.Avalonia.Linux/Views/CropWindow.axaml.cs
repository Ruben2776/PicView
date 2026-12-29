using Avalonia.Controls;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Linux.Views;

public partial class CropWindow : GenericWindow, IToolWindowShell
{
    public CropWindow(MainWindowViewModel vm)
    {
        DataContext = vm;
        InitializeComponent();
        ThemeManager.ApplyBackdrop(this, ParentBorder);
        WindowMenuButton.Click += (_, _) => ToolView?.ContextMenu?.Open();
    }

    public Control? ToolView
    {
        get => ToolHost.Child;
        set => ToolHost.Child = value;
    }
}
