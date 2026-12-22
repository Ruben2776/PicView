using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Views.Components;
using PicView.Avalonia.Views.Menu;
using PicView.Core.Config;
using PicView.Core.Models;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using PicView.Tests.Config;

namespace PicView.Tests.WindowBehavior;

/// <summary>
/// A main window swaps its titlebar for the one of the Titlebar style, and everything that reaches the titlebar
/// through the window reaches the one on screen.
/// </summary>
[Collection("Sequential")]
public class TitlebarSwitchTests
{
    public TitlebarSwitchTests()
    {
        SetDefaults();
    }

    private static (TitlebarTestWindow Window, MainWindowViewModel Vm) ShowWindow()
    {
        var core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        var window = new TitlebarTestWindow { Width = 800, Height = 400, DataContext = vm };
        window.Start(TitlebarStyle.Standard);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, vm);
    }

    [AvaloniaFact]
    public void ApplyTitlebarStyle_Simple_SwapsTheTitlebar_AndRepointsUIHelper()
    {
        var (window, _) = ShowWindow();
        try
        {
            window.ApplyTitlebarStyle(TitlebarStyle.Simple);
            Dispatcher.UIThread.RunJobs();

            var titleBar = Assert.IsType<SimpleTitleBar>(window.SharedTitleBar);
            Assert.Same(titleBar, window.Host.Child);
            Assert.Same(titleBar, window.UIHelper.GetTitlebar);
            Assert.NotNull(titleBar.SharedEditableTitlebar);
            Assert.Same(titleBar.SharedEditableTitlebar, window.UIHelper.GetEditableTitlebar);
        }
        finally
        {
            window.Close();
        }
    }

    // Review Focus 4
    [AvaloniaFact]
    public void ApplyTitlebarStyle_SameStyle_KeepsTheInstance()
    {
        var (window, _) = ShowWindow();
        try
        {
            var standard = window.SharedTitleBar;
            window.ApplyTitlebarStyle(TitlebarStyle.Standard);
            Assert.Same(standard, window.SharedTitleBar);

            window.ApplyTitlebarStyle(TitlebarStyle.Simple);
            var simple = window.SharedTitleBar;
            window.ApplyTitlebarStyle(TitlebarStyle.Simple);
            Assert.Same(simple, window.SharedTitleBar);
        }
        finally
        {
            window.Close();
        }
    }

    // Review Focus 3
    [AvaloniaFact]
    public void ApplyTitlebarStyle_ClosesAnOpenRename()
    {
        var (window, vm) = ShowWindow();
        try
        {
            vm.IsEditableTitlebarOpen.Value = true;

            window.ApplyTitlebarStyle(TitlebarStyle.Simple);

            Assert.False(vm.IsEditableTitlebarOpen.Value);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void SetLayoutSizeAndVisibility_WithSimpleTitlebar_DoesNotThrow()
    {
        var (window, _) = ShowWindow();
        try
        {
            window.ApplyTitlebarStyle(TitlebarStyle.Simple);

            window.SetLayoutSizeAndVisibility(200);

            Assert.True(window.SharedTitleBar!.IsSimple);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ApplyTitlebarStyle_Standard_HasItsButtons()
    {
        var (window, _) = ShowWindow();
        try
        {
            window.ApplyTitlebarStyle(TitlebarStyle.Simple);
            window.ApplyTitlebarStyle(TitlebarStyle.Standard);

            Assert.IsType<CustomTitleBar>(window.SharedTitleBar);
            Assert.False(window.SharedTitleBar!.IsSimple);
            Assert.NotNull(window.SharedTitleBar.SharedDropDownMenuButton);
            Assert.Same(window.SharedTitleBar, window.UIHelper.GetTitlebar);
        }
        finally
        {
            window.Close();
        }
    }

    // A swapped-out titlebar stops following the main menu, so it neither builds a menu of its own nor rewrites the
    // shared menu state from its old width
    [AvaloniaFact]
    public void SwappedOutStandardTitlebar_StopsFollowingTheMainMenu()
    {
        var (window, vm) = ShowWindow();
        try
        {
            var standard = window.SharedTitleBar!;
            window.ApplyTitlebarStyle(TitlebarStyle.Simple);
            NextFrame();

            vm.TopTitlebarViewModel.ToggleMenu();
            NextFrame();

            Assert.Empty(standard.GetLogicalDescendants().OfType<MainMenu>());
        }
        finally
        {
            window.Close();
        }
    }

    private static void NextFrame()
    {
        Dispatcher.UIThread.RunJobs();
        // The standard titlebar follows the menu's visibility on each frame, and headless frames come on a timer
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>A main window whose content is the titlebar's host, as the platform windows put it.</summary>
    private sealed class TitlebarTestWindow() : TestMainWindow(new NoOpModeAdapter())
    {
        public Decorator Host { get; } = new();

        protected override Decorator TitleBarHost => Host;

        protected override MainTitleBar CreateTitleBar(TitlebarStyle style) =>
            style == TitlebarStyle.Simple ? new SimpleTitleBar() : new CustomTitleBar();

        public void Start(TitlebarStyle style)
        {
            // Headless has no native popup host; the main menu's popups open on this overlay
            var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = Host };
            typeof(VisualLayerManager)
                .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(layers, true);
            Content = layers;
            ShowTitleBar(CreateTitleBar(style));
        }
    }

    private sealed class NoOpModeAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
        }
    }
}
