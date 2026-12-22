using Avalonia.Controls;
using Avalonia.Interactivity;
using PicView.Avalonia.Controllers;

namespace PicView.Avalonia.Views.Main;

public partial class ImageInfoView : UserControl
{
    public ImageInfoViewController? Controller;

    /// <summary>
    /// Asks the tool to close, as Close in the menu does. Set by the tool that shows the view, since the window the view
    /// is in is the Main Window while it is Docked.
    /// </summary>
    public Action? CloseRequested { get; set; }

    public ImageInfoView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }
    
    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        Controller = new ImageInfoViewController(this);
        Controller.Initialize();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        Controller?.Dispose();
        Controller = null;
    }
}

