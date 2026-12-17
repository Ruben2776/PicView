using Avalonia.Controls;
using Avalonia.Interactivity;
using PicView.Core.ViewModels;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;

namespace PicView.Avalonia.Views.Components;

public partial class CropView : UserControl
{
    public CropView()
    {
        InitializeComponent();
        foreach (var (across, down) in CropViewModel.AspectRatios)
        {
            var button = new Button { Classes = { "cropAction", "hover" }, Content = $"{across}:{down}" };
            button.Click += (_, _) =>
            {
                if (DataContext is TabViewModel { Crop: { } crop, CurrentView.Value: CropControl surface })
                {
                    crop.ApplyAspectRatio(across, down);
                    surface.UpdateSelectionLayout();
                }
            };
            Presets.Children.Add(button);
        }
    }

    private void HideWindow(object? sender, RoutedEventArgs e)
    {
        // Hides the tool for this crop only; Show Crop Window keeps its value
        if (DataContext is TabViewModel { Crop: { } crop })
        {
            crop.WindowClosed.Value = true;
        }
    }
}
