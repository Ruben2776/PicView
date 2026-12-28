using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.Views.Config;
using PicView.Avalonia.Views.UC.Previews;
using PicView.Core.Config;
using PicView.Core.Keybindings;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using PicView.Tests.Config;

namespace PicView.Tests.Views;

/// <summary>
/// The interface, bottom bar and hover bar controls of the Settings window, which show the Active Main Window's own
/// settings.
/// </summary>
[Collection("Sequential")]
public class InterfaceConfigurationViewTests
{
    public InterfaceConfigurationViewTests()
    {
        SetDefaults();
    }

    // Review Focus 3
    [AvaloniaFact]
    public void InterfaceSettings_ShowTheActiveMainWindowsTexts_AndFollowASwitch_AndSwitchingWritesNothing()
    {
        Settings.UIProperties.ShowInterface = true;
        Settings.UIProperties.ShowBottomNavBar = true;
        Settings.UIProperties.ShowHoverNavigationBar = true;
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        var t = core.Translation;
        t.HideUI.Value = "hide ui";
        t.ShowUI.Value = "show ui";
        var a = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        var b = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        core.MainWindows.MainWindows.Add(a);
        core.MainWindows.MainWindows.Add(b);
        a.WindowSettings.ShowInterface.Value = false;
        a.WindowSettings.ShowBottomBar.Value = false;
        a.WindowSettings.ShowHoverBar.Value = false;
        core.MainWindows.ActiveWindow.Value = a;
        var view = new InterfaceConfigurationView { DataContext = core };
        var window = new Window { Width = 900, Height = 600, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var hideBottomBar = view.FindControl<Button>("HideBottomToolbarButton")!;
        var showBottomBar = view.FindControl<Button>("ShowBottomToolbarButton")!;
        var hideUi = view.FindControl<Button>("HideUIButton")!;
        var showUi = view.FindControl<Button>("ShowUIButton")!;
        var hideHoverBar = view.FindControl<Button>("HideHoverBarButton")!;
        var showHoverBar = view.FindControl<Button>("ShowHoverBarButton")!;

        AssertCurrent(hideBottomBar, showBottomBar);
        AssertCurrent(hideHoverBar, showHoverBar);
        Assert.Contains("current", hideUi.Classes);
        Assert.False(hideUi.IsEnabled);
        Assert.DoesNotContain("current", showUi.Classes);
        Assert.True(showUi.IsEnabled);

        core.MainWindows.ActiveWindow.Value = b;
        Dispatcher.UIThread.RunJobs();
        AssertCurrent(showBottomBar, hideBottomBar);
        AssertCurrent(showHoverBar, hideHoverBar);
        Assert.DoesNotContain("current", hideUi.Classes);
        Assert.True(hideUi.IsEnabled);
        Assert.Contains("current", showUi.Classes);
        Assert.False(showUi.IsEnabled);

        // A change in the active window shows at once
        b.WindowSettings.ShowBottomBar.Value = false;
        Dispatcher.UIThread.RunJobs();
        AssertCurrent(hideBottomBar, showBottomBar);

        core.MainWindows.ActiveWindow.Value = a;
        Dispatcher.UIThread.RunJobs();
        AssertCurrent(hideHoverBar, showHoverBar);
        Assert.False(a.WindowSettings.ShowInterface.Value);
        Assert.False(a.WindowSettings.ShowBottomBar.Value);
        Assert.False(a.WindowSettings.ShowHoverBar.Value);
        Assert.True(b.WindowSettings.ShowInterface.Value);
        Assert.False(b.WindowSettings.ShowBottomBar.Value);
        Assert.True(b.WindowSettings.ShowHoverBar.Value);
        Assert.True(Settings.UIProperties.ShowInterface);
        Assert.True(Settings.UIProperties.ShowBottomNavBar);
        Assert.True(Settings.UIProperties.ShowHoverNavigationBar);
        window.Close();
    }

    [AvaloniaFact]
    public void ActiveMainWindowClosesUnderTheView_ControlsFollowTheRemainingWindow_OrGoQuiet()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        var t = core.Translation;
        var a = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        var b = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        core.MainWindows.MainWindows.Add(a);
        core.MainWindows.MainWindows.Add(b);
        a.WindowSettings.ShowBottomBar.Value = false;
        a.WindowSettings.ShowHoverBar.Value = false;
        b.WindowSettings.ShowBottomBar.Value = true;
        b.WindowSettings.ShowHoverBar.Value = true;
        core.MainWindows.ActiveWindow.Value = a;
        var view = new InterfaceConfigurationView { DataContext = core };
        var window = new Window { Width = 900, Height = 600, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var hideBottomBar = view.FindControl<Button>("HideBottomToolbarButton")!;
        var showBottomBar = view.FindControl<Button>("ShowBottomToolbarButton")!;
        var hideUi = view.FindControl<Button>("HideUIButton")!;
        var showUi = view.FindControl<Button>("ShowUIButton")!;
        var hideHoverBar = view.FindControl<Button>("HideHoverBarButton")!;
        var showHoverBar = view.FindControl<Button>("ShowHoverBarButton")!;
        AssertCurrent(hideBottomBar, showBottomBar);

        // As CloseAsync does: the closing window's settings are disposed, and the Active Main Window re-pointed
        a.WindowSettings.Dispose();
        core.MainWindows.MainWindows.Remove(a);
        core.MainWindows.ActiveWindow.Value = b;
        Dispatcher.UIThread.RunJobs();

        AssertCurrent(showBottomBar, hideBottomBar);
        AssertCurrent(showHoverBar, hideHoverBar);

        // The last one closes: nothing is active, and the controls do nothing
        b.WindowSettings.Dispose();
        core.MainWindows.MainWindows.Remove(b);
        core.MainWindows.ActiveWindow.Value = null;
        Dispatcher.UIThread.RunJobs();
        foreach (var button in new[] { hideBottomBar, showBottomBar, hideUi, showUi, hideHoverBar, showHoverBar })
        {
            var exception = Record.Exception(() =>
            {
                if (button.Command?.CanExecute(button.CommandParameter) is true)
                {
                    button.Command.Execute(button.CommandParameter);
                }
            });
            Assert.Null(exception);
        }

        Dispatcher.UIThread.RunJobs();
        Assert.False(a.WindowSettings.ShowBottomBar.Value);
        Assert.False(a.WindowSettings.ShowHoverBar.Value);
        Assert.True(b.WindowSettings.ShowBottomBar.Value);
        Assert.True(b.WindowSettings.ShowHoverBar.Value);
        window.Close();
    }
    [AvaloniaFact]
    public void TitlebarStyle_TheCurrentStyleIsMarked_AndClickingTheOtherSwitches()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        core.SettingsViewModel = new SettingsViewModel(core.Translation, core.AppSettings.Activate());
        var view = new InterfaceConfigurationView { DataContext = core };
        var window = new Window { Width = 900, Height = 900, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var standard = view.FindControl<Button>("StandardTitlebarButton")!;
            var simple = view.FindControl<Button>("SimpleTitlebarButton")!;
            Assert.Contains("current", standard.Classes);
            Assert.False(standard.IsEnabled);
            Assert.DoesNotContain("current", simple.Classes);
            Assert.True(simple.IsEnabled);

            // Each button shows its preview, with no label
            Assert.Equal(TitlebarStyle.Standard, standard.GetVisualDescendants().OfType<TitlebarPreview>().Single().TitlebarStyle);
            Assert.Equal(TitlebarStyle.Simple, simple.GetVisualDescendants().OfType<TitlebarPreview>().Single().TitlebarStyle);
            Assert.Empty(simple.GetVisualDescendants().OfType<TextBlock>());

            simple.Command!.Execute(simple.CommandParameter);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(TitlebarStyle.Simple, Settings.UIProperties.TitlebarStyle);
            Assert.Contains("current", simple.Classes);
            Assert.False(simple.IsEnabled);
            Assert.DoesNotContain("current", standard.Classes);
            Assert.True(standard.IsEnabled);
        }
        finally
        {
            window.Close();
            core.SettingsViewModel.Dispose();
        }
    }

