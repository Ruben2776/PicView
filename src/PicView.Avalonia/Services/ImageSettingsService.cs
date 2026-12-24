using PicView.Core.ISettings;
using PicView.Core.ViewModels;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;

namespace PicView.Avalonia.Services;

/// <param name="mainWindows">The Main Windows, whose viewers are scaled.</param>
public class ImageSettingsService(MainWindowOverviewViewModel mainWindows) : IImageSettingsService
{
    public void ApplyScaling()
    {
        foreach (var window in mainWindows.MainWindows)
        {
            foreach (var tab in window.WindowTabs.Tabs.Value)
            {
                if (tab.CurrentView.Value is NavigableView { Viewer: { } viewer })
                {
                    viewer.TriggerScalingModeUpdate(invalidate: true);
                }
            }
        }
    }
}
