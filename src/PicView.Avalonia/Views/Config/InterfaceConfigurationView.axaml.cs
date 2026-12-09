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
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime 
                { MainWindow: MainWindow window })
        {
            return;
        }

        if (window.UIHelper.GetMainView?.MainPanel is not { } mainPanel ||
            mainPanel.Children.OfType<ToolbarButtonPickerDialog>().Any())
        {
            return;
        }
        mainPanel.Children.Add(new ToolbarButtonPickerDialog());
        window.Activate();
    }
}
