using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Gallery;
using PicView.Core.Localization;
using PicView.Core.Gallery;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Tests.Gallery;

/// <summary>
/// The gallery with Disable gallery animation on: a change of mode shows at once, and ends where the animated one
/// would, with the current item in view.
/// </summary>
[Collection("Sequential")]
public class GalleryAnimationSettingTests
{
    private const int CurrentIndex = 250;

    public GalleryAnimationSettingTests()
    {
        ObservableSystem.DefaultFrameProvider = new FakeFrameProvider();
        SetDefaults();
        TranslationManager.Init();
        Settings.Animation!.DisableGalleryAnimation = true;
    }

    [AvaloniaFact]
    public void DockedToExpanded_ScrolledAway_ShowsTheCurrentItem()
    {
        WithGallery(docked: true, (window, tab, view) =>
        {
            // Scrolled by the user to the start of the strip, which ends the centering on the current item
            ScrollToStart(window, view);

            tab.Gallery.Switcher.ToggleExpanded();
            Render(window);

            AssertCurrentItemShown(view);
        });
    }

    [AvaloniaFact]
    public void ExpandedAgain_ScrolledAwayBeforeClosing_ShowsTheCurrentItem()
    {
        WithGallery(docked: false, (window, tab, view) =>
        {
            tab.Gallery.Switcher.ToggleExpanded();
            Render(window);
            ScrollToStart(window, view);
            tab.Gallery.Switcher.ToggleExpanded();
            Render(window);

            tab.Gallery.Switcher.ToggleExpanded();
            Render(window);

            AssertCurrentItemShown(view);
        });
    }

    private static ScrollViewer ScrollerOf(GalleryView view) =>
        view.GalleryItemsControl.GetVisualDescendants().OfType<ScrollViewer>().First();

    private static void ScrollToStart(Window window, GalleryView view)
    {
        ScrollerOf(view).SetCurrentValue(ScrollViewer.OffsetProperty, new Vector(0, 0));
        Render(window);
    }

    private static void AssertCurrentItemShown(GalleryView view)
    {
        var panel = view.GalleryItemsControl.GetVisualDescendants().OfType<VirtualizingGallery>().First();
        var scroller = ScrollerOf(view);
        var item = panel.GetItemBounds(CurrentIndex)!.Value;
        var top = scroller.Offset.Y;
        var bottom = top + scroller.Viewport.Height;
        Assert.True(item.Top >= top && item.Bottom <= bottom,
            $"Item {CurrentIndex} at {item.Top}-{item.Bottom} is outside the view {top}-{bottom}");
    }

    // The gallery view loads its XAML only when the application's DataContext is a CoreViewModel
    private static void WithGallery(bool docked, Action<Window, TabViewModel, GalleryView> test)
    {
        var core = new CoreViewModel(null, _ => new ImageModel());
        var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Gallery.Initialize(core.GallerySettings);
        tab.Gallery.Switcher.Start(docked ? GalleryThumbDockMode.AlwaysVisible : GalleryThumbDockMode.AlwaysHidden);

        var application = Application.Current!;
        var previous = application.DataContext;
        application.DataContext = core;
        var window = new Window { Width = 1000, Height = 700 };
        try
        {
            var view = new GalleryView { DataContext = tab };
            view.Initialize(tab);
            // The view mirrors the items added after it starts following them
            tab.Gallery.GalleryItems.AddRange(Enumerable.Range(0, 300).Select(_ => new GalleryItemViewModel()));
            tab.NavigationIndex.Value = CurrentIndex;
            window.Content = new DockPanel { Children = { view } };
            window.Show();
            Render(window);

            test(window, tab, view);
        }
        finally
        {
            window.Close();
            application.DataContext = previous;
        }
    }

    private static void Render(Window window)
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.InvalidateVisual();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
