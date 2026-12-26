using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using PicView.Avalonia.Views.Main;
using PicView.Core.Keybindings;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using PicView.Tests.Config;
using PicView.Tests.Input;

namespace PicView.Tests.Views;

/// <summary>
/// The menu that right-clicking inside the Settings window opens.
/// </summary>
[Collection("Sequential")]
public class SettingsContextMenuTests
{
    public SettingsContextMenuTests()
    {
        SetDefaults();
        Assert.True(TranslationManager.LoadLanguage("en"));
    }

    [AvaloniaTheory]
    [InlineData("UserSettings.json", Actions.ShowSettingsFile)]
    [InlineData("keybindings.json", Actions.ShowKeybindingsFile)]
    [InlineData("Reset to default", Actions.ResetSettings)]
    public void RightClickMenuItem_Clicked_RunsItsAction(string header, string action)
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        core.Translation.UpdateLanguage();
        var main = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        var runner = new RecordingActionRunner();
        main.ActionRunner = runner;
        core.MainWindows.MainWindows.Add(main);
        core.MainWindows.ActiveWindow.Value = main;
        core.SettingsViewModel = new SettingsViewModel(core.Translation, core.AppSettings.Activate());
        var view = new SettingsView { DataContext = core };
        // The menu opens in the overlay, which a window without the theme does not have
        var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = view };
        typeof(VisualLayerManager)
            .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(layers, true);
        var window = new Window { Width = 1000, Height = 700, Content = layers };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var panel = view.FindControl<Control>("MainPanel")!;
            var menu = panel.ContextMenu!;

            window.MouseDown(panel.TranslatePoint(new Point(5, panel.Bounds.Height - 5), window)!.Value,
                MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            Assert.True(menu.IsOpen);

            var item = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Header as string == header);
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            Assert.Equal([action], runner.Calls);
            menu.Close();
        }
        finally
        {
            window.Close();
            core.SettingsViewModel.Dispose();
        }
    }
}
