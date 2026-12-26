using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.UI;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.Comparison;
using PicView.Core.Config;
using PicView.Core.Gallery;
using PicView.Core.IPlatform;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Sizing;
using PicView.Core.ToolWindows;
using PicView.Core.ViewModels;
using PicView.Tests.Config;
using PicView.Tests.Navigation;
using R3;
using StartUpMenu = PicView.Avalonia.Views.Components.StartUpMenu;

namespace PicView.Tests.WindowBehavior;

[Collection("Sequential")]
public class WindowFitterTests
{
    private static readonly Size ContentSize = new(800, 600);

    private readonly CoreViewModel _core;

    public WindowFitterTests()
    {
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        SetDefaults();
        TranslationManager.Init();
        Settings.WindowProperties.AutoFit = false;
        Settings.ImageScaling.ZoomToFit = false;
        _core = new CoreViewModel(null, _ => new ImageModel(),
            GlobalSettingsAccess.Active(StartedSettings.New()));
    }

    [AvaloniaFact]
    public void Follow_ImageSmallerThanTheWindow_IsShownAtItsPixelSize()
    {
        var (fitter, vm, window) = CreateWindow();
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));

        Dispatcher.UIThread.RunJobs();

        Assert.Equal(400, vm.ImageWidth.Value);
        Assert.Equal(300, vm.ImageHeight.Value);
        Assert.Equal(SizeToContent.Manual, window.SizeToContent);
    }

    [AvaloniaFact]
    public void Follow_ImageLargerThanTheWindow_FitsInsideIt()
    {
        var (fitter, vm, _) = CreateWindow();
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 1600, 600));

        Dispatcher.UIThread.RunJobs();

        Assert.Equal(800, vm.ImageWidth.Value);
        Assert.Equal(300, vm.ImageHeight.Value);
    }

    [AvaloniaFact]
    public void Follow_AutoFitOff_LevelIsTheFitScaleInPercent()
    {
        var (fitter, vm, _) = CreateWindow();
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 1600, 600));

        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0.5, tab.Zoom.FitScale);
        Assert.Equal(50, tab.Zoom.Level.CurrentValue);
    }

    [AvaloniaFact]
    public void Follow_AutoFitOn_LevelFollowsTheFitAgainstTheScreen()
    {
        Settings.WindowProperties.AutoFit = true;
        var (fitter, vm, _) = CreateWindow(() => Screen(1280, 760));
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 1600, 2000));

        Dispatcher.UIThread.RunJobs();

        Assert.InRange(tab.Zoom.Level.CurrentValue, 1, 99);
        Assert.Equal(Convert.ToInt32(tab.Zoom.FitScale * 100), tab.Zoom.Level.CurrentValue);
        Assert.Equal(1600 * tab.Zoom.FitScale, vm.ImageWidth.Value, precision: 6);
    }

    [AvaloniaFact]
    public void Follow_ZoomToFitTurnsOn_LevelFollowsTheNewFit()
    {
        var (fitter, vm, _) = CreateWindow();
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(100, tab.Zoom.Level.CurrentValue);

        vm.WindowSettings.IsZoomedToFit.Value = true;
        Dispatcher.UIThread.RunJobs();

        // Upscaled to fill the 800×600 content less the reserved space, so the exact percent follows the fit
        Assert.True(tab.Zoom.Level.CurrentValue > 100);
        Assert.Equal(Convert.ToInt32(tab.Zoom.FitScale * 100), tab.Zoom.Level.CurrentValue);
        Assert.Equal(400 * tab.Zoom.FitScale, vm.ImageWidth.Value, precision: 6);
    }

    [AvaloniaFact]
    public void ZoomToFit_ToggledInTheWindow_FitsWithItsValue_NotTheRecords()
    {
        var (fitter, vm, _) = CreateWindow();
        using var following = fitter.Follow();
        // Nothing writes the window's value to the record, so only a Fit that reads the window's value fits with it
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(100, tab.Zoom.Level.CurrentValue);

        vm.WindowSettings.IsZoomedToFit.Value = true;
        Dispatcher.UIThread.RunJobs();

        // Upscaled to fill the 800×600 content less the reserved space, so the exact percent follows the fit
        Assert.True(tab.Zoom.Level.CurrentValue > 100);
        Assert.Equal(Convert.ToInt32(tab.Zoom.FitScale * 100), tab.Zoom.Level.CurrentValue);
        Assert.Equal(400 * tab.Zoom.FitScale, vm.ImageWidth.Value, precision: 6);
        Assert.False(Settings.ImageScaling.ZoomToFit);
    }

    [AvaloniaFact]
    public void Fit_ZoomToFitInOneWindow_FitsOnlyThatWindow()
    {
        var (zoomedFitter, zoomed, _) = CreateWindow();
        var (otherFitter, other, _) = CreateWindow();
        using var followingZoomed = zoomedFitter.Follow();
        using var followingOther = otherFitter.Follow();
        var zoomedTab = zoomed.WindowTabs.ActiveTab.Value;
        var otherTab = other.WindowTabs.ActiveTab.Value;
        zoomedTab.Display(Model("a.jpg", 400, 300));
        otherTab.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var otherWidth = other.ImageWidth.Value;

        zoomed.WindowSettings.IsZoomedToFit.Value = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(zoomedTab.Zoom.Level.CurrentValue > 100);
        Assert.Equal(400 * zoomedTab.Zoom.FitScale, zoomed.ImageWidth.Value, precision: 6);
        Assert.Equal(100, otherTab.Zoom.Level.CurrentValue);
        Assert.Equal(otherWidth, other.ImageWidth.Value);
        Assert.False(other.WindowSettings.IsZoomedToFit.Value);
    }

    [AvaloniaFact]
    public void Fit_ScrollingInOneWindow_ChangesOnlyThatWindowsScrollArea()
    {
        var (scrollingFitter, scrolling, scrollingWindow) = CreateShownWindow(800, 600);
        var (otherFitter, other, otherWindow) = CreateShownWindow(800, 600);
        using var followingScrolling = scrollingFitter.Follow();
        using var followingOther = otherFitter.Follow();
        scrolling.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 1600, 2400));
        other.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 1600, 2400));
        Dispatcher.UIThread.RunJobs();
        var otherWidth = other.ImageWidth.Value;

        scrolling.WindowSettings.IsScrollingEnabled.Value = true;
        Dispatcher.UIThread.RunJobs();

        Assert.False(double.IsNaN(scrolling.ScrollViewerHeight.Value));
        Assert.True(double.IsNaN(other.ScrollViewerHeight.Value));
        Assert.Equal(otherWidth, other.ImageWidth.Value);
        Assert.False(Settings.Zoom.ScrollEnabled);
        scrollingWindow.Close();
        otherWindow.Close();
    }

    [AvaloniaFact]
    public void Follow_ZoomToFitTurnsOn_FitsTheShownWindow()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(100, tab.Zoom.Level.CurrentValue);

        vm.WindowSettings.IsZoomedToFit.Value = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(tab.Zoom.Level.CurrentValue > 100);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ScrollingTurnsOn_FitsToTheWidth()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 1600, 2400));
        Dispatcher.UIThread.RunJobs();
        var widthBefore = vm.ImageWidth.Value;
        Assert.True(double.IsNaN(vm.ScrollViewerHeight.Value));

        vm.WindowSettings.IsScrollingEnabled.Value = true;
        Dispatcher.UIThread.RunJobs();

        // Scrolling fits the width and scrolls the rest of the height
        Assert.True(vm.ImageWidth.Value > widthBefore);
        Assert.False(double.IsNaN(vm.ScrollViewerHeight.Value));
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_SideBySideTurnsOff_FitsTheOneImage()
    {
        // The window follows whether the shown tab shows a pair, which follows its window's Side-by-Side
        _core.InitializeNavigation(TestTabServices.For(_core.SharedCache, globalSettings: _core.AppSettings),
            new NavigationService());
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        vm.WindowSettings.IsSideBySide.Value = true;
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 300), Model("b.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var pairWidth = vm.ImageWidth.Value;

        vm.WindowSettings.IsSideBySide.Value = false;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(pairWidth / 2, vm.ImageWidth.Value, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_PairWhoseSecondSizeIsNotKnownYet_WaitsInsteadOfFittingOneImage()
    {
        var (fitter, vm, _) = CreateWindow();
        vm.WindowSettings.IsSideBySide.Value = true;
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300), Model("b.jpg", 0, 0));

        Dispatcher.UIThread.RunJobs();

        Assert.True(double.IsNaN(vm.ImageWidth.Value));
    }

    [AvaloniaFact]
    public void FitBeforeShowing_KnownSizes_FitsAndSaysSo()
    {
        var (fitter, vm, _) = CreateWindow();

        Assert.True(fitter.FitBeforeShowing(new PixelSizes(400, 300)));
        Assert.Equal(400, vm.ImageWidth.Value);
    }

    [AvaloniaFact]
    public void FitBeforeShowing_NoSize_LeavesTheWindowAlone()
    {
        var (fitter, vm, _) = CreateWindow();

        Assert.False(fitter.FitBeforeShowing(new PixelSizes(0, 0)));
        Assert.True(double.IsNaN(vm.ImageWidth.Value));
    }

    [AvaloniaTheory]
    [InlineData(true, SizeToContent.WidthAndHeight)]
    [InlineData(false, SizeToContent.Manual)]
    public void FollowContent_OnlyWithAutoFit(bool autoFit, SizeToContent expected)
    {
        Settings.WindowProperties.AutoFit = autoFit;
        var (fitter, _, window) = CreateWindow();

        fitter.FollowContent();

        Assert.Equal(expected, window.SizeToContent);
    }

    [AvaloniaFact]
    public void KeepSize_StopsFollowingContentAndLiftsTheLimit()
    {
        var (fitter, vm, window) = CreateWindow();
        window.SizeToContent = SizeToContent.WidthAndHeight;
        vm.WindowMaxWidth.Value = 500;

        fitter.KeepSize();

        Assert.Equal(SizeToContent.Manual, window.SizeToContent);
        Assert.True(double.IsNaN(vm.WindowMaxWidth.Value));
    }

    [AvaloniaFact]
    public void Follow_AutoFitWindowsOnDifferentScreens_EachFitsItsOwnWorkArea()
    {
        Settings.WindowProperties.AutoFit = true;
        var (smallFitter, small, _) = CreateWindow(() => Screen(1280, 760));
        var (largeFitter, large, _) = CreateWindow(() => Screen(2560, 1400));
        using var followingSmall = smallFitter.Follow();
        using var followingLarge = largeFitter.Follow();
        var smallTab = small.WindowTabs.ActiveTab.Value;
        smallTab.Display(Model("a.jpg", 4000, 3000));
        large.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 4000, 3000));

        Dispatcher.UIThread.RunJobs();
        var smallAfterTheOther = small.ImageWidth.Value;
        // Turned half way round it has the same shape, so it only fits again
        smallTab.Orientation.TurnTo(2);
        Dispatcher.UIThread.RunJobs();

        Assert.True(small.ImageWidth.Value < 1280);
        Assert.True(large.ImageWidth.Value < 2560);
        Assert.True(small.ImageWidth.Value < large.ImageWidth.Value);
        Assert.Equal(smallAfterTheOther, small.ImageWidth.Value);
    }

    [AvaloniaFact]
    public void Follow_NewBlankTabInAnAutoFitWindow_FillsTheWindowLessTheTabStrip()
    {
        Settings.WindowProperties.AutoFit = true;
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();

        var tab = vm.WindowTabs.CreateTab();
        var menu = (StartUpMenu)tab.CurrentView.Value!;
        // A sentinel size, so only the re-fit as the tab becomes active can give the sizes below
        menu.Width = 100;
        menu.Height = 100;
        Dispatcher.UIThread.RunJobs();

        var reserved = ReservedSpace.For(2, vm.Interface.Value, 0, 0);
        Assert.Equal(800, menu.Width);
        Assert.Equal(600 - reserved.Top - reserved.Bottom, menu.Height);
        Assert.True(reserved.Top >= SizeDefaults.TabHeight, "The tab strip shows with two tabs");
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_NewBlankTabAfterAnImage_FillsTheImagesAreaLessTheTabStrip()
    {
        // Not from the window's size as it is when fitted: it follows its content, so it may already have shrunk
        // to the unsized menu by then
        Settings.WindowProperties.AutoFit = true;
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();

        var tab = vm.WindowTabs.CreateTab();
        var menu = (StartUpMenu)tab.CurrentView.Value!;
        // A sentinel size, so only the re-fit as the tab becomes active can give the sizes below
        menu.Width = 100;
        menu.Height = 100;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(400, menu.Width);
        Assert.Equal(300 - SizeDefaults.TabHeight, menu.Height);
        window.Close();
    }

    [AvaloniaFact]
    public void FitStartUpMenu_AutoFitWindowNotShownYet_OpensAtTheStartUpMenusSize()
    {
        Settings.WindowProperties.AutoFit = true;
        var (fitter, vm, _) = CreateWindow(() => Screen(1920, 1040));
        var menu = new StartUpMenu();

        fitter.FitStartUpMenu(menu);

        var reserved = ReservedSpace.For(1, vm.Interface.Value, 0, 0);
        Assert.Equal(1000, menu.Width);
        Assert.Equal(470 - reserved.Top - reserved.Bottom, menu.Height);
    }

    [AvaloniaFact]
    public void FitStartUpMenu_AutoFitWindowAfterAnImage_KeepsTheImagesSize()
    {
        Settings.WindowProperties.AutoFit = true;
        var (fitter, vm, _) = CreateWindow(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var menu = new StartUpMenu();

        fitter.FitStartUpMenu(menu);

        Assert.Equal(400, menu.Width);
    }

    [AvaloniaFact]
    public void Follow_BlankTabWithoutAutoFit_StretchesToTheWindow()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();

        var tab = vm.WindowTabs.CreateTab();
        var menu = (StartUpMenu)tab.CurrentView.Value!;
        // A sentinel size, so only the re-fit as the tab becomes active can give the sizes below
        menu.Width = 100;
        menu.Height = 100;
        Dispatcher.UIThread.RunJobs();

        Assert.True(double.IsNaN(menu.Width));
        Assert.True(double.IsNaN(menu.Height));
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_SwitchingToATabWithAnImage_FitsItsImage()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var first = vm.WindowTabs.ActiveTab.Value;
        var second = vm.WindowTabs.CreateTab();
        second.Display(Model("b.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();

        vm.WindowTabs.SelectTab(first);
        vm.WindowTabs.SelectTab(second);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(400, vm.ImageWidth.Value);
        Assert.Equal(300, vm.ImageHeight.Value);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_TabStripHides_FitsTheImageAgain()
    {
        Settings.WindowProperties.AutoFit = true;
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var first = vm.WindowTabs.ActiveTab.Value;
        first.Display(Model("a.jpg", 400, 300));
        var second = vm.WindowTabs.CreateTab();
        vm.WindowTabs.SelectTab(first);
        Dispatcher.UIThread.RunJobs();
        vm.ImageWidth.Value = double.NaN;

        second.CloseTab();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(400, vm.ImageWidth.Value);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ScreenMarginChanges_FitsWithTheNewMargin()
    {
        Settings.WindowProperties.AutoFit = true;
        var (fitter, vm, _) = CreateWindow(() => Screen(1280, 3000));
        using var following = fitter.Follow();
        vm.AppSettings.Activate().WindowMargin.Value = 0;
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 4000, 3000));
        Dispatcher.UIThread.RunJobs();
        var widthBefore = vm.ImageWidth.Value;
        vm.ImageWidth.Value = double.NaN;

        vm.AppSettings.Activate().WindowMargin.Value = 200;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(widthBefore - 200, vm.ImageWidth.Value, precision: 6);
    }

    [AvaloniaFact]
    public void Follow_BottomBarHides_FitsTheImageToTheRoomItLeaves()
    {
        Settings.WindowProperties.AutoFit = true;
        var (fitter, vm, window) = CreateShownWindow(800, 600, readScreen: () => Screen(1920, 1040));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 3000, 4000));
        vm.WindowSettings.ShowBottomBar.Value = true;
        Dispatcher.UIThread.RunJobs();
        var withBar = vm.ImageHeight.Value;

        vm.WindowSettings.ShowBottomBar.Value = false;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(withBar + SizeDefaults.BottombarHeight, vm.ImageHeight.Value, 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_InterfaceHides_FitsTheImageToTheRoomItLeaves()
    {
        Settings.WindowProperties.AutoFit = true;
        var (fitter, vm, window) = CreateShownWindow(800, 600, readScreen: () => Screen(1920, 1040));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 3000, 4000));
        Dispatcher.UIThread.RunJobs();
        var withBars = vm.ImageHeight.Value;

        vm.WindowSettings.ShowInterface.Value = false;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(withBars + SizeDefaults.MainTitlebarHeight + 2 + SizeDefaults.BottombarHeight, vm.ImageHeight.Value, 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_AutoFitTurnedOff_FitsTheImageInsideTheWindow()
    {
        Settings.WindowProperties.AutoFit = true;
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 1600, 600));
        Dispatcher.UIThread.RunJobs();
        var withAutoFit = vm.ImageWidth.Value;

        vm.WindowModeState.Value = vm.WindowModeState.Value.SetAutoFit(false);
        Dispatcher.UIThread.RunJobs();

        Assert.True(withAutoFit > ContentSize.Width, "AutoFit fits the image to the work area");
        Assert.Equal(ContentSize.Width, vm.ImageWidth.Value);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_WindowMinimized_FitsNothing()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        // Shown before following, so only the minimizing could fit it
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        using var following = fitter.Follow();

        vm.WindowModeState.Value = vm.WindowModeState.Value.OnNativeState(WindowMode.Minimized);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowMode.Minimized, vm.WindowModeState.Value.Mode);
        Assert.True(double.IsNaN(vm.ImageWidth.Value));
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ActiveTabTurned_FitsItsNewShape()
    {
        // 1600 by 400 fits the 800 by 600 window at half size; turned, its 1600 high side fits 600
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 1600, 400));
        Dispatcher.UIThread.RunJobs();
        var upright = vm.ImageWidth.Value;

        tab.Orientation.TurnRight();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(800, upright);
        Assert.Equal(600, vm.ImageWidth.Value, 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_TabInTheBackgroundTurned_FitsNothing()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var background = vm.WindowTabs.ActiveTab.Value;
        background.Display(Model("a.jpg", 1600, 400));
        var shown = vm.WindowTabs.CreateTab();
        Dispatcher.UIThread.RunJobs();
        vm.ImageWidth.Value = double.NaN;

        background.Orientation.TurnRight();
        Dispatcher.UIThread.RunJobs();

        Assert.Same(shown, vm.WindowTabs.ActiveTab.Value);
        Assert.True(double.IsNaN(vm.ImageWidth.Value));
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_InputChanges_PublishesTheFitWithCauseInput()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        fits.Clear();

        vm.WindowSettings.IsZoomedToFit.Value = true;
        Dispatcher.UIThread.RunJobs();

        // A window that is not AutoFit is fitted once more after layout, so one change can publish twice
        Assert.NotEmpty(fits);
        var fit = fits[^1];
        Assert.All(fits, published => Assert.Equal(FitCause.Input, published.Cause));
        Assert.Equal(vm.ImageWidth.Value, fit.Fit.Width);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_NewImageShown_FitsOnceAtSendWithCauseNewImage()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Send);

        var fit = Assert.Single(fits);
        Assert.Equal(FitCause.NewImage, fit.Cause);
        Assert.Equal(400, vm.ImageWidth.Value);
        fitter.Dispose();
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ShownFileRenamed_FitsNothing()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        var model = Model("a.jpg", 400, 300);
        tab.Display(model);
        Dispatcher.UIThread.RunJobs();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        tab.UpdateShownFile(model.FileInfo!.FullName, new FileInfo("b.jpg"));
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(fits);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_NewImageAndTurnTogether_FitsOncePerPriority()
    {
        // AutoFit, so the turn is not fitted once more after layout
        Settings.WindowProperties.AutoFit = true;
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);
        var tab = vm.WindowTabs.ActiveTab.Value;

        tab.Display(Model("a.jpg", 1600, 400));
        tab.Orientation.TurnRight();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([FitCause.NewImage, FitCause.Input], fits.Select(static fitted => fitted.Cause));
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_SwitchToATabStillLoading_FitsWhenItsImageShows()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);
        var loading = vm.WindowTabs.CreateTab();
        loading.SetLoading();
        Dispatcher.UIThread.RunJobs();
        var fitsWhileLoading = fits.Count;

        loading.Display(Model("b.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, fitsWhileLoading);
        var fit = Assert.Single(fits);
        Assert.Equal(FitCause.NewImage, fit.Cause);
        Assert.Equal(400, vm.ImageWidth.Value);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_TabClosesBeforeItsFit_PublishesNoNewImage()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var first = vm.WindowTabs.ActiveTab.Value;
        first.Display(Model("a.jpg", 400, 300));
        // Fitted while it is active, so its image is not new when it is shown again
        Dispatcher.UIThread.RunJobs();
        var second = vm.WindowTabs.CreateTab();
        Dispatcher.UIThread.RunJobs();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        // Closing it disposes it and shows the first tab, whose image is not new, so only that switch is fitted
        second.Display(Model("b.jpg", 200, 100));
        vm.WindowTabs.CloseTab(second);
        Dispatcher.UIThread.RunJobs();

        Assert.NotEmpty(fits);
        Assert.All(fits, fitted => Assert.Equal(FitCause.Input, fitted.Cause));
        Assert.Equal(400, vm.ImageWidth.Value);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_NewImageWhileMinimized_PublishesItAsNewImageOnRestore()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);
        vm.WindowModeState.Value = vm.WindowModeState.Value.OnNativeState(WindowMode.Minimized);
        Dispatcher.UIThread.RunJobs();

        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var fitsWhileMinimized = fits.Count;
        vm.WindowModeState.Value = vm.WindowModeState.Value.OnNativeState(WindowMode.Normal);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, fitsWhileMinimized);
        // The restore's Fit is the first that applies, so it carries the new image; the one after layout does not
        Assert.Equal(FitCause.NewImage, fits[0].Cause);
        Assert.Single(fits, static fitted => fitted.Cause is FitCause.NewImage);
        Assert.Equal(400, vm.ImageWidth.Value);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_NewImageInABackgroundTab_IsPublishedAsNewImageOnTheSwitchToIt()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var background = vm.WindowTabs.ActiveTab.Value;
        background.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var shown = vm.WindowTabs.CreateTab();
        shown.Display(Model("b.jpg", 200, 100));
        Dispatcher.UIThread.RunJobs();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        // As the folder watcher replaces its shown file while another tab is shown
        background.Display(Model("c.jpg", 300, 200));
        Dispatcher.UIThread.RunJobs();
        var fitsInTheBackground = fits.Count;
        vm.WindowTabs.SelectTab(background);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, fitsInTheBackground);
        Assert.Equal(FitCause.NewImage, fits[0].Cause);
        Assert.Single(fits, static fitted => fitted.Cause is FitCause.NewImage);
        Assert.Equal(300, vm.ImageWidth.Value);
        Assert.False(fitter.IsNewImageFitOwed(background));
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_TabSwitchedAwayBeforeItsNewImageIsFitted_IsPublishedAsNewImageOnTheSwitchBack()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var first = vm.WindowTabs.ActiveTab.Value;
        first.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var second = vm.WindowTabs.CreateTab();
        second.Display(Model("b.jpg", 200, 100));
        Dispatcher.UIThread.RunJobs();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        // Next pressed, then another tab chosen before the new image's Fit ran
        second.Display(Model("c.jpg", 300, 200));
        vm.WindowTabs.SelectTab(first);
        Dispatcher.UIThread.RunJobs();
        var causesOnTheFirstTab = fits.Select(static fitted => fitted.Cause).ToList();
        fits.Clear();
        vm.WindowTabs.SelectTab(second);
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain(FitCause.NewImage, causesOnTheFirstTab);
        Assert.Equal(FitCause.NewImage, fits[0].Cause);
        Assert.Single(fits, static fitted => fitted.Cause is FitCause.NewImage);
        Assert.Equal(300, vm.ImageWidth.Value);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_BackgroundTabWithANewImageCloses_FitsNothingAndForgetsIt()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var background = vm.WindowTabs.ActiveTab.Value;
        background.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var shown = vm.WindowTabs.CreateTab();
        shown.Display(Model("b.jpg", 200, 100));
        Dispatcher.UIThread.RunJobs();
        background.Display(Model("c.jpg", 300, 200));
        Dispatcher.UIThread.RunJobs();
        Assert.True(fitter.IsNewImageFitOwed(background));
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        vm.WindowTabs.CloseTab(background);
        var thrown = Record.Exception(() => Dispatcher.UIThread.RunJobs());

        Assert.Null(thrown);
        Assert.False(fitter.IsNewImageFitOwed(background));
        Assert.DoesNotContain(fits, static fitted => fitted.Cause is FitCause.NewImage);
        Assert.Equal(200, vm.ImageWidth.Value);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_BackgroundTabReordered_KeepsItsNewImageFitOwed()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var background = vm.WindowTabs.ActiveTab.Value;
        background.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var shown = vm.WindowTabs.CreateTab();
        shown.Display(Model("b.jpg", 200, 100));
        Dispatcher.UIThread.RunJobs();
        background.Display(Model("c.jpg", 300, 200));
        Dispatcher.UIThread.RunJobs();

        // Reordering takes the tab out of the collection and puts it back
        vm.WindowTabs.Reorder(background, 1);
        Dispatcher.UIThread.RunJobs();

        Assert.True(fitter.IsNewImageFitOwed(background));
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_FitterDisposedBeforeTheNewImagesFit_DoesNotThrow()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));

        fitter.Dispose();
        var thrown = Record.Exception(() => Dispatcher.UIThread.RunJobs());

        Assert.Null(thrown);
        // A disposed fitter applies no Fit that was posted before
        Assert.True(double.IsNaN(vm.ImageWidth.Value));
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_GalleryDocks_ReservesItsExtent()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Gallery.Initialize(_core.GallerySettings);
        tab.Display(Model("a.jpg", 1600, 1200));
        Dispatcher.UIThread.RunJobs();
        var heightBefore = vm.ImageHeight.Value;
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        tab.Gallery.Switcher.Start(docked: true);
        Dispatcher.UIThread.RunJobs();

        var extent = tab.Gallery.Appearance.Value.Extent;
        Assert.True(extent > 0);
        Assert.Contains(fits, static fitted => fitted.Cause is FitCause.Input);
        Assert.Equal(heightBefore - extent, vm.ImageHeight.Value, precision: 6);
        window.Close();
    }

    // Review Focus 2
    [AvaloniaFact]
    public void MoveTab_DockedToAWindowWithAnotherEdge_SitsAtThatEdge_AndTheWindowFitsOnce()
    {
        var (_, sourceVm, sourceWindow) = CreateShownWindow(800, 600);
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        vm.WindowSettings.Gallery.DockPosition.Value = GalleryDockPosition.Left;
        var tab = sourceVm.WindowTabs.CreateTab();
        tab.Gallery.Initialize(_core.GallerySettings);
        tab.Display(Model("a.jpg", 1600, 1200));
        tab.Gallery.Switcher.Start(docked: true);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(GalleryDockPosition.Bottom, tab.Gallery.Appearance.Value.Dock);
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        sourceVm.WindowTabs.MoveTab(tab, vm.WindowTabs);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(GalleryDockPosition.Left, tab.Gallery.Appearance.Value.Dock);
        Assert.True(tab.Gallery.IsLeftDocked.Value);
        Assert.False(tab.Gallery.IsBottomDocked.Value);
        var reserved = WindowFitter.GetReservedSpace(vm);
        Assert.True(reserved.GalleryWidth > 0);
        Assert.Equal(0, reserved.GalleryHeight);
        // One Fit, as a FitSoon gives it before the frame and again after layout: the one size, for the left edge,
        // and none for the edge it had before
        Assert.InRange(fits.Count, 1, 2);
        var fit = Assert.Single(fits.Select(static fitted => fitted.Fit).Distinct());
        Assert.True(fit.Width <= window.ClientSize.Width - reserved.GalleryWidth + 1e-6);
        window.Close();
        sourceWindow.Close();
    }

    [AvaloniaFact]
    public void GetReservedSpace_ComparingWithBarAtBottom_AddsItsThickness()
    {
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Bottom;
        var (_, vm, window) = CreateWindow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 300), Model("b.jpg", 400, 300));
        tab.SetComparing(true);
        Dispatcher.UIThread.RunJobs();

        tab.Comparison!.BarExtent.Value = 40;

        Assert.Equal(40, WindowFitter.GetReservedSpace(vm).GalleryHeight);
        Assert.Equal(0, WindowFitter.GetReservedSpace(vm).GalleryWidth);
        window.Close();
    }

    [AvaloniaFact]
    public void GetReservedSpace_NotComparing_ReservesNoBar()
    {
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Bottom;
        var (_, vm, window) = CreateWindow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 300), Model("b.jpg", 400, 300));
        tab.SetComparing(true);
        Dispatcher.UIThread.RunJobs();
        tab.Comparison!.BarExtent.Value = 40;

        tab.SetComparing(false);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, WindowFitter.GetReservedSpace(vm).GalleryHeight);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_BarExtentChanges_Fits()
    {
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Bottom;
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 1600, 1200), Model("b.jpg", 1600, 1200));
        tab.SetComparing(true);
        Dispatcher.UIThread.RunJobs();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);
        tab.Comparison!.BarExtent.Value = 0;
        Dispatcher.UIThread.RunJobs();
        var heightBefore = vm.ImageHeight.Value;

        tab.Comparison.BarExtent.Value = 40;
        Dispatcher.UIThread.RunJobs();

        // The shown window's own bar may measure itself as it lays out
        var extent = tab.Comparison.BarExtent.Value;
        Assert.True(extent > 0);
        Assert.Contains(fits, static fitted => fitted.Cause is FitCause.Input);
        Assert.Equal(heightBefore - extent, vm.ImageHeight.Value, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_GalleryHides_ReservesNothing()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Gallery.Initialize(_core.GallerySettings);
        tab.Display(Model("a.jpg", 1600, 1200));
        Dispatcher.UIThread.RunJobs();
        var heightBefore = vm.ImageHeight.Value;
        tab.Gallery.Switcher.Start(docked: true);
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.ImageHeight.Value < heightBefore);

        tab.Gallery.Switcher.Start(docked: false);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(heightBefore, vm.ImageHeight.Value, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_DockedGalleryItemSizeChanges_FitsAgain()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Gallery.Initialize(_core.GallerySettings);
        tab.Display(Model("a.jpg", 1600, 1200));
        tab.Gallery.Switcher.Start(docked: true);
        Dispatcher.UIThread.RunJobs();
        var heightBefore = vm.ImageHeight.Value;
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        vm.WindowSettings.Gallery.DockedGalleryItemSize.Value += 40;
        Dispatcher.UIThread.RunJobs();

        Assert.NotEmpty(fits);
        Assert.True(vm.ImageHeight.Value < heightBefore);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_AutoHideDockedGallery_ReclaimsTheSpaceEvenWhileExpanded()
    {
        Settings.WindowProperties.AutoFit = true;
        var (fitter, vm, window) = CreateShownWindow(800, 600, readScreen: () => Screen(1280, 760));
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Gallery.Initialize(_core.GallerySettings);
        tab.Display(Model("a.jpg", 1600, 1200));
        Dispatcher.UIThread.RunJobs();
        var full = (Width: vm.ImageWidth.Value, Height: vm.ImageHeight.Value, Scroll: vm.ScrollViewerHeight.Value);
        tab.Gallery.Switcher.Start(docked: true);
        Dispatcher.UIThread.RunJobs();
        var docked = vm.ImageHeight.Value;
        Assert.True(docked < full.Height);

        _core.GallerySettings.AutoHideDockedGallery.Value = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(full, (vm.ImageWidth.Value, vm.ImageHeight.Value, vm.ScrollViewerHeight.Value));
        tab.Gallery.Switcher.ToggleExpanded();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(full, (vm.ImageWidth.Value, vm.ImageHeight.Value, vm.ScrollViewerHeight.Value));
        tab.Gallery.Switcher.ToggleExpanded();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(full, (vm.ImageWidth.Value, vm.ImageHeight.Value, vm.ScrollViewerHeight.Value));

        _core.GallerySettings.AutoHideDockedGallery.Value = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(docked, vm.ImageHeight.Value);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_DockedGalleryExpandsAndCollapses_KeepsTheDockedReserve()
    {
        Settings.WindowProperties.AutoFit = true;
        var (fitter, vm, window) = CreateShownWindow(800, 600, readScreen: () => Screen(1280, 760));
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Gallery.Initialize(_core.GallerySettings);
        tab.Display(Model("a.jpg", 1600, 1200));
        tab.Gallery.Switcher.Start(docked: true);
        Dispatcher.UIThread.RunJobs();
        var docked = (vm.ImageWidth.Value, vm.ImageHeight.Value, vm.ScrollViewerHeight.Value);

        tab.Gallery.Switcher.ToggleExpanded();
        Dispatcher.UIThread.RunJobs();
        var expanded = (vm.ImageWidth.Value, vm.ImageHeight.Value, vm.ScrollViewerHeight.Value);
        tab.Gallery.Switcher.ToggleExpanded();
        Dispatcher.UIThread.RunJobs();
        var collapsed = (vm.ImageWidth.Value, vm.ImageHeight.Value, vm.ScrollViewerHeight.Value);

        Assert.Equal(GalleryMode.Docked, tab.Gallery.ShownMode.Value);
        Assert.Equal(docked, expanded);
        Assert.Equal(docked, collapsed);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ExpandedGalleryStopsReturningToDocked_GivesBackTheReserve()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Gallery.Initialize(_core.GallerySettings);
        tab.Display(Model("a.jpg", 1600, 1200));
        Dispatcher.UIThread.RunJobs();
        var heightWithoutGallery = vm.ImageHeight.Value;
        tab.Gallery.Switcher.Start(docked: true);
        tab.Gallery.Switcher.ToggleExpanded();
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.ImageHeight.Value < heightWithoutGallery);

        // Expanded still, but it now gives back Closed
        _ = tab.Gallery.Switcher.ToggleDocked();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(GalleryMode.Expanded, tab.Gallery.ShownMode.Value);
        Assert.Equal(heightWithoutGallery, vm.ImageHeight.Value, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_GalleryInABackgroundTab_FitsNothing()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var background = vm.WindowTabs.ActiveTab.Value;
        background.Gallery.Initialize(_core.GallerySettings);
        background.Display(Model("a.jpg", 1600, 1200));
        var shown = vm.WindowTabs.CreateTab();
        Dispatcher.UIThread.RunJobs();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        background.Gallery.Switcher.Start(docked: true);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(shown, vm.WindowTabs.ActiveTab.Value);
        Assert.Empty(fits);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_CropOpens_FitsWithoutTheGallery()
    {
        // Guards the gallery hiding; Follow_CropOpensBeforeAnyFit_FitsBeforeTheCropLaysOut proves the Tab View input
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Gallery.Initialize(_core.GallerySettings);
        tab.Display(Model("a.jpg", 1600, 1200));
        Dispatcher.UIThread.RunJobs();
        var heightWithoutGallery = vm.ImageHeight.Value;
        tab.Gallery.Switcher.Start(docked: true);
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.ImageHeight.Value < heightWithoutGallery);
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        tab.Crop = new CropViewModel(tab.Zoom, 2, 2);
        Dispatcher.UIThread.RunJobs();

        Assert.NotEmpty(fits);
        Assert.Equal(heightWithoutGallery, vm.ImageHeight.Value, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_CropCloses_FitsWithTheGalleryBack()
    {
        // Guards the gallery hiding; Follow_CropOpensBeforeAnyFit_FitsBeforeTheCropLaysOut proves the Tab View input
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Gallery.Initialize(_core.GallerySettings);
        tab.Display(Model("a.jpg", 1600, 1200));
        tab.Gallery.Switcher.Start(docked: true);
        Dispatcher.UIThread.RunJobs();
        var heightWithGallery = vm.ImageHeight.Value;
        tab.Crop = new CropViewModel(tab.Zoom, 2, 2);
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.ImageHeight.Value > heightWithGallery);
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        tab.Crop = null;
        Dispatcher.UIThread.RunJobs();

        Assert.NotEmpty(fits);
        Assert.Equal(heightWithGallery, vm.ImageHeight.Value, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_CropOpensBeforeAnyFit_FitsBeforeTheCropLaysOut()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Model = Model("a.jpg", 1600, 1200);
        Assert.True(double.IsNaN(vm.ImageWidth.Value));

        tab.Crop = new CropViewModel(tab.Zoom, 2, 2);
        Dispatcher.UIThread.RunJobs(DispatcherPriority.Normal);

        Assert.False(double.IsNaN(vm.ImageWidth.Value));
        fitter.Dispose();
        window.Close();
    }

    [AvaloniaFact]
    public void Dispose_WithAFitPending_LetsItRunAfterTheTabsAreTornDownWithoutThrowing()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600);
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        // An input posts a Fit at Normal and, in a Fixed Window, one at Background after layout
        vm.WindowSettings.IsZoomedToFit.Value = !vm.WindowSettings.IsZoomedToFit.Value;

        // As closing the window does: the fitter ends, the tabs are released, the posted Fits still run
        fitter.Dispose();
        vm.WindowTabs.TearDown();
        var exception = Record.Exception(static () => Dispatcher.UIThread.RunJobs());

        Assert.Null(exception);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_FixedWindowContentResizes_FitsTheImageToIt()
    {
        var content = new Subject<Size>();
        var contentSize = new Size(800, 600);
        var (fitter, vm, window) = CreateShownWindow(800, 600, () => contentSize, content);
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 1600, 1200));
        Dispatcher.UIThread.RunJobs();
        var heightBefore = vm.ImageHeight.Value;

        contentSize = new Size(800, 400);
        content.OnNext(contentSize);
        Dispatcher.UIThread.RunJobs();

        Assert.True(vm.ImageHeight.Value < heightBefore);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_AutoFitWindowContentResizes_FitsNothing()
    {
        var content = new Subject<Size>();
        var contentSize = new Size(800, 600);
        var (fitter, vm, window) = CreateShownWindow(800, 600, () => contentSize, content);
        vm.WindowModeState.Value = vm.WindowModeState.Value.SetAutoFit(true);
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 1600, 1200));
        Dispatcher.UIThread.RunJobs();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        contentSize = new Size(800, 400);
        content.OnNext(contentSize);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(fits);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_AttachedBeforeTheMode_FullscreenStartFits()
    {
        // Before the window is made, which takes the mode it starts in from the settings record then
        Settings.WindowProperties.Fullscreen = true;
        var (fitter, vm, window) = CreateWindow(() => Screen(1280, 720));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 4000, 300));
        Dispatcher.UIThread.RunJobs();
        // Fitted to the 800 wide content before the mode starts
        Assert.Equal(ContentSize.Width, vm.ImageWidth.Value);
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);
        var switcher = new WindowModeSwitcher(window, new NativeStateAdapter());

        switcher.Start(isAppStart: true);
        Dispatcher.UIThread.RunJobs();

        // The starting mode is a Fit input like any later one: the image fills the whole screen, not the work area
        Assert.True(vm.IsFullscreen.Value);
        Assert.NotEmpty(fits);
        Assert.Equal(1280, vm.ImageWidth.Value, precision: 6);
    }

    [AvaloniaFact]
    public void MoveToScreenOrigin_SecondScalingScreen_PutsTheWindowAtItsOriginInPixels()
    {
        var screen = Screen(2560, 1400) with { X = 1920, Y = 0, WorkingAreaX = 1920, Scaling = 1.5 };
        var (fitter, _, window) = CreateShownWindow(800, 600, readScreen: () => screen);
        window.Position = new PixelPoint(100, 100);

        fitter.MoveToScreenOrigin();

        Assert.Equal(2880, window.Position.X);
        Assert.Equal(0, window.Position.Y);
    }

    [AvaloniaFact]
    public void IsOnAnotherScreen_AfterTheWindowMovesToAnotherMonitor_IsTrueUntilItIsFittedThere()
    {
        var screen = Screen(1920, 1040);
        var changes = new Subject<Unit>();
        var (fitter, vm, _) = CreateWindow(() => screen, screenChanges: changes);
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        var beforeFitting = fitter.IsOnAnotherScreen();
        Dispatcher.UIThread.RunJobs();
        var afterFitting = fitter.IsOnAnotherScreen();

        screen = Screen(2560, 1400) with { X = 1920, WorkingAreaX = 1920 };
        var afterMoving = fitter.IsOnAnotherScreen();
        changes.OnNext(Unit.Default);
        Dispatcher.UIThread.RunJobs();

        Assert.False(beforeFitting);
        Assert.False(afterFitting);
        Assert.True(afterMoving);
        Assert.False(fitter.IsOnAnotherScreen());
    }

    [AvaloniaFact]
    public void Follow_ScalingChanges_FitsAgainstTheNewScreen()
    {
        var screen = Screen(1920, 1040);
        var changes = new Subject<Unit>();
        var (fitter, vm, window) = CreateWindow(() => screen, screenChanges: changes);
        // AutoFit sizes the image against the screen
        vm.WindowModeState.Value = vm.WindowModeState.Value.SetAutoFit(true);
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 4000, 3000));
        Dispatcher.UIThread.RunJobs();
        var widthBefore = vm.ImageWidth.Value;

        screen = Screen(1280, 700);
        changes.OnNext(Unit.Default);
        Dispatcher.UIThread.RunJobs();

        Assert.True(vm.ImageWidth.Value < widthBefore);
        Assert.False(fitter.IsOnAnotherScreen());
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_WindowMovesToAnotherScreen_FitsThere()
    {
        var screen = Screen(1920, 1040);
        var changes = new Subject<Unit>();
        var (fitter, vm, window) = CreateWindow(() => screen, screenChanges: changes);
        // AutoFit, so the one Fit before the frame is the only one
        vm.WindowModeState.Value = vm.WindowModeState.Value.SetAutoFit(true);
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        screen = Screen(2560, 1400) with { X = 1920, WorkingAreaX = 1920 };
        changes.OnNext(Unit.Default);
        Dispatcher.UIThread.RunJobs();

        Assert.Single(fits);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_WindowMovesOnTheSameScreen_FitsNothing()
    {
        var changes = new Subject<Unit>();
        var (fitter, vm, window) = CreateWindow(() => Screen(1920, 1040), screenChanges: changes);
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);

        changes.OnNext(Unit.Default);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(fits);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_FitGrowsTheWindowWithStayCentered_StaysCentered()
    {
        var screen = Screen(1920, 1040);
        var (fitter, vm, window) = CreateShownAutoFitWindow(() => screen);
        vm.WindowSettings.IsStayingCentered.Value = true;
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(100, 50);

        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 800, 600));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(800, 600), window.ClientSize);
        var centered = WindowPlacement.Centered(screen, 800, 600);
        Assert.Equal(new PixelPoint(centered.X, centered.Y), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_FitGrowsTheWindowWithoutStayCentered_KeepsItsCenter()
    {
        var (fitter, vm, window) = CreateShownAutoFitWindow(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(500, 300);
        var centerBefore = CenterOf(window);

        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 800, 600));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(800, 600), window.ClientSize);
        Assert.Equal(centerBefore, CenterOf(window));
        window.Close();
    }

    [AvaloniaFact]
    public void Placement_StayCenteredInOneMainWindow_OnlyThatWindowIsCentered()
    {
        var screen = Screen(1920, 1040);
        var (firstFitter, firstVm, first) = CreateShownAutoFitWindow(() => screen);
        var (secondFitter, secondVm, second) = CreateShownAutoFitWindow(() => screen);
        using var followingFirst = firstFitter.Follow();
        using var followingSecond = secondFitter.Follow();
        firstVm.WindowSettings.IsStayingCentered.Value = true;
        firstVm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        secondVm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        first.Position = new PixelPoint(100, 50);
        second.Position = new PixelPoint(500, 300);
        var secondCenterBefore = CenterOf(second);

        firstVm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 800, 600));
        secondVm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 800, 600));
        Dispatcher.UIThread.RunJobs();

        var centered = WindowPlacement.Centered(screen, 800, 600);
        Assert.Equal(new PixelPoint(centered.X, centered.Y), first.Position);
        Assert.Equal(new Size(800, 600), second.ClientSize);
        Assert.Equal(secondCenterBefore, CenterOf(second));
        first.Close();
        second.Close();
    }

    [AvaloniaFact]
    public void Follow_FixedWindowResizes_IsNotMoved()
    {
        var (fitter, vm, window) = CreateShownWindow(400, 300, readScreen: () => Screen(1920, 1040));
        vm.WindowSettings.IsStayingCentered.Value = true;
        using var following = fitter.Follow();
        window.Position = new PixelPoint(100, 50);

        window.Width = 800;
        window.Height = 600;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(800, 600), window.ClientSize);
        Assert.Equal(new PixelPoint(100, 50), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_FullscreenFit_IsNotMoved()
    {
        var (fitter, vm, window) = CreateShownAutoFitWindow(() => Screen(1920, 1040));
        vm.WindowSettings.IsStayingCentered.Value = true;
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        vm.WindowModeState.Value = vm.WindowModeState.Value.ToggleFullscreen();
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(100, 50);

        // A fullscreen window takes the size of its screen
        window.Width = 1920;
        window.Height = 1080;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(1920, 1080), window.ClientSize);
        Assert.Equal(new PixelPoint(100, 50), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_NativelyMaximizedWindowResizes_IsNotMoved()
    {
        var (fitter, vm, window) = CreateShownAutoFitWindow(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(100, 50);
        // The operating system maximizes it, as Win+Up does, and its Window Mode follows only later. For one WM_SIZE,
        // Win32 sets the new client size first and the native state right after it, once the size's handlers ran,
        // the fitter's among them
        var modesWhenResized = new List<WindowMode>();
        var statesWhenResized = new List<WindowState>();
        using var maximizing = window.GetPropertyChangedObservable(Window.ClientSizeProperty).ToObservable()
            .Subscribe(_ =>
            {
                modesWhenResized.Add(vm.WindowModeState.Value.Mode);
                statesWhenResized.Add(window.WindowState);
                window.WindowState = WindowState.Maximized;
            });

        window.SizeToContent = SizeToContent.Manual;
        window.Width = 1920;
        window.Height = 1040;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([WindowMode.Normal], modesWhenResized);
        Assert.Equal([WindowState.Normal], statesWhenResized);
        Assert.Equal(new Size(1920, 1040), window.ClientSize);
        Assert.Equal(new PixelPoint(100, 50), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_Placed_PublishesTheNewSize()
    {
        var (fitter, vm, window) = CreateShownAutoFitWindow(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(500, 300);
        var placed = new List<Size>();
        using var listening = fitter.Placed.Subscribe(placed.Add);

        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 800, 600));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([new Size(800, 600)], placed);
        window.Close();
    }

    [AvaloniaFact]
    public void DesktopMovesWindows_ResizeAfterAPush_ReturnsToTheSettledCenter()
    {
        var (fitter, vm, window) = CreateWindowTheDesktopMoves();
        using var following = fitter.Follow();
        ShowImage(vm, 400, 300);
        MoveByDrag(fitter, window, new PixelPoint(1500, 300));
        var settled = CenterOf(window);

        ShowImage(vm, 1000, 600);
        // It would hang off the right edge around its center, so it is kept inside the work area
        Assert.Equal(new PixelPoint(920, 150), window.Position);
        // As a window manager does with a panel on the right that PicView is not told of
        window.Position = new PixelPoint(800, 150);
        Dispatcher.UIThread.RunJobs();
        ShowImage(vm, 400, 300);

        Assert.Equal(settled, CenterOf(window));
        window.Close();
    }

    [AvaloniaFact]
    public void DesktopMovesWindows_PushedBeforePicViewLearnsTheNewSize_KeepsTheSettledCenter()
    {
        var (fitter, vm, window) = CreateWindowTheDesktopMoves();
        using var following = fitter.Follow();
        ShowImage(vm, 400, 300);
        MoveByDrag(fitter, window, new PixelPoint(1500, 300));
        var settled = CenterOf(window);

        // The desktop reports the new position together with the new size, before PicView places the window
        using (window.GetPropertyChangedObservable(TopLevel.ClientSizeProperty).ToObservable()
                   .Subscribe(_ => window.Position = new PixelPoint(700, 100)))
        {
            ShowImage(vm, 1000, 600);
        }

        Assert.Equal(new PixelPoint(920, 150), window.Position);
        ShowImage(vm, 400, 300);
        Assert.Equal(settled, CenterOf(window));
        window.Close();
    }

    [AvaloniaFact]
    public void DesktopMovesWindows_ADragAfterAResize_BecomesTheNewCenter()
    {
        var (fitter, vm, window) = CreateWindowTheDesktopMoves();
        using var following = fitter.Follow();
        ShowImage(vm, 400, 300);

        MoveByDrag(fitter, window, new PixelPoint(600, 400));
        ShowImage(vm, 800, 600);

        Assert.Equal(new PixelPoint(400, 250), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public async Task DesktopMovesWindows_AMoveLongAfterAResize_BecomesTheNewCenter()
    {
        // As the user moves a window with the keyboard or Alt and the pointer, which PicView is not told of
        var (fitter, vm, window) = CreateWindowTheDesktopMoves(TimeSpan.FromMilliseconds(20));
        using var following = fitter.Follow();
        ShowImage(vm, 400, 300);

        await Task.Delay(100, TestContext.Current.CancellationToken);
        window.Position = new PixelPoint(600, 400);
        Dispatcher.UIThread.RunJobs();
        ShowImage(vm, 800, 600);

        Assert.Equal(new PixelPoint(400, 250), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void DesktopMovesWindows_CenteredByPicView_BecomesTheNewCenter()
    {
        var (fitter, vm, window) = CreateWindowTheDesktopMoves();
        using var following = fitter.Follow();
        ShowImage(vm, 400, 300);
        MoveByDrag(fitter, window, new PixelPoint(100, 50));

        ShowImage(vm, 600, 400);
        fitter.Center();
        ShowImage(vm, 400, 300);

        Assert.Equal(new PixelPoint(760, 370), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void DesktopMovesWindows_ReturnsFromFullscreenAtAnotherPlace_KeepsItsHorizontalCenter()
    {
        var (fitter, vm, window) = CreateWindowTheDesktopMoves();
        using var following = fitter.Follow();
        ShowImage(vm, 400, 300);
        MoveByDrag(fitter, window, new PixelPoint(1000, 300));
        ShowImage(vm, 600, 400);
        var switcher = new WindowModeSwitcher(window, new NativeStateAdapter());

        switcher.ToggleFullscreen();
        Dispatcher.UIThread.RunJobs();
        switcher.ToggleFullscreen();
        // The desktop gives the window back at the left edge
        window.Position = new PixelPoint(0, 0);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new PixelPoint(900, 320), window.Position);
        ShowImage(vm, 400, 300);
        Assert.Equal(new PixelPoint(1000, 370), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void DesktopMovesWindows_SizeArrivesBetweenWindowModes_KeepsTheSettledCenter()
    {
        var (fitter, vm, window) = CreateWindowTheDesktopMoves();
        using var following = fitter.Follow();
        ShowImage(vm, 400, 300);
        MoveByDrag(fitter, window, new PixelPoint(1000, 300));

        // X11 tells a window its Normal size only after PicView placed it at the size it had in fullscreen
        window.IsChangingWindowState = true;
        window.Position = new PixelPoint(0, 0);
        ShowImage(vm, 600, 400);
        window.IsChangingWindowState = false;

        Assert.Equal(new PixelPoint(900, 250), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void DesktopMovesWindows_TellsLaterThatItMovedTheWindow_PublishesPlacedOnlyThen()
    {
        var (fitter, vm, window) = CreateWindowTheDesktopMoves(TimeSpan.FromMinutes(1));
        using var following = fitter.Follow();
        ShowImage(vm, 400, 300);
        MoveByDrag(fitter, window, new PixelPoint(600, 400));
        var placed = new List<(Size Size, PixelPoint Position)>();
        using var listening = fitter.Placed.Subscribe(size => placed.Add((size, window.Position)));

        using (var desktop = new DesktopThatAnswersLater(window))
        {
            ShowImage(vm, 800, 600);
            Assert.Equal(new PixelPoint(600, 400), window.Position);
            Assert.Empty(placed);

            desktop.Answer();
        }

        Assert.Equal([(new Size(800, 600), new PixelPoint(400, 250))], placed);
        window.Close();
    }

    [AvaloniaFact]
    public void DesktopMovesWindows_ResizedAgainBeforeItTellsOfTheMove_PublishesPlacedForTheLastSize()
    {
        var (fitter, vm, window) = CreateWindowTheDesktopMoves(TimeSpan.FromMinutes(1));
        using var following = fitter.Follow();
        ShowImage(vm, 400, 300);
        MoveByDrag(fitter, window, new PixelPoint(600, 400));
        var placed = new List<(Size Size, PixelPoint Position)>();
        using var listening = fitter.Placed.Subscribe(size => placed.Add((size, window.Position)));

        using (var desktop = new DesktopThatAnswersLater(window))
        {
            ShowImage(vm, 800, 600);
            ShowImage(vm, 600, 400);

            desktop.Answer();
        }

        Assert.Equal([(new Size(600, 400), new PixelPoint(500, 350))], placed);
        window.Close();
    }

    [AvaloniaFact]
    public async Task DesktopMovesWindows_WindowGetsThereLongAfter_PublishesNoPlaced()
    {
        // As when the desktop did not move it, and the user happens to
        var (fitter, vm, window) = CreateWindowTheDesktopMoves(TimeSpan.FromMilliseconds(20));
        using var following = fitter.Follow();
        ShowImage(vm, 400, 300);
        MoveByDrag(fitter, window, new PixelPoint(600, 400));
        var placed = new List<Size>();
        using var listening = fitter.Placed.Subscribe(placed.Add);

        using (var desktop = new DesktopThatAnswersLater(window))
        {
            ShowImage(vm, 800, 600);
            await Task.Delay(100, TestContext.Current.CancellationToken);

            desktop.Answer();
        }

        Assert.Equal(new PixelPoint(400, 250), window.Position);
        Assert.Empty(placed);
        window.Close();
    }

    // Wayland keeps the top left corner of a window that changes its size, and tells no one where that is
    [AvaloniaFact]
    public void DesktopPlacesWindows_ResizeForAnImage_ShiftsAroundTheCenter()
    {
        WithDesktopThatPlaces(static (desktop, _, vm, _) =>
        {
            ShowDrawnImage(vm, 800, 600);
            Assert.Equal([(-200, -150)], desktop.Shifts);

            ShowDrawnImage(vm, 400, 300);
            Assert.Equal([(-200, -150), (200, 150)], desktop.Shifts);
        });
    }

    [AvaloniaFact]
    public void DesktopPlacesWindows_ResizeForAnImage_ShiftsBeforeTheNewSizeIsDrawn()
    {
        WithDesktopThatPlaces(static (desktop, _, vm, window) =>
        {
            var shiftsAsTheFrameLeaves = -1;
            using var resizes = window.GetPropertyChangedObservable(Window.ClientSizeProperty).ToObservable()
                .Subscribe(_ => ElementComposition.GetElementVisual(window)!.Compositor.RequestCompositionUpdate(
                    () => shiftsAsTheFrameLeaves = desktop.Shifts.Count));

            ShowDrawnImage(vm, 800, 600);

            // A later shift would show the window in the wrong place first, or not move it at all
            Assert.Equal(1, shiftsAsTheFrameLeaves);
        });
    }

    // GNOME repeats the size it knows as a window comes to the front, which PicView may get to only once it has fitted the
    // next image
    [AvaloniaFact]
    public void DesktopPlacesWindows_OldSizeComesInOnceTheNewOneIsDrawn_MovesNoFurther()
    {
        WithDesktopThatPlaces(static (desktop, _, vm, window) =>
        {
            var told = (WindowToldItsSize)window;
            vm.WindowTabs.ActiveTab.Value.Display(Model("800x600.jpg", 800, 600));
            // Fitted, and its frame has left, while what follows the layout is still to come
            RunJobsAheadOfBackground();
            Assert.Equal(new Size(800, 600), window.ClientSize);
            Assert.Equal((-200, -150), desktop.Moved);

            told.Tell(new Size(400, 300));
            told.Tell(new Size(800, 600));
            DrawFrame();

            Assert.Equal(new Size(800, 600), window.ClientSize);
            Assert.Equal((-200, -150), desktop.Moved);
        }, new WindowToldItsSize());

        static void RunJobsAheadOfBackground()
        {
            for (var i = 0; i < 3; i++)
            {
                Dispatcher.UIThread.RunJobs(DispatcherPriority.Input);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            }
        }
    }

    [AvaloniaFact]
    public void DesktopPlacesWindows_ThereAndBackThroughOddSizes_EndsWhereItStarted()
    {
        WithDesktopThatPlaces(static (desktop, _, vm, _) =>
        {
            ShowDrawnImage(vm, 801, 601);
            ShowDrawnImage(vm, 633, 477);
            ShowDrawnImage(vm, 951, 333);
            ShowDrawnImage(vm, 400, 300);

            Assert.Equal(4, desktop.Shifts.Count);
            Assert.Equal((0, 0), (desktop.Shifts.Sum(static s => s.X), desktop.Shifts.Sum(static s => s.Y)));
        });
    }

    [AvaloniaFact]
    public void DesktopPlacesWindows_SizeFromTheDesktop_StaysWhereItPutTheWindow()
    {
        WithDesktopThatPlaces(static (desktop, _, vm, window) =>
        {
            // As it does with a window dragged to half of the screen, and back
            window.SizeToContent = SizeToContent.Manual;
            (window.Width, window.Height) = (960, 1040);
            Dispatcher.UIThread.RunJobs();
            (window.Width, window.Height) = (400, 300);
            Dispatcher.UIThread.RunJobs();
            DrawFrame();
            Assert.Equal(new Size(400, 300), window.ClientSize);
            Assert.Empty(desktop.Shifts);

            (window.Width, window.Height) = (960, 1040);
            Dispatcher.UIThread.RunJobs();
            (window.Width, window.Height) = (double.NaN, double.NaN);
            ShowDrawnImage(vm, 800, 600);
            Assert.Equal([(80, 220)], desktop.Shifts);
        });
    }

    [AvaloniaTheory]
    [InlineData(400, 300, 0, 0)]
    [InlineData(800, 600, -200, -150)]
    public void DesktopPlacesWindows_ReturnsFromFullscreen_ShiftsFromTheSizeItHadBefore(uint width, uint height,
        int x, int y)
    {
        WithDesktopThatPlaces((desktop, _, vm, window) =>
        {
            var switcher = new WindowModeSwitcher(window, new NativeStateAdapter());
            switcher.ToggleFullscreen();
            Dispatcher.UIThread.RunJobs();
            (window.Width, window.Height) = (1920, 1080);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new Size(1920, 1080), window.ClientSize);
            ShowDrawnImage(vm, width, height);

            // The desktop gives it back the size it had, and PicView the one the image needs
            switcher.ToggleFullscreen();
            (window.Width, window.Height) = (400, 300);
            Dispatcher.UIThread.RunJobs();
            (window.Width, window.Height) = (double.NaN, double.NaN);
            Dispatcher.UIThread.RunJobs();

            DrawFrame();

            Assert.Equal(new Size(width, height), window.ClientSize);
            Assert.Equal((x, y), (desktop.Shifts.Sum(static s => s.X), desktop.Shifts.Sum(static s => s.Y)));
        });
    }

    [AvaloniaFact]
    public void DesktopPlacesWindows_AutoFitTurnsOn_ShiftsFromTheSizeTheUserGave()
    {
        WithDesktopThatPlaces(static (desktop, _, _, window) =>
        {
            var switcher = new WindowModeSwitcher(window, new NativeStateAdapter());
            switcher.SetAutoFit(false);
            Dispatcher.UIThread.RunJobs();
            (window.Width, window.Height) = (600, 500);
            Dispatcher.UIThread.RunJobs();
            DrawFrame();
            Assert.Empty(desktop.Shifts);

            (window.Width, window.Height) = (double.NaN, double.NaN);
            switcher.SetAutoFit(true);
            Dispatcher.UIThread.RunJobs();
            DrawFrame();

            Assert.Equal(new Size(400, 300), window.ClientSize);
            Assert.Equal((100, 100), (desktop.Shifts.Sum(static s => s.X), desktop.Shifts.Sum(static s => s.Y)));
        });
    }

    [AvaloniaFact]
    public void PicViewPlacesWindows_ResizeForAnImage_ShiftsNothing()
    {
        WithDesktopThatPlaces(static (desktop, _, vm, window) =>
        {
            window.Position = new PixelPoint(500, 300);
            var center = CenterOf(window);

            ShowDrawnImage(vm, 800, 600);

            Assert.Empty(desktop.Shifts);
            Assert.Equal(center, CenterOf(window));
        }, placesWindows: true);
    }

    /// <summary>
    /// Runs <paramref name="check"/> on an AutoFit window that shows an image of 400 by 300.
    /// </summary>
    private void WithDesktopThatPlaces(Action<PlacingDesktop, WindowFitter, MainWindowViewModel, MainWindow> check,
        TestMainWindow? shown = null, bool placesWindows = false)
    {
        var desktop = new PlacingDesktop { PlacesWindows = placesWindows };
        var previous = Application.Current!.DataContext;
        Application.Current.DataContext = new CoreViewModel(desktop, _ => new ImageModel());
        try
        {
            var (fitter, vm, window) = CreateShownAutoFitWindow(() => Screen(1920, 1040), shown);
            // The window is as large as its image, without the bars' room
            vm.WindowSettings.ShowInterface.Value = false;
            using var following = fitter.Follow();
            ShowDrawnImage(vm, 400, 300);
            desktop.StartOver();
            check(desktop, fitter, vm, window);
            window.Close();
        }
        finally
        {
            Application.Current.DataContext = previous;
        }
    }

    // The headless platform gives a new size only in a later job
    private sealed class WindowToldItsSize() : TestMainWindow(new NativeStateAdapter())
    {
        public void Tell(Size size) => ClientSize = size;
    }

    private sealed class PlacingDesktop : TestTabServices.OrdinalPlatform, IPlatformSpecificService, IWindowShifter
    {
        public bool PlacesWindows { get; init; }

        public List<(int X, int Y)> Shifts { get; } = [];

        /// <summary>
        /// How far the window went. Of the shifts asked for before a frame only the last one counts, as on Wayland.
        /// </summary>
        public (int X, int Y) Moved { get; private set; }

        private (int X, int Y)? _withNextFrame;

        public void StartOver()
        {
            Shifts.Clear();
            Moved = default;
        }

        public void Shift(Window window, int x, int y)
        {
            Shifts.Add((x, y));
            if (_withNextFrame is null)
            {
                ElementComposition.GetElementVisual(window)!.Compositor.RequestCompositionUpdate(() =>
                {
                    Moved = (Moved.X + _withNextFrame!.Value.X, Moved.Y + _withNextFrame.Value.Y);
                    _withNextFrame = null;
                });
            }

            _withNextFrame = (x, y);
        }
    }

    private static void ShowImage(MainWindowViewModel vm, uint width, uint height)
    {
        vm.WindowTabs.ActiveTab.Value.Display(Model($"{width}x{height}.jpg", width, height));
        Dispatcher.UIThread.RunJobs();
    }

    private static void ShowDrawnImage(MainWindowViewModel vm, uint width, uint height)
    {
        ShowImage(vm, width, height);
        DrawFrame();
    }

    // The headless platform draws only when told, and a frame waits for the one before it
    private static void DrawFrame()
    {
        for (var i = 0; i < 2; i++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void MoveByDrag(WindowFitter fitter, Window window, PixelPoint position)
    {
        fitter.OnDraggedByUser();
        window.Position = position;
        Dispatcher.UIThread.RunJobs();
    }

    private (WindowFitter Fitter, MainWindowViewModel Vm, MainWindow Window) CreateWindowTheDesktopMoves(
        TimeSpan? desktopMoveTime = null) =>
        CreateShownAutoFitWindow(() => Screen(1920, 1040), new WindowTheDesktopMoves(), desktopMoveTime);

    private sealed class WindowTheDesktopMoves() : TestMainWindow(new NativeStateAdapter())
    {
        public override bool DesktopMovesWindows => true;
    }

    // Keeps the window where it is, and moves it to each place it was asked for, in order, once told to answer: X11 tells
    // a window that it moved only after the window manager moved it
    private sealed class DesktopThatAnswersLater : IDisposable
    {
        private readonly Window _window;
        private readonly PixelPoint _start;
        private readonly List<PixelPoint> _asked = [];
        private bool _isAnswering;

        public DesktopThatAnswersLater(Window window)
        {
            _window = window;
            _start = window.Position;
            window.PositionChanged += OnMoved;
        }

        public void Answer()
        {
            _isAnswering = true;
            foreach (var position in _asked)
            {
                _window.Position = position;
                Dispatcher.UIThread.RunJobs();
            }
        }

        public void Dispose() => _window.PositionChanged -= OnMoved;

        private void OnMoved(object? sender, PixelPointEventArgs e)
        {
            if (_isAnswering || _window.Position == _start)
            {
                return;
            }

            _asked.Add(_window.Position);
            _window.Position = _start;
        }
    }

    [AvaloniaFact]
    public void Follow_FixedWindowLeavesMaximized_KeepsTheSizeTheDesktopGivesItBeforeItsMode()
    {
        using var contentBounds = new Subject<Size>();
        var (fitter, vm, window) = CreateMaximizedWindowThatWaits(contentBounds);
        using var following = fitter.Follow();
        ShowImage(vm, 400, 300);

        window.WindowModeSwitcher.ToggleMaximized();
        window.Width = 640;
        window.Height = 480;
        contentBounds.OnNext(new Size(640, 480));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowMode.Maximized, vm.WindowModeState.CurrentValue.Mode);
        window.WindowState = WindowState.Normal;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(WindowMode.Normal, vm.WindowModeState.CurrentValue.Mode);
        Assert.Equal(new Size(640, 480), new Size(window.Width, window.Height));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Follow_FullscreenOrMaximizedWhereTheDesktopAnswersLater_SetsNoLimit(bool isFullscreen)
    {
        // GNOME takes new limits for a window as large as its screen for a request to go fullscreen, and gives a
        // fullscreen window the size of another screen before PicView knows that it is there
        using var contentBounds = new Subject<Size>();
        var (fitter, vm, window) = CreateMaximizedWindowThatWaits(contentBounds);
        using var following = fitter.Follow();
        if (isFullscreen)
        {
            window.WindowModeSwitcher.ToggleFullscreen();
            window.WindowState = WindowState.FullScreen;
        }

        ShowImage(vm, 400, 300);

        Assert.Equal(400, vm.ImageWidth.Value);
        Assert.Equal((double.NaN, double.NaN), (vm.WindowMaxWidth.Value, vm.WindowMaxHeight.Value));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Follow_FixedWindowRestoredByTheDesktop_KeepsTheSizeItGivesBeforeTheModeFollows(bool isFullscreen)
    {
        using var contentBounds = new Subject<Size>();
        var (fitter, vm, window) = CreateMaximizedWindowThatWaits(contentBounds);
        using var following = fitter.Follow();
        if (isFullscreen)
        {
            window.WindowModeSwitcher.ToggleFullscreen();
            window.WindowState = WindowState.FullScreen;
        }

        ShowImage(vm, 400, 300);

        // As Alt+F10 in GNOME: the Window Mode follows with the next frame, which a headless window does not draw
        window.WindowState = WindowState.Normal;
        window.Width = 640;
        window.Height = 480;
        contentBounds.OnNext(new Size(640, 480));
        ShowImage(vm, 200, 100);

        Assert.Equal(new Size(640, 480), new Size(window.Width, window.Height));
        window.WindowModeSwitcher.OnNativeStateAsync(WindowState.Normal);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(WindowMode.Normal, vm.WindowModeState.CurrentValue.Mode);
        Assert.Equal(new Size(640, 480), new Size(window.Width, window.Height));
        Assert.Equal(200, vm.ImageWidth.Value);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_NewImageWhileTheDesktopIsAsked_IsFittedAsNewOnceItAnswers()
    {
        using var contentBounds = new Subject<Size>();
        var (fitter, vm, window) = CreateMaximizedWindowThatWaits(contentBounds);
        using var following = fitter.Follow();
        ShowImage(vm, 400, 300);
        var causes = new List<FitCause>();
        using var fits = fitter.Fits.Subscribe(fitted => causes.Add(fitted.Cause));

        window.WindowModeSwitcher.ToggleMaximized();
        ShowImage(vm, 200, 100);
        Assert.Empty(causes);
        window.WindowState = WindowState.Normal;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(FitCause.NewImage, causes[0]);
        Assert.Equal(200, vm.ImageWidth.Value);
        window.Close();
    }

    // A Fixed Window, maximized, on a desktop that answers only when the test sets the window's state
    private (WindowFitter Fitter, MainWindowViewModel Vm, MainWindow Window) CreateMaximizedWindowThatWaits(
        Observable<Size> contentBounds)
    {
        var (fitter, vm, window) = CreateWindow(static () => Screen(1920, 1040), contentBounds: contentBounds,
            newWindow: new TestMainWindow(new WaitingAdapter()));
        window.Width = 640;
        window.Height = 480;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.WindowModeSwitcher.ToggleMaximized();
        window.WindowState = WindowState.Maximized;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(WindowMode.Maximized, vm.WindowModeState.CurrentValue.Mode);
        return (fitter, vm, window);
    }

    private sealed class WaitingAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public bool WaitsForNativeState => true;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
        }
    }

    [AvaloniaFact]
    public void Follow_ReturnsToNormalFromFullscreenWithAutoFit_KeepsItsHorizontalCenterAndCentersVertically()
    {
        var screen = Screen(1920, 1040);
        var (fitter, vm, window) = CreateShownAutoFitWindow(() => screen);
        var (otherFitter, otherVm, otherWindow) = CreateShownAutoFitWindow(() => screen);
        using var following = fitter.Follow();
        using var otherFollowing = otherFitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        otherVm.WindowTabs.ActiveTab.Value.Display(Model("b.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(100, 50);
        otherWindow.Position = new PixelPoint(300, 200);
        var switcher = new WindowModeSwitcher(window, new NativeStateAdapter());

        switcher.ToggleFullscreen();
        Dispatcher.UIThread.RunJobs();
        switcher.ToggleFullscreen();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowMode.Normal, vm.WindowModeState.Value.Mode);
        Assert.Equal(new Size(400, 300), window.ClientSize);
        Assert.Equal(new PixelPoint(100, 370), window.Position);
        Assert.Equal(new PixelPoint(300, 200), otherWindow.Position);
        window.Close();
        otherWindow.Close();
    }

    [AvaloniaFact]
    public void Follow_ReturnsToNormalWithAutoFitAfterTheImageChanged_IsClampedIntoTheWorkArea()
    {
        var screen = Screen(1920, 1040);
        var (fitter, vm, window) = CreateShownAutoFitWindow(() => screen);
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(100, 50);
        var switcher = new WindowModeSwitcher(window, new RestoringNativeStateAdapter());
        switcher.ToggleFullscreen();
        Dispatcher.UIThread.RunJobs();

        // Next to an image of another size while fullscreen, so the window returns to Normal at a size it never had
        vm.WindowTabs.ActiveTab.Value.Display(Model("b.jpg", 800, 600));
        Dispatcher.UIThread.RunJobs();
        switcher.ToggleFullscreen();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowMode.Normal, vm.WindowModeState.Value.Mode);
        Assert.Equal(new Size(800, 600), window.ClientSize);
        // Its old center, 300, would put its left edge at -100
        Assert.Equal(new PixelPoint(0, 220), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ReturnsToNormalFromMaximizedWithAutoFit_KeepsItsHorizontalCenterAndCentersVertically()
    {
        var screen = Screen(1920, 1040);
        var (fitter, vm, window) = CreateShownAutoFitWindow(() => screen);
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(100, 50);
        var switcher = new WindowModeSwitcher(window, new NativeStateAdapter());

        switcher.ToggleMaximized();
        Dispatcher.UIThread.RunJobs();
        switcher.ToggleMaximized();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowMode.Normal, vm.WindowModeState.Value.Mode);
        Assert.Equal(new Size(400, 300), window.ClientSize);
        Assert.Equal(new PixelPoint(100, 370), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ReturnsToNormalAfterTheOperatingSystemMaximized_KeepsItsLastHorizontalCenter()
    {
        var (fitter, vm, window) = CreateShownAutoFitWindow(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        // Bounds from an earlier session, which a maximize by the operating system never updates
        vm.WindowSettings.Bounds = new NormalBounds(1400, 50, 400, 300);
        window.Position = new PixelPoint(100, 50);
        Dispatcher.UIThread.RunJobs();
        var switcher = new WindowModeSwitcher(window, new NativeStateAdapter());

        // As Win+Up does: the native state changes first, and the Window Mode follows
        window.WindowState = WindowState.Maximized;
        switcher.OnNativeStateAsync(WindowState.Maximized);
        Dispatcher.UIThread.RunJobs();
        switcher.LeaveTopMode();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowMode.Normal, vm.WindowModeState.Value.Mode);
        Assert.Equal(new Size(400, 300), window.ClientSize);
        Assert.Equal(new PixelPoint(100, 370), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ReturnsToNormalWithAutoFitAndStayCentered_IsCenteredOnItsScreen()
    {
        var screen = Screen(1920, 1040);
        var (fitter, vm, window) = CreateShownAutoFitWindow(() => screen);
        vm.WindowSettings.IsStayingCentered.Value = true;
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(100, 50);
        var switcher = new WindowModeSwitcher(window, new NativeStateAdapter());

        switcher.ToggleMaximized();
        Dispatcher.UIThread.RunJobs();
        switcher.ToggleMaximized();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowMode.Normal, vm.WindowModeState.Value.Mode);
        Assert.Equal(new Size(400, 300), window.ClientSize);
        var centered = WindowPlacement.Centered(screen, 400, 300);
        Assert.Equal(new PixelPoint(centered.X, centered.Y), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ReturnsToNormalWithoutAutoFit_KeepsItsPreviousSizeAndPosition()
    {
        var (fitter, vm, window) = CreateShownWindow(800, 600, readScreen: () => Screen(1920, 1040));
        vm.WindowSettings.IsStayingCentered.Value = true;
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(100, 50);
        var switcher = new WindowModeSwitcher(window, new NativeStateAdapter());

        switcher.ToggleFullscreen();
        Dispatcher.UIThread.RunJobs();
        switcher.ToggleFullscreen();
        Dispatcher.UIThread.RunJobs();

        // The operating system's native restore gives the window its previous size and position back; a headless
        // window does no native restore, so this asserts the fitter moved and resized nothing on the way
        Assert.Equal(WindowMode.Normal, vm.WindowModeState.Value.Mode);
        Assert.Equal(new Size(800, 600), window.ClientSize);
        Assert.Equal(new PixelPoint(100, 50), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_LeavesFullscreenToMaximized_IsNotMoved()
    {
        var (fitter, vm, window) = CreateShownAutoFitWindow(() => Screen(1920, 1040));
        vm.WindowSettings.IsStayingCentered.Value = true;
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var switcher = new WindowModeSwitcher(window, new NativeStateAdapter());
        switcher.ToggleMaximized();
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(100, 50);

        switcher.ToggleFullscreen();
        Dispatcher.UIThread.RunJobs();
        switcher.ToggleFullscreen();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(WindowMode.Maximized, vm.WindowModeState.Value.Mode);
        Assert.Equal(new PixelPoint(100, 50), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Follow_AutoFitTurnsOnWithStayCentered_IsCenteredInTheWorkArea()
    {
        var screen = Screen(1920, 1040);
        var (following, vm, window, switcher) = await CreateResizedByHandWindow(() => screen);
        vm.WindowSettings.IsStayingCentered.Value = true;
        using var stopsFollowing = following;
        window.Position = new PixelPoint(100, 50);

        switcher.SetAutoFit(true);
        Dispatcher.UIThread.RunJobs();

        // Through the after-resize rule: the window takes its Fit's size again
        Assert.Equal(new Size(400, 300), window.ClientSize);
        var centered = WindowPlacement.Centered(screen, 400, 300);
        Assert.Equal(new PixelPoint(centered.X, centered.Y), window.Position);
        Assert.True(vm.WindowModeState.Value.AutoFit);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Follow_AutoFitTurnsOnWithoutStayCentered_KeepsItsHorizontalCenterAndCentersVertically()
    {
        var (following, vm, window, switcher) = await CreateResizedByHandWindow(() => Screen(1920, 1040));
        using var stopsFollowing = following;
        window.Position = new PixelPoint(500, 300);

        switcher.SetAutoFit(true);
        Dispatcher.UIThread.RunJobs();

        // Its center was (800, 550) at 600 by 500
        Assert.Equal(new Size(400, 300), window.ClientSize);
        Assert.Equal(new PixelPoint(600, 370), window.Position);
        Assert.True(vm.WindowModeState.Value.AutoFit);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_AutoFitTurnsOnWithoutAResize_IsCenteredVertically()
    {
        var (fitter, vm, window) = CreateShownAutoFitWindow(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var switcher = new WindowModeSwitcher(window, new NativeStateAdapter());
        switcher.SetAutoFit(false);
        Dispatcher.UIThread.RunJobs();
        // Hanging off the bottom edge of the work area
        window.Position = new PixelPoint(100, 900);

        switcher.SetAutoFit(true);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(400, 300), window.ClientSize);
        Assert.Equal(new PixelPoint(100, 370), window.Position);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_AutoFitTurnsOff_IsNotMoved()
    {
        var (fitter, vm, window) = CreateShownAutoFitWindow(() => Screen(1920, 1040));
        vm.WindowSettings.IsStayingCentered.Value = true;
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(100, 50);
        var switcher = new WindowModeSwitcher(window, new NativeStateAdapter());

        switcher.SetAutoFit(false);
        Dispatcher.UIThread.RunJobs();

        Assert.False(vm.WindowModeState.Value.AutoFit);
        Assert.Equal(new Size(400, 300), window.ClientSize);
        Assert.Equal(new PixelPoint(100, 50), window.Position);
        window.Close();
    }

    // A shown window fitted to a 400 by 300 image with AutoFit, which then turned AutoFit off and was resized by hand
    // to 600 by 500. Returns what stops its fitter following, and its own switcher
    private async Task<(IDisposable Following, MainWindowViewModel Vm, MainWindow Window, WindowModeSwitcher Switcher)>
        CreateResizedByHandWindow(Func<ScreenSize> readScreen)
    {
        var (fitter, vm, window) = CreateShownAutoFitWindow(readScreen);
        var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var switcher = new WindowModeSwitcher(window, new NativeStateAdapter());
        switcher.SetAutoFit(false);
        Dispatcher.UIThread.RunJobs();
        window.Width = 600;
        window.Height = 500;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new Size(600, 500), window.ClientSize);
        return (following, vm, window, switcher);
    }

    #region Zoom Resizes Window (ADR-0047)

    [AvaloniaFact]
    public void Follow_ZoomResizesWindow_ZoomStep_WindowTakesTheZoomedSize()
    {
        var (fitter, vm, window) = CreateShownZoomWindow(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 400));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new Size(400, 400), window.ClientSize);

        tab.Zoom.SetFactor(2);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(800, 800), window.ClientSize);
        // The image keeps its fitted size and Fit Scale: the Zoom Level is still the Fit Scale times the factor
        Assert.Equal(400, vm.ImageWidth.Value);
        Assert.Equal(1, tab.Zoom.FitScale);
        Assert.Equal(200, tab.Zoom.Level.CurrentValue);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ZoomResizesWindowOff_ZoomStep_WindowKeepsTheFittedSize()
    {
        var (fitter, vm, window) = CreateShownZoomWindow(() => Screen(1920, 1040), zoomResizesWindow: false);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 400));
        Dispatcher.UIThread.RunJobs();
        var fits = 0;
        using var counting = fitter.Fits.Subscribe(_ => fits++);

        tab.Zoom.SetFactor(2);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(400, 400), window.ClientSize);
        Assert.True(double.IsNaN(vm.ViewportWidth.Value));
        Assert.Equal(0, vm.WindowGrowthLimit.Value);
        Assert.Equal(0, fits);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ZoomResizesWindow_ZoomPastTheAvailableArea_WindowStopsThere()
    {
        var (fitter, vm, window) = CreateShownZoomWindow(() => Screen(1000, 700));
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 400));
        Dispatcher.UIThread.RunJobs();

        tab.Zoom.SetFactor(2);
        Dispatcher.UIThread.RunJobs();
        var stopped = window.ClientSize;
        tab.Zoom.SetFactor(8);
        Dispatcher.UIThread.RunJobs();

        // 800 wide fits the work area; the height stops at what the work area, margin and bars leave
        Assert.Equal(800, stopped.Width);
        Assert.InRange(stopped.Height, 401, 700 - 15);
        Assert.Equal(1000 - 15, window.ClientSize.Width);
        Assert.Equal(stopped.Height, window.ClientSize.Height);
        Assert.InRange(vm.WindowGrowthLimit.Value, 1.01, 7.99);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ZoomResizesWindow_ZoomOut_WindowShrinksWithTheImage()
    {
        var (fitter, vm, window) = CreateShownZoomWindow(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 800, 800));
        Dispatcher.UIThread.RunJobs();

        tab.Zoom.SetFactor(0.5);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(400, 400), window.ClientSize);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ZoomResizesWindowTurnsOnAndOffWhileZoomed_WindowFollowsAtOnce()
    {
        var (fitter, vm, window) = CreateShownZoomWindow(() => Screen(1920, 1040), zoomResizesWindow: false);
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 400));
        tab.Zoom.SetFactor(2);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new Size(400, 400), window.ClientSize);

        vm.WindowSettings.IsZoomResizingWindow.Value = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new Size(800, 800), window.ClientSize);

        vm.WindowSettings.IsZoomResizingWindow.Value = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new Size(400, 400), window.ClientSize);
        Assert.Equal(2, tab.Zoom.Factor);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ZoomResizesWindow_NextImageWhileZoomResets_WindowTakesItsFittedSize()
    {
        var (fitter, vm, window) = CreateShownZoomWindow(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 400));
        Dispatcher.UIThread.RunJobs();
        tab.Zoom.SetFactor(2);
        Dispatcher.UIThread.RunJobs();

        tab.Display(Model("b.jpg", 500, 300));
        tab.Zoom.ResetFactor();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(500, 300), window.ClientSize);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ZoomResizesWindow_NextImageWhileZoomIsKept_WindowTakesItsZoomedSize()
    {
        var (fitter, vm, window) = CreateShownZoomWindow(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 400));
        Dispatcher.UIThread.RunJobs();
        tab.Zoom.SetFactor(2);
        Dispatcher.UIThread.RunJobs();

        tab.Display(Model("b.jpg", 500, 300));
        tab.Zoom.SetFactor(2);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(1000, 600), window.ClientSize);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ZoomResizesWindow_WhileScrolling_WindowKeepsTheFittedSize()
    {
        var (fitter, vm, window) = CreateShownZoomWindow(() => Screen(1920, 1040));
        vm.WindowSettings.IsScrollingEnabled.Value = true;
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 400));
        Dispatcher.UIThread.RunJobs();
        var fitted = window.ClientSize;

        tab.Zoom.SetFactor(2);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(fitted, window.ClientSize);
        Assert.True(double.IsNaN(vm.ViewportWidth.Value));
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ZoomResizesWindowWithoutAutoFit_ZoomStep_FitsNothing()
    {
        var (fitter, vm, _) = CreateWindow();
        vm.WindowSettings.IsZoomResizingWindow.Value = true;
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();
        var fits = 0;
        using var counting = fitter.Fits.Subscribe(_ => fits++);

        tab.Zoom.SetFactor(2);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, fits);
        Assert.True(double.IsNaN(vm.ViewportWidth.Value));
    }

    [AvaloniaFact]
    public void Follow_ZoomResizesWindow_WhileComparing_WindowKeepsTheFittedSize()
    {
        var (fitter, vm, window) = CreateShownZoomWindow(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 400), Model("b.jpg", 400, 400));
        tab.SetComparing(true);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(TabViewKind.Comparison, tab.ViewKind.Value);

        tab.Zoom.SetFactor(2);
        Dispatcher.UIThread.RunJobs();

        Assert.True(double.IsNaN(vm.ViewportWidth.Value));
        Assert.Equal(0, vm.WindowGrowthLimit.Value);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ZoomResizesWindowWithoutStayCentered_ZoomStep_KeepsItsCenter()
    {
        var (fitter, vm, window) = CreateShownZoomWindow(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(Model("a.jpg", 400, 400));
        Dispatcher.UIThread.RunJobs();
        window.Position = new PixelPoint(500, 300);
        var centerBefore = CenterOf(window);

        tab.Zoom.SetFactor(1.5);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Size(600, 600), window.ClientSize);
        Assert.Equal(centerBefore, CenterOf(window));
        window.Close();
    }

    // A shown AutoFit window whose content takes the size of the area the zoom shows the image in, as the image
    // viewer's zoom control does, or the image's fitted size while the window does not follow the zoom
    private (WindowFitter Fitter, MainWindowViewModel Vm, MainWindow Window) CreateShownZoomWindow(
        Func<ScreenSize> readScreen, bool zoomResizesWindow = true)
    {
        var (fitter, vm, window) = CreateWindow(readScreen);
        vm.WindowModeState.Value = vm.WindowModeState.Value.SetAutoFit(true);
        vm.WindowSettings.IsZoomResizingWindow.Value = zoomResizesWindow;
        var content = new Border { Width = 400, Height = 300 };
        vm.ImageWidth.CombineLatest(vm.ViewportWidth, static (image, viewport) =>
                double.IsNaN(viewport) ? image : viewport)
            .Subscribe(width => content.Width = double.IsNaN(width) ? 400 : width).AddTo(window.Disposables);
        vm.ImageHeight.CombineLatest(vm.ViewportHeight, static (image, viewport) =>
                double.IsNaN(viewport) ? image : viewport)
            .Subscribe(height => content.Height = double.IsNaN(height) ? 300 : height).AddTo(window.Disposables);
        window.Content = content;
        window.SizeToContent = SizeToContent.WidthAndHeight;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (fitter, vm, window);
    }

    #endregion

    #region Docked Tool Windows

    [AvaloniaFact]
    public void Follow_ToolWindowDocks_AutoFitWindowGrowsByItAndTheImageKeepsItsSize()
    {
        var (fitter, vm, window, dock) = CreateShownAutoFitWindowWithDock(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 1000, 500));
        Dispatcher.UIThread.RunJobs();
        var fits = new List<Fitted>();
        using var listening = fitter.Fits.Subscribe(fits.Add);
        var before = window.ClientSize;
        Assert.Equal(1000, vm.ImageWidth.Value);

        dock.Dock(new Border(), ToolWindowEdge.Right, 200, canResize: true);
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(fits, static fitted => fitted.Cause is FitCause.Input);
        Assert.Equal(1000, vm.ImageWidth.Value);
        Assert.Equal(before.Width + 200, window.ClientSize.Width, precision: 6);
        Assert.Equal(before.Height, window.ClientSize.Height, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ToolWindowDocksBesideAnImageAsWideAsTheScreen_TheImageGivesUpItsWidth()
    {
        var (fitter, vm, window, dock) = CreateShownAutoFitWindowWithDock(() => Screen(1280, 760));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 4000, 2000));
        Dispatcher.UIThread.RunJobs();
        var widthBefore = vm.ImageWidth.Value;
        var windowWidthBefore = window.ClientSize.Width;

        var view = new Border();
        dock.Dock(view, ToolWindowEdge.Left, 200, canResize: true);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(widthBefore - 200, vm.ImageWidth.Value, precision: 6);
        Assert.Equal(windowWidthBefore, window.ClientSize.Width, precision: 6);

        dock.Undock(view);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(widthBefore, vm.ImageWidth.Value, precision: 6);
        window.Close();
    }

    private static readonly DockedWidth InfoWidth = new(980, 400, 980);

    [AvaloniaFact]
    public void Follow_ToolWithADockedWidthBesideAnAutoFitWindow_TakesTheScreensUnusedSpace()
    {
        var (fitter, vm, window, dock) = CreateShownAutoFitWindowWithDock(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 600, 400));
        Dispatcher.UIThread.RunJobs();

        dock.Dock(new Border(), ToolWindowEdge.Right, null, canResize: false, InfoWidth);
        Dispatcher.UIThread.RunJobs();

        // Up to its most, and the image keeps its size
        Assert.Equal(980 + ToolWindowDock.EdgeLineThickness, dock.ReservedWidth.CurrentValue, precision: 6);
        Assert.Equal(600, vm.ImageWidth.Value, precision: 6);
        Assert.Equal(600 + 980 + ToolWindowDock.EdgeLineThickness, window.ClientSize.Width, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_AutoFitNavigationToAWideImage_FitsTheImageOnceBesideTheNarrowedTool()
    {
        var (fitter, vm, window, dock) = CreateShownAutoFitWindowWithDock(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 600, 400));
        Dispatcher.UIThread.RunJobs();
        dock.Dock(new Border(), ToolWindowEdge.Right, null, canResize: false, InfoWidth);
        Dispatcher.UIThread.RunJobs();
        var widths = new List<double>();
        using var listening = vm.ImageWidth.Skip(1).Subscribe(widths.Add);

        vm.WindowTabs.ActiveTab.Value.Display(Model("b.jpg", 4000, 1000));
        Dispatcher.UIThread.RunJobs();

        // No room left on the screen: the tool keeps its least width, and the image fits beside it the first time
        var margin = vm.AppSettings.Activate().WindowMargin.CurrentValue;
        var least = 400 + ToolWindowDock.EdgeLineThickness;
        Assert.Equal(least, dock.ReservedWidth.CurrentValue, precision: 6);
        Assert.Equal(1920 - margin - least, vm.ImageWidth.Value, precision: 6);
        Assert.All(widths, width => Assert.Equal(vm.ImageWidth.Value, width, precision: 6));
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ToolWithADockedWidthBesideAnAutoFitWindow_LeavesTheOtherSidesTool()
    {
        var (fitter, vm, window, dock) = CreateShownAutoFitWindowWithDock(() => Screen(1920, 1040));
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 800, 400));
        Dispatcher.UIThread.RunJobs();
        dock.Dock(new Border(), ToolWindowEdge.Left, 200, canResize: true);
        Dispatcher.UIThread.RunJobs();

        dock.Dock(new Border(), ToolWindowEdge.Right, null, canResize: false, InfoWidth);
        Dispatcher.UIThread.RunJobs();

        var margin = vm.AppSettings.Activate().WindowMargin.CurrentValue;
        Assert.Equal(800, vm.ImageWidth.Value, precision: 6);
        Assert.Equal(Math.Min(1920 - margin - 800, 200 + 980 + ToolWindowDock.EdgeLineThickness),
            dock.ReservedWidth.CurrentValue, precision: 6);
        window.Close();
    }

    [AvaloniaFact]
    public void Follow_ToolWithADockedWidthBesideAWindowThatKeepsItsSize_TakesTheUnusedSpaceBesideTheImage()
    {
        Border? content = null;
        var (fitter, vm, window) = CreateWindow(() => Screen(1920, 1040),
            () => content?.Bounds.Size ?? default);
        content = new Border();
        var dock = new ToolWindowDock();
        dock.Children.Add(content);
        window.Content = dock;
        window.SharedToolDock = dock;
        window.Width = 1200;
        window.Height = 700;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        using var following = fitter.Follow();
        vm.WindowTabs.ActiveTab.Value.Display(Model("a.jpg", 400, 300));
        Dispatcher.UIThread.RunJobs();

        dock.Dock(new Border(), ToolWindowEdge.Right, null, canResize: false, InfoWidth);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1200 - 400, dock.ReservedWidth.CurrentValue, precision: 6);
        Assert.Equal(400, vm.ImageWidth.Value, precision: 6);

        // A wider image leaves less: the tool narrows to its least, and the image fits beside it the first time
        var widths = new List<double>();
        using var listening = vm.ImageWidth.Skip(1).Subscribe(widths.Add);
        vm.WindowTabs.ActiveTab.Value.Display(Model("b.jpg", 1000, 300));
        Dispatcher.UIThread.RunJobs();

        var least = 400 + ToolWindowDock.EdgeLineThickness;
        Assert.Equal(least, dock.ReservedWidth.CurrentValue, precision: 6);
        Assert.Equal(1200 - least, vm.ImageWidth.Value, precision: 6);
        Assert.All(widths, width => Assert.Equal(vm.ImageWidth.Value, width, precision: 6));
        window.Close();
    }

    [AvaloniaFact]
    public void GetReservedSpace_WithDockedTools_ReservesThem()
    {
        var (_, vm, window) = CreateWindow();

        var reserved = WindowFitter.GetReservedSpace(vm, 240);

        Assert.Equal(240, reserved.ToolWidth);
        Assert.Equal(0, WindowFitter.GetReservedSpace(vm).ToolWidth);
        window.Close();
    }

    // As CreateShownAutoFitWindow, with the content inside a dock, as a platform's Main Window has it
    private (WindowFitter Fitter, MainWindowViewModel Vm, MainWindow Window, ToolWindowDock Dock)
        CreateShownAutoFitWindowWithDock(Func<ScreenSize> readScreen)
    {
        var (fitter, vm, window) = CreateWindow(readScreen);
        vm.WindowModeState.Value = vm.WindowModeState.Value.SetAutoFit(true);
        var content = new Border { Width = 400, Height = 300 };
        vm.ImageWidth.Subscribe(width => content.Width = double.IsNaN(width) ? 400 : width).AddTo(window.Disposables);
        vm.ImageHeight.Subscribe(height => content.Height = double.IsNaN(height) ? 300 : height)
            .AddTo(window.Disposables);
        var dock = new ToolWindowDock();
        dock.Children.Add(content);
        window.Content = dock;
        window.SharedToolDock = dock;
        window.SizeToContent = SizeToContent.WidthAndHeight;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (fitter, vm, window, dock);
    }

    #endregion

    private static PixelPoint CenterOf(Window window) =>
        new(window.Position.X + (int)window.ClientSize.Width / 2, window.Position.Y + (int)window.ClientSize.Height / 2);

    // An AutoFit window, shown, whose content takes the size its image is fitted to, as the main view's image does
    private (WindowFitter Fitter, MainWindowViewModel Vm, MainWindow Window) CreateShownAutoFitWindow(
        Func<ScreenSize> readScreen, MainWindow? newWindow = null, TimeSpan? desktopMoveTime = null)
    {
        var (fitter, vm, window) = CreateWindow(readScreen, newWindow: newWindow, desktopMoveTime: desktopMoveTime);
        vm.WindowModeState.Value = vm.WindowModeState.Value.SetAutoFit(true);
        var content = new Border { Width = 400, Height = 300 };
        vm.ImageWidth.Subscribe(width => content.Width = double.IsNaN(width) ? 400 : width).AddTo(window.Disposables);
        vm.ImageHeight.Subscribe(height => content.Height = double.IsNaN(height) ? 300 : height)
            .AddTo(window.Disposables);
        window.Content = content;
        window.SizeToContent = SizeToContent.WidthAndHeight;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (fitter, vm, window);
    }

    private (WindowFitter Fitter, MainWindowViewModel Vm, MainWindow Window) CreateWindow(
        Func<ScreenSize>? readScreen = null, Func<Size>? readContentSize = null,
        Observable<Size>? contentBounds = null, Observable<Unit>? screenChanges = null, CoreViewModel? core = null,
        MainWindow? newWindow = null, TimeSpan? desktopMoveTime = null)
    {
        core ??= _core;
        var window = newWindow ?? new TestMainWindow(new NativeStateAdapter());
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings,
            core.GallerySettings);
        window.DataContext = vm;
        vm.WindowTabs.SetViewFactory(new TabViews(window));
        return (new WindowFitter(window, readContentSize ?? (() => ContentSize), readScreen, contentBounds,
            screenChanges, desktopMoveTime), vm, window);
    }

    private (WindowFitter Fitter, MainWindowViewModel Vm, MainWindow Window) CreateShownWindow(double width,
        double height, Func<Size>? readContentSize = null, Observable<Size>? contentBounds = null,
        Func<ScreenSize>? readScreen = null)
    {
        var (fitter, vm, window) = CreateWindow(readScreen, readContentSize, contentBounds);
        window.Width = width;
        window.Height = height;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (fitter, vm, window);
    }

    private static ScreenSize Screen(double workAreaWidth, double workAreaHeight) => new()
    {
        Width = workAreaWidth, Height = workAreaHeight + 40, WorkingAreaWidth = workAreaWidth,
        WorkingAreaHeight = workAreaHeight, Scaling = 1
    };

    [Fact]
    public void ShowsPairBeside_Comparing_IsFalseEvenWithSideBySide()
    {
        // A comparison stacks the pair, so the window fits one image
        Settings.ImageScaling.ShowImageSideBySide = true;
        var tab = ComparingTab();

        Assert.False(WindowFitter.ShowsPairBeside(tab, null));
    }

    [Fact]
    public void ShowsPairBeside_SyncedMode_IsTrue()
    {
        var tab = ComparingTab();

        tab.Comparison!.SetMode(ComparisonMode.Synced);

        Assert.True(WindowFitter.ShowsPairBeside(tab, null));
    }

    private static TabViewModel ComparingTab()
    {
        var tab = new TabViewModel(null!, TestTabServices.For(
            new SharedImageCache(static f => new ImageModel { FileInfo = f })));
        tab.Display(Model("a.jpg", 400, 300), Model("b.jpg", 400, 300));
        tab.SetComparing(true);
        return tab;
    }

    private static ImageModel Model(string name, uint width, uint height) =>
        new() { FileInfo = new FileInfo(name), PixelWidth = width, PixelHeight = height };

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }

    private sealed class NativeStateAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state) =>
            WindowModeSwitcher.SetNativeState(window, state.Mode);
    }

    // The operating system's restore gives a window back a client size of its own, which lays it out again, so one
    // that follows its content takes the size its content has now. A headless window keeps its client size through
    // its native states, so this lays it out again as the restore would
    private sealed class RestoringNativeStateAdapter : IWindowModeAdapter
    {
        public bool SkipsInitialNativeState => false;

        public void EnterNativeState(MainWindow window, WindowModeState state)
        {
            WindowModeSwitcher.SetNativeState(window, state.Mode);
            if (state.Mode is WindowMode.Normal)
            {
                window.InvalidateMeasure();
            }
        }
    }
}
