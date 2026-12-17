using Avalonia.Controls;
using Avalonia.Interactivity;
using PicView.Core.DebugTools;
using PicView.Core.ViewModels;
using R3;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;

namespace PicView.Avalonia.Views.Components;

public partial class CropView : UserControl
{
    private readonly Button[] _presetButtons = new Button[CropViewModel.AspectRatios.Length];
    private IDisposable? _lockedPresetSubscription;

    public CropView()
    {
        InitializeComponent();
        for (var i = 0; i < CropViewModel.AspectRatios.Length; i++)
        {
            var index = i;
            var (across, down) = CropViewModel.AspectRatios[i];
            var button = new Button { Classes = { "cropAction", "hover" }, Content = $"{across}:{down}" };
            button.Click += (_, _) =>
            {
                if (DataContext is TabViewModel { Crop: { } crop, CurrentView.Value: CropControl surface })
                {
                    crop.ChoosePreset(index);
                    surface.UpdateSelectionLayout();
                }
            };
            _presetButtons[i] = button;
            Presets.Children.Add(button);
        }

        // The view is moved to another host when docked or floated, so it follows the crop while it is loaded
        Loaded += (_, _) => FollowLockedPreset();
        Unloaded += (_, _) => StopFollowingLockedPreset();
    }

    private void FollowLockedPreset()
    {
        StopFollowingLockedPreset();
        if (DataContext is TabViewModel { Crop: { } crop })
        {
            _lockedPresetSubscription = crop.LockedPreset.AsObservable().Subscribe(MarkLockedPreset,
                DebugHelper.LogError(nameof(CropView), nameof(MarkLockedPreset)));
        }
    }

    private void StopFollowingLockedPreset()
    {
        _lockedPresetSubscription?.Dispose();
        _lockedPresetSubscription = null;
    }

    private void MarkLockedPreset(int lockedIndex)
    {
        for (var i = 0; i < _presetButtons.Length; i++)
        {
            _presetButtons[i].Classes.Set("locked", i == lockedIndex);
        }
    }

    private void ToggleRatioLock(object? sender, RoutedEventArgs e)
    {
        if (DataContext is TabViewModel { Crop: { } crop, CurrentView.Value: CropControl surface })
        {
            crop.ToggleRatioLock();
            surface.UpdateSelectionLayout();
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
