using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using PicView.Core.DebugTools;
using PicView.Core.ViewModels;
using R3;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;

namespace PicView.Avalonia.Views.Components;

public partial class CropView : UserControl
{
    private IDisposable? _lockedPresetSubscription;

    public CropView()
    {
        InitializeComponent();
        for (var i = 0; i < CropViewModel.AspectRatios.Length; i++)
        {
            var index = i;
            var (across, down) = CropViewModel.AspectRatios[i];
            var label = $"{across}:{down}";
            var scale = 18.0 / Math.Max(across, down);
            var shape = new Border
            {
                Classes = { "ratioShape" },
                Width = across * scale,
                Height = down * scale,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var preset = new Button
            {
                Classes = { "cropAction", "ratio", "hover" },
                Content = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new Grid { Height = 18, Children = { shape } },
                        new TextBlock { Text = label, HorizontalAlignment = HorizontalAlignment.Center }
                    }
                }
            };
            AutomationProperties.SetName(preset, label);
            preset.Click += (_, _) =>
            {
                if (DataContext is TabViewModel { Crop: { } crop, CurrentView.Value: CropControl surface })
                {
                    crop.ChoosePreset(index);
                    surface.UpdateSelectionLayout();
                }
            };
            PresetButtons[i] = preset;
            Presets.Children.Add(preset);
        }

        ResetSelectionButton.Click += (_, _) =>
            ((DataContext as TabViewModel)?.CurrentView.Value as CropControl)?.ResetSelection();
        FreeformButton.Click += (_, _) => (DataContext as TabViewModel)?.Crop?.ChooseFreeform();

        // The view is moved to another host when docked or floated, so it follows the crop while it is loaded
        Loaded += (_, _) => FollowLockedPreset();
        Unloaded += (_, _) => StopFollowingLockedPreset();
    }

    /// <summary>The ratio buttons, in the order of <see cref="CropViewModel.AspectRatios"/>.</summary>
    internal Button[] PresetButtons { get; } = new Button[CropViewModel.AspectRatios.Length];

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
        FreeformButton.Classes.Set("selected", lockedIndex < 0);
        for (var i = 0; i < PresetButtons.Length; i++)
        {
            PresetButtons[i].Classes.Set("selected", i == lockedIndex);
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
