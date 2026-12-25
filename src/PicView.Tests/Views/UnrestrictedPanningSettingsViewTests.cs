using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Config;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using PicView.Tests.Config;

namespace PicView.Tests.Views;

/// <summary>
/// The unrestricted panning toggle of the Settings window, which greys out the settings it turns off.
/// </summary>
[Collection("Sequential")]
public class UnrestrictedPanningSettingsViewTests
{
    public UnrestrictedPanningSettingsViewTests()
    {
        SetDefaults();
    }

    [AvaloniaFact]
    public void Checked_DisablesAvoidZoomingOutAndNavigateByClicking()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        using var settings = new SettingsViewModel(core.Translation, core.AppSettings.Activate());
        core.SettingsViewModel = settings;
        var zoom = new ZoomSettingsView { DataContext = core };
        var navigation = new NavigationView { DataContext = core };
        var window = new Window
        {
            Width = 900, Height = 600, Content = new StackPanel { Children = { zoom, navigation } }
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var unrestricted = zoom.FindControl<TextToggleButton>("UnrestrictedPanningToggleButton")!;
        var avoidZoomingOut = zoom.FindControl<TextToggleButton>("AllowZoomOutToggleButton")!;
        var navigateByClicking = navigation.FindControl<TextToggleButton>("IsNavigatingByClickingToggleButton")!;
        Assert.True(avoidZoomingOut.IsEnabled);
        Assert.True(navigateByClicking.IsEnabled);

        unrestricted.IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(core.GlobalSettings!.Extra!.IsPanningUnrestricted.Value);
        Assert.False(avoidZoomingOut.IsEnabled);
        Assert.False(navigateByClicking.IsEnabled);
        window.Close();
    }
}
