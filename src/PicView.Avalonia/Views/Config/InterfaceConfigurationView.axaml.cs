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

    /// <summary>
    /// Opens the toolbar button picker in every open Main Window, since the toolbar is customized for all of them.
    /// </summary>
    private static void CustomizeToolbarButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        foreach (var window in desktop.Windows.OfType<MainWindow>())
        {
            // A window without its main view, as in a headless test, has nowhere to show the dialog
            if (window.UIHelper.GetMainView?.MainPanel is not { } mainPanel ||
                mainPanel.Children.OfType<ToolbarButtonPickerDialog>().Any())
            {
                continue;
            }

            // One dialog for each window: a control has a single parent
            mainPanel.Children.Add(new ToolbarButtonPickerDialog());
        }
    }
}
