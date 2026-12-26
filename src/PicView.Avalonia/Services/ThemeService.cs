using PicView.Avalonia.ColorManagement;
using PicView.Core.ISettings;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Services;

/// <param name="mainWindows">The Main Windows, whose active one the background is set for; null sets none.</param>
public class ThemeService(MainWindowOverviewViewModel? mainWindows) : IThemeService
{
    public void ApplyTheme()
    {
        ThemeManager.ApplyTheme();
    }

    public void ApplyColorTheme()
    {
        ColorManager.UpdateAccentColors();
    }

    public void ApplyBackdrop()
    {
        ThemeManager.ApplyBackdrops();
    }

    /// <inheritdoc cref="BackgroundManager.SetBackground(MainWindowOverviewViewModel, int)"/>
    public void SetBackground(int backgroundIndex)
    {
        BackgroundManager.SetBackground(mainWindows, backgroundIndex);
    }
}
