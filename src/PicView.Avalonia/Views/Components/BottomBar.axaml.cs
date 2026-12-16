using Avalonia.Controls;
using PicView.Avalonia.Controllers;

namespace PicView.Avalonia.Views.Components;

public partial class BottomBar : UserControl, IDisposable
{
    /// <summary>
    /// Made with the bar, since its buttons are laid out and edited before it is loaded.
    /// </summary>
    public BottomBarController Controller { get; }

    public BottomBar()
    {
        InitializeComponent();
        Controller = new BottomBarController(this);
        Controller.Initialize();
    }

    public void Dispose()
    {
        Controller.Dispose();
        GC.SuppressFinalize(this);
    }
}
