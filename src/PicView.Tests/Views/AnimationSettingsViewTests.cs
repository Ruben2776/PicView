using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Config;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using PicView.Tests.Config;

namespace PicView.Tests.Views;

/// <summary>
/// The Animations section of the Settings window: each toggle writes its stored setting, and the fade toggle is
/// greyed out while there are no fade-in buttons to fade.
/// </summary>
[Collection("Sequential")]
public class AnimationSettingsViewTests
{
    public AnimationSettingsViewTests()
    {
        SetDefaults();
        TranslationManager.Init();
    }

    private static (CoreViewModel Core, AnimationSettingsView View, Window Window) Create()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        var view = new AnimationSettingsView { DataContext = core };
        var window = new Window { Width = 900, Height = 600, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (core, view, window);
    }

    [AvaloniaFact]
    public void Toggles_Checked_WriteTheRecord()
    {
        var (_, view, window) = Create();

        foreach (var name in new[]
                 {
                     "DisableGalleryAnimationToggleButton", "DisableCopyAnimationToggleButton",
                     "DisableFadeAnimationToggleButton", "DisableMenuAnimationToggleButton"
                 })
        {
            view.FindControl<TextToggleButton>(name)!.IsChecked = true;
        }

        Dispatcher.UIThread.RunJobs();

        Assert.True(Settings.Animation!.DisableGalleryAnimation);
        Assert.True(Settings.Animation.DisableCopyAnimation);
        Assert.True(Settings.Animation.DisableFadeAnimation);
        Assert.True(Settings.Animation.DisableMenuAnimation);
        window.Close();
    }

    [AvaloniaFact]
    public void FadeToggle_FollowsTheFadeButtonsSetting()
    {
        var (core, view, window) = Create();
        var fade = view.FindControl<TextToggleButton>("DisableFadeAnimationToggleButton")!;
        Assert.True(fade.IsEnabled);

        core.AppSettings.Activate().ShowFadeButtons.Value = false;
        Dispatcher.UIThread.RunJobs();
        Assert.False(fade.IsEnabled);

        core.AppSettings.Activate().ShowFadeButtons.Value = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(fade.IsEnabled);
        window.Close();
    }
}