    [AvaloniaFact]
    public void ShowInterface_EachButtonShowsItsPreviewAndLabel_AndTheCurrentStateIsMarked()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        var main = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        core.MainWindows.MainWindows.Add(main);
        main.WindowSettings.ShowInterface.Value = true;
        core.MainWindows.ActiveWindow.Value = main;
        core.Translation.ShowUI.Value = "show ui";
        core.Translation.HideUI.Value = "hide ui";
        var view = new InterfaceConfigurationView { DataContext = core };
        var window = new Window { Width = 900, Height = 900, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var show = view.FindControl<Button>("ShowUIButton")!;
            var hide = view.FindControl<Button>("HideUIButton")!;
            Assert.Single(show.GetVisualDescendants().OfType<InterfacePreview>());
            Assert.Single(hide.GetVisualDescendants().OfType<BlankPreview>());
            Assert.Equal("show ui", Label(show));
            Assert.Equal("hide ui", Label(hide));
            Assert.Contains("current", show.Classes);
            Assert.True(hide.IsEnabled);

            // Both toggle the window's interface, which the window's own action runs
            Assert.Equal(Actions.ToggleInterface, show.CommandParameter);
            Assert.Equal(Actions.ToggleInterface, hide.CommandParameter);
            Assert.Same(main.RunActionCommand, hide.Command);

            main.WindowSettings.ShowInterface.Value = false;
            Dispatcher.UIThread.RunJobs();

            Assert.Contains("current", hide.Classes);
            Assert.False(hide.IsEnabled);
            Assert.True(show.IsEnabled);
        }
        finally
        {
            window.Close();
            main.WindowSettings.Dispose();
        }
    }

    [AvaloniaFact]
    public void FadeButtons_TheCurrentChoiceIsMarked_AndClickingTheOtherSwitches()
    {
        Settings.UIProperties.ShowAltInterfaceButtons = true;
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        core.SettingsViewModel = new SettingsViewModel(core.Translation, core.AppSettings.Activate());
        core.Translation.ShowFadeInButtonsOnHover.Value = "show fade";
        core.Translation.DisableFadeInButtonsOnHover.Value = "disable fade";
        var view = new InterfaceConfigurationView { DataContext = core };
        var window = new Window { Width = 900, Height = 900, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var show = view.FindControl<Button>("ShowFadeButtonsButton")!;
            var disable = view.FindControl<Button>("DisableFadeButtonsButton")!;
            Assert.Contains("current", show.Classes);
            Assert.False(show.IsEnabled);
            Assert.DoesNotContain("current", disable.Classes);
            Assert.True(disable.IsEnabled);

            // Each button shows its preview with a label beneath
            Assert.False(show.GetVisualDescendants().OfType<FadeButtonsPreview>().Single().IsCrossedOut);
            Assert.True(disable.GetVisualDescendants().OfType<FadeButtonsPreview>().Single().IsCrossedOut);
            Assert.Equal("show fade", Label(show));
            Assert.Equal("disable fade", Label(disable));

            disable.Command!.Execute(disable.CommandParameter);
            Dispatcher.UIThread.RunJobs();

            Assert.False(Settings.UIProperties.ShowAltInterfaceButtons);
            Assert.Contains("current", disable.Classes);
            Assert.False(disable.IsEnabled);
            Assert.DoesNotContain("current", show.Classes);
            Assert.True(show.IsEnabled);

            show.Command!.Execute(show.CommandParameter);
            Dispatcher.UIThread.RunJobs();

            Assert.True(Settings.UIProperties.ShowAltInterfaceButtons);
            Assert.Contains("current", show.Classes);
        }
        finally
        {
            window.Close();
            core.SettingsViewModel.Dispose();
        }
    }

    [AvaloniaFact]
    public void ShowHoverBar_EachButtonShowsItsPreviewAndLabel_AndTheCurrentStateIsMarked()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        var main = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        core.MainWindows.MainWindows.Add(main);
        main.WindowSettings.ShowHoverBar.Value = true;
        core.MainWindows.ActiveWindow.Value = main;
        core.Translation.ShowHoverNavigationBar.Value = "show hover";
        core.Translation.HideHoverNavigationBar.Value = "hide hover";
        var view = new InterfaceConfigurationView { DataContext = core };
        var window = new Window { Width = 900, Height = 900, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var show = view.FindControl<Button>("ShowHoverBarButton")!;
            var hide = view.FindControl<Button>("HideHoverBarButton")!;
            Assert.False(show.GetVisualDescendants().OfType<HoverBarPreview>().Single().IsCrossedOut);
            Assert.True(hide.GetVisualDescendants().OfType<HoverBarPreview>().Single().IsCrossedOut);
            Assert.Equal("show hover", Label(show));
            Assert.Equal("hide hover", Label(hide));
            AssertCurrent(show, hide);

            // Both toggle the window's hover bar, which the window's own action runs
            Assert.Equal(Actions.ToggleHoverBar, show.CommandParameter);
            Assert.Equal(Actions.ToggleHoverBar, hide.CommandParameter);
            Assert.Same(main.RunActionCommand, show.Command);
            Assert.Same(main.RunActionCommand, hide.Command);

            main.WindowSettings.ShowHoverBar.Value = false;
            Dispatcher.UIThread.RunJobs();

            AssertCurrent(hide, show);
        }
        finally
        {
            window.Close();
            main.WindowSettings.Dispose();
        }
    }

    [AvaloniaFact]
    public void ShowBottomToolbar_EachButtonShowsItsPreviewAndLabel_AndTheCurrentStateIsMarked()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        var main = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        core.MainWindows.MainWindows.Add(main);
        main.WindowSettings.ShowBottomBar.Value = true;
        core.MainWindows.ActiveWindow.Value = main;
        core.Translation.ShowBottomToolbar.Value = "show bottom";
        core.Translation.HideBottomToolbar.Value = "hide bottom";
        var view = new InterfaceConfigurationView { DataContext = core };
        var window = new Window { Width = 900, Height = 900, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var show = view.FindControl<Button>("ShowBottomToolbarButton")!;
            var hide = view.FindControl<Button>("HideBottomToolbarButton")!;
            Assert.False(show.GetVisualDescendants().OfType<BottomBarPreview>().Single().IsCrossedOut);
            Assert.True(hide.GetVisualDescendants().OfType<BottomBarPreview>().Single().IsCrossedOut);
            Assert.Equal("show bottom", Label(show));
            Assert.Equal("hide bottom", Label(hide));
            AssertCurrent(show, hide);

            // Both toggle the window's bottom toolbar, which the window's own action runs
            Assert.Equal(Actions.ToggleBottomToolbar, show.CommandParameter);
            Assert.Equal(Actions.ToggleBottomToolbar, hide.CommandParameter);
            Assert.Same(main.RunActionCommand, show.Command);
            Assert.Same(main.RunActionCommand, hide.Command);

            main.WindowSettings.ShowBottomBar.Value = false;
            Dispatcher.UIThread.RunJobs();

            AssertCurrent(hide, show);
        }
        finally
        {
            window.Close();
            main.WindowSettings.Dispose();
        }
    }

    /// <summary>The current choice is marked and can't be clicked; the other one can.</summary>
    private static void AssertCurrent(Button current, Button other)
    {
        Assert.Contains("current", current.Classes);
        Assert.False(current.IsEnabled);
        Assert.DoesNotContain("current", other.Classes);
        Assert.True(other.IsEnabled);
    }

    private static string? Label(Button button) =>
        button.GetVisualDescendants().OfType<TextBlock>().Single().Text;
}
