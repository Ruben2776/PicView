using Avalonia.Controls;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.MacOS.Views;

public partial class ImageInfoWindow : GenericWindow, IToolWindowShell
{
    public ImageInfoWindow(MainWindowViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
        ThemeManager.ApplyBackdrop(this, ToolHost);
    }

    public Control? ToolView
    {
        get => ToolHost.Child;
        set => ToolHost.Child = value;
    }
}