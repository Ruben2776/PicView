using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Services;
using PicView.Avalonia.Views.Config;
using PicView.Core.ColorHandling;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using PicView.Tests.Config;

namespace PicView.Tests.Views;

/// <summary>
/// The background palette and the constrain toggle of the Settings window, which show and edit the Active Main
/// Window's own background.
/// </summary>
[Collection("Sequential")]
public class AppearanceViewTests
{
    private const string Active = "activeColorAccentBtn";

    public AppearanceViewTests()
    {
        SetDefaults();
        Settings.UIProperties.BgColorChoice = (int)BackgroundType.Transparent;
        Settings.UIProperties.IsConstrainBackgroundColorEnabled = false;
    }

    private static (CoreViewModel Core, AppearanceView View, Window Window) Create()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        core.SettingsViewModel = new SettingsViewModel(core.Translation, core.AppSettings.Activate());
        core.SettingsViewModel.Initialize(new ThemeService(core.MainWindows), new LanguageService(),
            new ImageSettingsService(core.MainWindows));
        var view = new AppearanceView { DataContext = core };
        var window = new Window { Width = 900, Height = 900, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (core, view, window);
    }

    private static MainWindowViewModel AddWindow(CoreViewModel core, BackgroundType choice, bool constrains)
    {
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        vm.WindowSettings.BackgroundChoice.Value = (int)choice;
        vm.WindowSettings.IsConstrainingBackgroundColor.Value = constrains;
        core.MainWindows.MainWindows.Add(vm);
        return vm;
    }

    // Review Focus 3
    [AvaloniaFact]
    public void Palette_ShowsAndSetsTheActiveMainWindowsChoice_AndFollowsASwitch()
    {
        var (core, view, window) = Create();
        var a = AddWindow(core, BackgroundType.White, constrains: true);
        var b = AddWindow(core, BackgroundType.DarkGray, constrains: false);
        core.MainWindows.ActiveWindow.Value = a;
        Dispatcher.UIThread.RunJobs();
        var white = view.FindControl<Button>("WhiteBgButton")!;
        var darkGray = view.FindControl<Button>("DarkGrayBgButton")!;
        var gray = view.FindControl<Button>("GrayBgButton")!;
        var constrain = view.FindControl<TextToggleButton>("ConstrainingBackgroundColorToggleButton")!;

        Assert.True(white.Classes.Contains(Active));
        Assert.False(darkGray.Classes.Contains(Active));
        Assert.True(constrain.IsChecked);

        core.MainWindows.ActiveWindow.Value = b;
        Dispatcher.UIThread.RunJobs();

        Assert.False(white.Classes.Contains(Active));
        Assert.True(darkGray.Classes.Contains(Active));
        Assert.False(constrain.IsChecked);
        // Switching wrote nothing
        Assert.Equal((int)BackgroundType.White, a.WindowSettings.BackgroundChoice.Value);
        Assert.Equal((int)BackgroundType.DarkGray, b.WindowSettings.BackgroundChoice.Value);
        Assert.True(a.WindowSettings.IsConstrainingBackgroundColor.Value);
        Assert.False(b.WindowSettings.IsConstrainingBackgroundColor.Value);

        gray.Command!.Execute(gray.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((int)BackgroundType.LightGray, b.WindowSettings.BackgroundChoice.Value);
        Assert.Equal((int)BackgroundType.White, a.WindowSettings.BackgroundChoice.Value);
        Assert.True(gray.Classes.Contains(Active));
        Assert.False(darkGray.Classes.Contains(Active));
        Assert.Equal((int)BackgroundType.Transparent, Settings.UIProperties.BgColorChoice);
        Assert.False(Settings.UIProperties.IsConstrainBackgroundColorEnabled);
        window.Close();
        core.SettingsViewModel.Dispose();
    }

    // Opened, as the list makes its entries visible when it lays them out
    [AvaloniaFact]
    public void Backdrops_Opened_OfferMicaOnlyWhereItIsSupported()
    {
        var (core, view, window) = Create();
        // A headless window has no layer for the list on its own
        window.Content = null;
        var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = view };
        typeof(VisualLayerManager)
            .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(layers, true);
        window.Content = layers;
        Dispatcher.UIThread.RunJobs();
        var backdrops = view.FindControl<ComboBox>("WindowBackdropBox")!;

        backdrops.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();

        var offered = backdrops.Items.OfType<ComboBoxItem>().Where(static item => item.IsVisible)
            .Select(static item => item.Name);
        string[] expected = WindowBackdrops.IsMicaSupported
            ? ["BackdropNoneBox", "BackdropBlurBox", "BackdropTransparentBox", "BackdropMicaBox"]
            : ["BackdropNoneBox", "BackdropBlurBox", "BackdropTransparentBox"];
        Assert.Equal(expected, offered);
        window.Close();
        core.SettingsViewModel.Dispose();
    }

    [AvaloniaFact]
    public void Palette_NoActiveMainWindow_DoesNothing()
    {
        var (core, view, window) = Create();
        var a = AddWindow(core, BackgroundType.White, constrains: false);
        core.MainWindows.ActiveWindow.Value = null;
        Dispatcher.UIThread.RunJobs();
        var white = view.FindControl<Button>("WhiteBgButton")!;
        var gray = view.FindControl<Button>("GrayBgButton")!;

        Assert.False(white.Classes.Contains(Active));

        gray.Command!.Execute(gray.CommandParameter);
        new ThemeService(core.MainWindows).SetBackground((int)BackgroundType.NearBlack);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((int)BackgroundType.White, a.WindowSettings.BackgroundChoice.Value);
        Assert.False(gray.Classes.Contains(Active));
        Assert.Equal((int)BackgroundType.Transparent, Settings.UIProperties.BgColorChoice);
        window.Close();
        core.SettingsViewModel.Dispose();
    }
}
