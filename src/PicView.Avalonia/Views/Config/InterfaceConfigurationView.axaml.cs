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
        if (Application.Current.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime 
                { MainWindow: MainWindow window } || !window.ViewModel.WindowSettings.ShowBottomBar.Value)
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
