using Avalonia;
using Avalonia.Controls;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.MacOS.WindowImpl;
using PicView.Core.Config;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.MacOS.Views;

public partial class MacMainWindow : MainWindow
{
    public MacMainWindow() : this(null)
    {
    }

    /// <param name="firstTab">A tab moved out of another Main Window, for a window that opens with it.</param>
    public MacMainWindow(CoreViewModel? core, TabViewModel? firstTab = null, WindowSettings? windowSettings = null)
    {
        core ??= Application.Current.DataContext as CoreViewModel;
        if (core is null)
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
    }

    protected override Decorator TitleBarHost => TitlebarHost;

    protected override MainTitleBar CreateTitleBar(TitlebarStyle style) =>
        style == TitlebarStyle.Simple ? new MacOSSimpleTitlebar() : new MacOSTitlebar();

    protected override IWindowProvider CreateWindowProvider() => new MacWindowProvider();
}
