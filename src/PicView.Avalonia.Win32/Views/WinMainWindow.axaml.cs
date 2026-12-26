using Avalonia;
using Avalonia.Controls;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Win32.WindowImpl;
using PicView.Avalonia.Views.Components;
using PicView.Core.Config;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Win32.Views;

public partial class WinMainWindow : MainWindow
{
    public WinMainWindow() : this(null)
    {
    }

    /// <param name="firstTab">A tab moved out of another Main Window, for a window that opens with it.</param>
    public WinMainWindow(TabViewModel? firstTab, WindowSettings? windowSettings = null)
    {
        if (Application.Current!.DataContext is not CoreViewModel core)
        {
            return;
        }

        var mainWindowViewModel = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings, firstTab, windowSettings);
        DataContext = mainWindowViewModel;

        InitializeComponent();
        
        SharedBottomBar = BottomBar;
        ShowTitleBar(CreateTitleBar(mainWindowViewModel.AppSettings.TitlebarStyle));
        SharedMainView = MainView;
        SharedToolDock = ToolDock;
        UIHelper.Initialize(this);
        ArrangedWindowHook.Attach(this);
    }

    protected override Decorator TitleBarHost => TitlebarHost;

    protected override MainTitleBar CreateTitleBar(TitlebarStyle style) =>
        style == TitlebarStyle.Simple ? new SimpleTitleBar() : new CustomTitleBar();

    protected override IWindowProvider CreateWindowProvider() => new Win32WindowProvider();
}
