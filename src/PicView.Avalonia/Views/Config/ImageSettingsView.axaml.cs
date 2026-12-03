using Avalonia.Controls;
using Avalonia.Interactivity;
using PicView.Avalonia.FileSystem;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Views.Config;

public partial class ImageSettingsView : UserControl
{
    public ImageSettingsView()
    {
        InitializeComponent();

        // Only Windows has a display profile to read
        DisplayProfileItem.IsVisible = OperatingSystem.IsWindows();
    }

    private async void BrowseCustomProfile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not CoreViewModel core)
        {
            return;
        }

        if (await FilePicker.SelectIccProfile() is { } path)
        {
            core.GlobalSettings.CustomProfilePath.Value = path;
        }
    }

    private void ClearCustomProfile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CoreViewModel core)
        {
            core.GlobalSettings.CustomProfilePath.Value = string.Empty;
        }
    }

    private async void BrowseProofProfile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not CoreViewModel core)
        {
            return;
        }

        if (await FilePicker.SelectIccProfile() is { } path)
        {
            core.GlobalSettings.ProofProfilePath.Value = path;
        }
    }

    private void ClearProofProfile(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CoreViewModel core)
        {
            core.GlobalSettings.ProofProfilePath.Value = string.Empty;
        }
    }
}
