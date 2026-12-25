using Avalonia.Controls;
using Avalonia.LogicalTree;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Win32.Views;

public partial class ImageInfoWindow : GenericWindow, IToolWindowShell, IDisposable
{
    private readonly CompositeDisposable _disposables = new();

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
    
    public void Dispose()
    {
        Disposable.Dispose(_disposables);
        GC.SuppressFinalize(this);
    }

    protected override void OnDetachedFromLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        Disposable.Dispose(_disposables);
        base.OnDetachedFromLogicalTree(e);
    }
}