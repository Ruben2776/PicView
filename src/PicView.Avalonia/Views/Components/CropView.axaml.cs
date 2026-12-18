using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using PicView.Core.DebugTools;
using PicView.Core.ViewModels;
using R3;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;

namespace PicView.Avalonia.Views.Components;

public partial class CropView : UserControl
{
    private readonly Image[] _lockIcons = new Image[CropViewModel.AspectRatios.Length];
    private readonly IImage? _linkImage = FindImage("LinkChainImage");
    private readonly IImage? _unlinkImage = FindImage("UnlinkChainImage");
    private IDisposable? _lockedPresetSubscription;

    public CropView()
    {
        InitializeComponent();
        for (var i = 0; i < CropViewModel.AspectRatios.Length; i++)
        {
            var index = i;
            var (across, down) = CropViewModel.AspectRatios[i];
            var preset = new Button { Classes = { "cropAction", "hover" }, Content = $"{across}:{down}" };
            preset.Click += (_, _) => OnCropSurface((crop, surface) =>
            {
                crop.ChoosePreset(index);
                surface.UpdateSelectionLayout();
            });

            var icon = new Image { Width = 14, Height = 14, Source = _unlinkImage };
            var lockButton = new Button { Classes = { "cropAction", "hover", "cropLock" }, Content = icon };
            lockButton.Click += (_, _) => OnCropSurface((crop, surface) =>
            {
                crop.ToggleRatioLock(index);
                surface.UpdateSelectionLayout();
            });
            Grid.SetColumn(lockButton, 1);

            PresetButtons[i] = preset;
            LockButtons[i] = lockButton;
            _lockIcons[i] = icon;
            Presets.Children.Add(new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Children = { preset, lockButton }
            });
        }

        // The view is moved to another host when docked or floated, so it follows the crop while it is loaded
        Loaded += (_, _) => FollowLockedPreset();
        Unloaded += (_, _) => StopFollowingLockedPreset();
    }

    /// <summary>The ratio part of each preset, in the order of <see cref="CropViewModel.AspectRatios"/>.</summary>
    internal Button[] PresetButtons { get; } = new Button[CropViewModel.AspectRatios.Length];

    /// <summary>The lock part of each preset, beside its <see cref="PresetButtons"/> entry.</summary>
    internal Button[] LockButtons { get; } = new Button[CropViewModel.AspectRatios.Length];

    private static IImage? FindImage(string key) =>
        Application.Current is { } app && app.TryGetResource(key, app.RequestedThemeVariant, out var image)
            ? image as IImage
            : null;

    private void OnCropSurface(Action<CropViewModel, CropControl> act)
    {
        if (DataContext is TabViewModel { Crop: { } crop, CurrentView.Value: CropControl surface })
        {
            act(crop, surface);
        }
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
        for (var i = 0; i < PresetButtons.Length; i++)
        {
            var isLocked = i == lockedIndex;
            PresetButtons[i].Classes.Set("locked", isLocked);
            LockButtons[i].Classes.Set("locked", isLocked);
            _lockIcons[i].Source = isLocked ? _linkImage : _unlinkImage;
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
