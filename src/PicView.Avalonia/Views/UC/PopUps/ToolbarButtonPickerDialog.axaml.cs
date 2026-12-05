using Avalonia.Interactivity;
using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Views.UC.PopUps;

public partial class ToolbarButtonPickerDialog : AnimatedPopUp
{
    public ToolbarButtonPickerDialog()
    {
        InitializeComponent();
    }
    
    private void CloseMenu(object? sender, RoutedEventArgs e)
    {
        _ = AnimatedClosing();
    }
}