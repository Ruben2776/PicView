using System.Diagnostics;
using Avalonia;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Linux.WindowImpl;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Linux.Views;

public partial class LinuxMainWindow : MainWindow
{
    public LinuxMainWindow() : this(null)
    {
    }

    /// <param name="firstTab">A tab moved out of another Main Window, for a window that opens with it.</param>
    public LinuxMainWindow(TabViewModel? firstTab, WindowSettings? windowSettings = null)
    {
        if (Application.Current!.DataContext is not CoreViewModel core)
        {
            return;
        }

        Debug.Assert(core.GlobalSettings != null);
        var mainWindowViewModel = new MainWindowViewModel(core, core.Translation, core.GlobalSettings, core.GallerySettings, firstTab, windowSettings);
        DataContext = mainWindowViewModel;

        InitializeComponent();
        
        SharedBottomBar = BottomBar;
        SharedTitleBar = Titlebar;
        SharedMainView = MainView;
        SharedToolDock = ToolDock;
        UIHelper.Initialize(this);
    }

    protected override IWindowProvider CreateWindowProvider() => new LinuxWindowProvider();
}
