using Avalonia.Controls;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.MacOS.Views;

public partial class SingleImageResizeWindow : GenericWindow, IToolWindowShell
{
    public SingleImageResizeWindow(MainWindowViewModel vm)
    {
        DataContext = vm;
        InitializeComponent();
        ThemeManager.ApplyBackdrop(this, ToolHost);
    }

    public Control? ToolView
    {
        get => ToolHost.Child;
        set => ToolHost.Child = value;
    }
}
