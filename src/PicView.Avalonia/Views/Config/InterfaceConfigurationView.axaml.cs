using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.UC.PopUps;

namespace PicView.Avalonia.Views.Config;

public partial class InterfaceConfigurationView : UserControl
{
    public InterfaceConfigurationView()
    {
        InitializeComponent();
        CustomizeToolbarButton.Click += CustomizeToolbarButton_OnClick;
    }
    
    private static void CustomizeToolbarButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!Settings.UIProperties.ShowBottomNavBar || 
            Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime 
                { MainWindow: MainWindow window })
        {
            return;
        }
        
        if (window.UIHelper.GetMainView?.MainPanel is not { } mainPanel)
        {
            return;
        }

        window.Activate();
        
        if (mainPanel.Children.OfType<ToolbarButtonPickerDialog>().Any())
        {
            window.SharedBottomBar.Controller.Pulse();
            return;
        }
        
        mainPanel.Children.Add(new ToolbarButtonPickerDialog());
    }
}
