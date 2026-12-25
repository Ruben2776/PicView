using Avalonia.Media;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Win32.PlatformUpdate;
using PicView.Core.IPlatform;
using PicView.Core.Update;

namespace PicView.Avalonia.Win32.Views;

public partial class AboutWindow : GenericWindow, IPlatformSpecificUpdate
{
    public AboutWindow()
    {
        InitializeComponent();
        ThemeManager.ApplyBackdrop(this, AboutView);
        if (Settings.Theme.GlassTheme)
        {
            AboutView.Background = Brushes.Transparent;
        }
    }

    public async Task HandlePlatformUpdate(UpdateInfo updateInfo, string tempPath)
    {
        await WinUpdateHelper.HandleWindowsUpdate(updateInfo, tempPath).ConfigureAwait(false);
    }
}