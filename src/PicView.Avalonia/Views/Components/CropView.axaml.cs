using Avalonia.Controls;
using Avalonia.Interactivity;
using PicView.Core.ViewModels;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;

namespace PicView.Avalonia.Views.Components;

public partial class CropView : UserControl
{
    private static readonly (uint Across, uint Down)[] Ratios =
    [
        (1, 1), (5, 4), (4, 5),
        (4, 3), (3, 2), (16, 9),
        (3, 4), (2, 3), (9, 16)
    ];

    public CropView()
    {
        InitializeComponent();
        foreach (var (across, down) in Ratios)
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
