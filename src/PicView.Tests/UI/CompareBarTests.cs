using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Functions;
using PicView.Avalonia.Input;
using PicView.Core.Comparison;
using PicView.Core.Config;
using PicView.Core.Gallery;
using PicView.Core.Localization;
using PicView.Core.ViewModels;
using PicView.Tests.WindowBehavior;
using R3;
using static PicView.Tests.UI.TabViewsHarness;
using CompareBar = PicView.Avalonia.Views.Components.CompareBar;
using ComparisonViewer = PicView.Avalonia.Views.Components.ComparisonViewer;
using ImageViewer = PicView.Avalonia.Views.Components.ImageViewer;
using NavigableView = PicView.Avalonia.Views.Components.NavigableView;

namespace PicView.Tests.UI;

/// <summary>
/// The compare bar shows in the comparison viewer only, and acts on the tab's comparison.
/// </summary>
[Collection("Sequential")]
public class CompareBarTests
{
    public CompareBarTests()
    {
        // The gallery polls its dock position on frames
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        SetDefaults();
    }

    [AvaloniaFact]
    public void CompareBar_Comparing_IsShownInTheComparisonViewer() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab);

        Assert.True(bar.IsVisible);
        Assert.True(bar.IsEffectivelyVisible);
    });

    [AvaloniaTheory]
    [InlineData(ComparisonBarPosition.Bottom, 0, 1, 0, 0)]
    [InlineData(ComparisonBarPosition.Top, 0, 0, 0, 1)]
    [InlineData(ComparisonBarPosition.Left, 0, 0, 1, 0)]
    [InlineData(ComparisonBarPosition.Right, 1, 0, 0, 0)]
    public void CompareBar_Border_IsOnTheEdgeFacingTheImage(ComparisonBarPosition position, double left, double top,
        double right, double bottom) => WithWindow((window, _, tab) =>
    {
        ComparisonConfig.Settings.BarPosition = position;
        var bar = Compare(window, tab);

        Assert.Equal(new Thickness(left, top, right, bottom), Assert.IsType<Border>(bar.Content).BorderThickness);
    });

    [AvaloniaTheory]
    [InlineData(ComparisonBarPosition.Bottom, PlacementMode.Top, 0, 5)]
    [InlineData(ComparisonBarPosition.Top, PlacementMode.Bottom, 0, 5)]
    [InlineData(ComparisonBarPosition.Left, PlacementMode.Right, 5, 5)]
    [InlineData(ComparisonBarPosition.Right, PlacementMode.Left, 5, 5)]
    public void CompareBar_PositionMenu_OpensAwayFromTheDockedEdge(ComparisonBarPosition position,
        PlacementMode placement, double iconLeft, double iconRight) => WithWindow((window, _, tab) =>
    {
        ComparisonConfig.Settings.BarPosition = position;
        var bar = Compare(window, tab);
        // Wide enough for the labels at the top and bottom, where a narrow bar takes the icon's gap away
        window.Width = 1600;
        Settle(window);
        var button = Assert.IsType<TextIconButton>(bar.FindControl<TextIconButton>("BarPositionButton"));

        Assert.Equal(placement, Assert.IsAssignableFrom<PopupFlyoutBase>(button.Flyout).Placement);
        Assert.Equal(new Thickness(iconLeft, 0, iconRight, 0), button.IconMargin);
    });

    [AvaloniaFact]
    public void CompareBar_ActiveModeButton_HasNoHoverClass() => WithWindow((window, _, tab) =>
    {
        // The dark theme's hover class
        var wasDark = Settings.Theme.Dark;
        Settings.Theme.Dark = true;
        try
        {
            var bar = Compare(window, tab, ComparisonMode.Overlay);
            var overlay = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("OverlayModeButton"));
            var split = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("SplitModeButton"));

            Assert.DoesNotContain("MenuItemHover", overlay.Classes, StringComparer.Ordinal);
            Assert.Contains("MenuItemHover", split.Classes, StringComparer.Ordinal);
        }
        finally
        {
            Settings.Theme.Dark = wasDark;
        }
    });

    [AvaloniaTheory]
    [InlineData(true, "MenuItemHover")]
    [InlineData(false, "hover")]
    public void CompareBar_TextIconButtons_TakeTheThemesHoverAndAreWhiteWhenActive(bool dark, string hover) =>
        WithWindow((window, _, tab) =>
        {
            var wasDark = Settings.Theme.Dark;
            Settings.Theme.Dark = dark;
            try
            {
                var bar = Compare(window, tab, ComparisonMode.Overlay);
                var overlay = Assert.IsType<TextIconButton>(bar.FindControl<TextIconButton>("OverlayModeButton"));
                var split = Assert.IsType<TextIconButton>(bar.FindControl<TextIconButton>("SplitModeButton"));
                var position = Assert.IsType<TextIconButton>(bar.FindControl<TextIconButton>("BarPositionButton"));

                Assert.Contains(hover, split.Classes, StringComparer.Ordinal);
                Assert.Contains(hover, position.Classes, StringComparer.Ordinal);
                Assert.DoesNotContain(hover, overlay.Classes, StringComparer.Ordinal);

                // The active mode's text and icon are white
                Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(overlay.Foreground).Color);
                Assert.All(IconPens(overlay), pen =>
                    Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(pen.Brush).Color));
                Assert.All(IconPens(split), pen =>
                    Assert.NotEqual(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(pen.Brush).Color));

                // A hovered one turns white too
                window.MouseMove(BoundsIn(window, split).Center);
                Settle(window);
                Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(split.Foreground).Color);
            }
            finally
            {
                Settings.Theme.Dark = wasDark;
            }
        });

    [AvaloniaTheory]
    [InlineData(true, "MenuItemHover")]
    [InlineData(false, "hover")]
    public void CompareBar_IconAndBlinkButtons_TakeTheThemesHoverUnlessActive(bool dark, string hover) =>
        WithWindow((window, _, tab) =>
        {
            var wasDark = Settings.Theme.Dark;
            Settings.Theme.Dark = dark;
            try
            {
                var bar = Compare(window, tab, ComparisonMode.Blink);
                tab.Comparison!.IsBlinkFast.Value = false;
                tab.Comparison.IsStretchFill.Value = true;
                Settle(window);

                foreach (var name in new[] { "ZoomOutButton", "ZoomInButton", "SwapButton", "PinButton", "CloseButton", "BlinkFastButton" })
                {
                    Assert.Contains(hover, Assert.IsAssignableFrom<Button>(bar.FindControl<Button>(name)).Classes,
                        StringComparer.Ordinal);
                }

                // The active ones take none
                foreach (var name in new[] { "StretchButton", "BlinkCustomButton" })
                {
                    Assert.DoesNotContain(hover, Assert.IsAssignableFrom<Button>(bar.FindControl<Button>(name)).Classes,
                        StringComparer.Ordinal);
                }
            }
            finally
            {
                Settings.Theme.Dark = wasDark;
            }
        });

    [AvaloniaTheory]
    [InlineData(ComparisonBarPosition.Bottom)]
    [InlineData(ComparisonBarPosition.Left)]
    public void CompareBar_SplitOrBlink_KeepsItsThickness(ComparisonBarPosition position) =>
        WithWindow((window, _, tab) =>
        {
            ComparisonConfig.Settings.BarPosition = position;
            var bar = Compare(window, tab, ComparisonMode.Overlay);
            window.Width = 1600;
            window.Height = 1200;
            Settle(window);
            var vertical = position is ComparisonBarPosition.Left;
            double Thickness() => vertical ? bar.Bounds.Width : bar.Bounds.Height;
            var overlay = Thickness();

            foreach (var mode in new[] { ComparisonMode.Split, ComparisonMode.Blink, ComparisonMode.Difference })
            {
                tab.Comparison!.SetMode(mode);
                Settle(window);
                Assert.Equal(overlay, Thickness(), precision: 1);
            }

            tab.Comparison!.SetMode(ComparisonMode.Blink);
            tab.Comparison.IsBlinkFast.Value = false;
            Settle(window);
            Assert.Equal(overlay, Thickness(), precision: 1);
        });

    [AvaloniaTheory]
    [InlineData(ComparisonBarPosition.Bottom)]
    [InlineData(ComparisonBarPosition.Top)]
    [InlineData(ComparisonBarPosition.Left)]
    [InlineData(ComparisonBarPosition.Right)]
    public void CompareBar_PositionButton_IsPaddedAndFillsTheBar(ComparisonBarPosition position) =>
        WithWindow((window, _, tab) =>
        {
            ComparisonConfig.Settings.BarPosition = position;
            var bar = Compare(window, tab);
            var button = Assert.IsType<TextIconButton>(bar.FindControl<TextIconButton>("BarPositionButton"));
            var panel = Assert.IsType<DockPanel>(button.Parent);
            var vertical = position is ComparisonBarPosition.Left or ComparisonBarPosition.Right;

            Assert.Equal(new Thickness(5), button.Padding);
            Assert.Equal(default, button.Margin);
            // Across the bar it is as thick as the bar, so its hover covers the bar's whole thickness
            Assert.Equal(vertical ? panel.Bounds.Width : panel.Bounds.Height,
                vertical ? button.Bounds.Width : button.Bounds.Height, precision: 1);
            if (vertical)
            {
                // At the sides it is about as tall as a mode button, not just its content
                var mode = Assert.IsType<TextIconButton>(bar.FindControl<TextIconButton>("OverlayModeButton"));
                Assert.InRange(button.Bounds.Height, mode.Bounds.Height - 4, mode.Bounds.Height + 4);
            }
        });

    [AvaloniaFact]
    public void CompareBar_Aligning_HasAWhiteAlignIcon() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab, ComparisonMode.Overlay);
        tab.Comparison!.ToggleAligning();
        Settle(window);
        var align = Assert.IsType<IconButton>(bar.FindControl<IconButton>("AlignButton"));

        Assert.Contains("active", align.Classes, StringComparer.Ordinal);
        Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(align.Foreground).Color);
    });

    [AvaloniaFact]
    public void CompareBar_HoveredPickButton_HasWhiteText() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab);
        var pickA = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("PickAButton"));

        window.MouseMove(BoundsIn(window, pickA).Center);
        Settle(window);

        var text = Assert.IsType<TextBlock>(pickA.Content);
        Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(text.Foreground).Color);
    });

    [AvaloniaFact]
    public void CompareBar_BlinkInterval_HasWhiteSelectedText() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab, ComparisonMode.Blink);
        tab.Comparison!.IsBlinkFast.Value = false;
        Settle(window);
        var box = Assert.IsType<NumericUpDown>(bar.FindControl<NumericUpDown>("BlinkIntervalBox"));
        var text = box.GetVisualDescendants().OfType<TextBox>().First();

        Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(text.SelectionForegroundBrush).Color);
    });

    private static IEnumerable<Pen> IconPens(TextIconButton button) =>
        Assert.IsType<DrawingGroup>(button.LocalIconCopy?.Drawing).Children.OfType<GeometryDrawing>()
            .Select(d => d.Pen).OfType<Pen>();

    [AvaloniaTheory]
    [InlineData(ComparisonBarPosition.Bottom, Dock.Right)]
    [InlineData(ComparisonBarPosition.Left, Dock.Bottom)]
    public void CompareBar_CloseButton_SitsAtTheEndOfTheBar(ComparisonBarPosition position, Dock dock)
        => WithWindow((window, _, tab) =>
        {
            ComparisonConfig.Settings.BarPosition = position;
            var bar = Compare(window, tab);
            var close = bar.GetVisualDescendants().OfType<Control>()
                .Single(c => string.Equals(c.Name, "CloseButton", StringComparison.Ordinal));
            var panel = Assert.IsType<DockPanel>(close.Parent);

            Assert.Equal(dock, DockPanel.GetDock(close));
            if (dock == Dock.Right)
            {
                Assert.Equal(panel.Bounds.Width, close.Bounds.Right, precision: 1);
            }
            else
            {
                Assert.Equal(panel.Bounds.Height, close.Bounds.Bottom, precision: 1);
            }
        });

    [AvaloniaTheory]
    [InlineData(ComparisonBarPosition.Bottom)]
    [InlineData(ComparisonBarPosition.Top)]
    [InlineData(ComparisonBarPosition.Left)]
    [InlineData(ComparisonBarPosition.Right)]
    public void CompareBar_PositionButton_SitsRightBeforeTheCloseButton(ComparisonBarPosition position)
        => WithWindow((window, _, tab) =>
        {
            ComparisonConfig.Settings.BarPosition = position;
            var bar = Compare(window, tab);
            var button = Assert.IsType<TextIconButton>(bar.FindControl<TextIconButton>("BarPositionButton"));
            var close = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("CloseButton"));

            // Outside the scrolling row, so it stays in view when the row overflows
            Assert.Same(close.Parent, button.Parent);
            if (position is ComparisonBarPosition.Left or ComparisonBarPosition.Right)
            {
                Assert.Equal(close.Bounds.Top, button.Bounds.Bottom, precision: 1);
            }
            else
            {
                Assert.Equal(close.Bounds.Left, button.Bounds.Right, precision: 1);
            }
        });

    [AvaloniaFact]
    public void CompareBar_PixelInfoButton_IsLastInTheRowRightAfterResetZoom() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab);
        var row = bar.GetVisualDescendants().OfType<ContextualStackPanel>().First();
        var names = row.Children.Select(c => c.Name).ToList();

        Assert.Equal(names.IndexOf("ResetZoomButton") + 1, names.IndexOf("PixelInfoButton"));
        Assert.Equal(names.IndexOf("PixelInfoButton") + 1, names.IndexOf("PixelInfoText"));
        Assert.Equal(names.Count - 1, names.IndexOf("PixelInfoText"));
    });

    [AvaloniaFact]
    public void CompareBar_PixelInfoClicked_TurnsTheModeOnAndShowsTheReading() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab, ComparisonMode.Split);
        var button = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("PixelInfoButton"));
        var text = Assert.IsType<TextBlock>(bar.FindControl<TextBlock>("PixelInfoText"));
        Assert.False(text.IsVisible);
        Assert.Contains("txt", text.Classes, StringComparer.Ordinal);

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.True(tab.Comparison!.IsPixelInfo.Value);
        Assert.True(text.IsVisible);
        Assert.StartsWith("X: 0 Y: 0", text.Text, StringComparison.Ordinal);
        Assert.Contains("active", button.Classes, StringComparer.Ordinal);
        Assert.DoesNotContain("MenuItemHover", button.Classes, StringComparer.Ordinal);
        // None of the five mode buttons is the current mode
        Assert.DoesNotContain("active",
            Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("SplitModeButton")).Classes, StringComparer.Ordinal);

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.True(tab.Comparison.IsSplit.Value);
        Assert.False(text.IsVisible);
    });

    [AvaloniaFact]
    public void CompareBar_PixelInfoMode_HidesStretchAndAlign() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab, ComparisonMode.PixelInfo);

        Assert.False(Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("StretchButton")).IsVisible);
        Assert.False(Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("AlignButton")).IsVisible);
    });

    [AvaloniaFact]
    public void CompareBar_PixelInfoMode_HidesPickSwapAndPinOnlyWhileItIsOn() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab, ComparisonMode.Overlay);
        Control[] hidden =
        [
            Assert.IsType<Border>(bar.FindControl<Border>("PickGroup")),
            Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("SwapButton")),
            Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("PinButton"))
        ];
        Assert.All(hidden, c => Assert.True(c.IsEffectivelyVisible));

        tab.Comparison!.TogglePixelInfo();
        Settle(window);
        Assert.All(hidden, c => Assert.False(c.IsVisible));
        Assert.False(Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("PickAButton")).IsEffectivelyVisible);

        tab.Comparison.TogglePixelInfo();
        Settle(window);
        Assert.All(hidden, c => Assert.True(c.IsEffectivelyVisible));
    });

    [AvaloniaFact]
    public void CompareBar_PixelInfoModeWithAnAlignment_HidesResetAlignment() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab, ComparisonMode.Overlay);
        var comparison = tab.Comparison!;
        comparison.ToggleAligning();
        comparison.AddAlignmentPoint(0, 0);
        comparison.AddAlignmentPoint(1, 1);
        comparison.AddAlignmentPoint(10, 0);
        comparison.AddAlignmentPoint(11, 1);
        Settle(window);
        var reset = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("ResetAlignButton"));
        Assert.True(comparison.HasAlignment.Value);
        Assert.True(reset.IsVisible);

        comparison.TogglePixelInfo();
        Settle(window);
        Assert.False(reset.IsVisible);

        comparison.TogglePixelInfo();
        Settle(window);
        Assert.True(reset.IsVisible);
    });

    [AvaloniaFact]
    public void CompareBar_AtTheSidePixelInfo_KeepsItsThickness() => WithWindow((window, _, tab) =>
    {
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Left;
        var bar = Compare(window, tab, ComparisonMode.Overlay);
        TallEnoughNotToScroll(window);
        var comparison = tab.Comparison!;
        var before = comparison.BarExtent.Value;

        comparison.TogglePixelInfo();
        Settle(window);

        AssertDoesNotScroll(bar);
        Assert.InRange(comparison.BarExtent.Value, before - 0.5, before + 0.5);
    });

    [AvaloniaFact]
    public void CompareBar_SideBySideOnly_IsNotShown() => WithWindow((window, vm, tab) =>
    {
        tab.Display(BitmapModel("a.jpg"), BitmapModel("b.jpg"));
        vm.WindowSettings.IsSideBySide.Value = true;
        window.Content = ViewOf(tab);
        Settle(window);

        Assert.IsType<ImageViewer>(ViewerOf(tab));
        var view = Assert.IsType<NavigableView>(ViewOf(tab));
        Assert.Empty(view.GetVisualDescendants().OfType<CompareBar>());
        Assert.Empty(view.BarHost.Children);
    });

    [AvaloniaFact]
    public void CompareBar_Comparing_IsInTheBarHost() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab);
        var nav = Assert.IsType<NavigableView>(ViewOf(tab));

        Assert.Same(nav.BarHost, bar.Parent);
        Assert.Single(nav.BarHost.Children);
    });

    [AvaloniaTheory]
    [InlineData(ComparisonBarPosition.Bottom, Dock.Bottom)]
    [InlineData(ComparisonBarPosition.Top, Dock.Top)]
    [InlineData(ComparisonBarPosition.Left, Dock.Left)]
    [InlineData(ComparisonBarPosition.Right, Dock.Right)]
    public void CompareBar_EachPosition_DocksTheHostAndShrinksTheContent(ComparisonBarPosition position, Dock dock)
        => WithWindow((window, _, tab) =>
        {
            ComparisonConfig.Settings.BarPosition = position;
            var bar = Compare(window, tab);
            // Wide enough for the whole row at the top and bottom, so it is shorter than the edge it docks to
            window.Width = 1600;
            Settle(window);
            var nav = Assert.IsType<NavigableView>(ViewOf(tab));
            // The bar's background may span the edge (its look is the owner's); its row of controls is only as long as
            // its content
            var row = bar.GetVisualDescendants().OfType<StackPanel>().First(p => p.Classes.Contains("barGroup"));

            Assert.Equal(dock, DockPanel.GetDock(nav.BarHost));
            if (position is ComparisonBarPosition.Top or ComparisonBarPosition.Bottom)
            {
                Assert.True(nav.BarHost.Bounds.Height > 0);
                Assert.Equal(nav.Bounds.Height - nav.BarHost.Bounds.Height, nav.ContentPanel.Bounds.Height, precision: 1);
                Assert.True(row.DesiredSize.Width < nav.Bounds.Width);
            }
            else
            {
                Assert.True(nav.BarHost.Bounds.Width > 0);
                Assert.Equal(nav.Bounds.Width - nav.BarHost.Bounds.Width, nav.ContentPanel.Bounds.Width, precision: 1);
                Assert.True(row.DesiredSize.Height < nav.Bounds.Height);
            }
        });

    [AvaloniaFact]
    public void CompareBar_PositionChanged_MovesTheHost() => WithWindow((window, _, tab) =>
    {
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Bottom;
        Compare(window, tab);
        var nav = Assert.IsType<NavigableView>(ViewOf(tab));

        tab.Comparison!.BarPosition.Value = ComparisonBarPosition.Top;
        Settle(window);

        Assert.Equal(Dock.Top, DockPanel.GetDock(nav.BarHost));
    });

    [AvaloniaFact]
    public void CompareBar_SameSideAsGallery_TouchesTheGallerysInnerEdge() => WithWindow((window, vm, tab) =>
    {
        Settings.Gallery!.DockPosition = GalleryDockPosition.Bottom;
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Bottom;
        tab.Gallery.Initialize(vm.GallerySettings);
        Compare(window, tab);
        var nav = Assert.IsType<NavigableView>(ViewOf(tab));

        tab.Gallery.Switcher.Start(docked: true);
        Settle(window);

        Assert.True(nav.GalleryView.Bounds.Height > 0);
        Assert.Equal(BoundsIn(nav, nav.GalleryView).Top, BoundsIn(nav, nav.BarHost).Bottom, precision: 1);
    });

    [AvaloniaFact]
    public void AutoHideDockedGallery_WithComparisonBar_OverlaysOnlyTheViewer() => WithWindow((window, vm, tab) =>
    {
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Bottom;
        tab.Gallery.Initialize(vm.GallerySettings);
        vm.GallerySettings.AutoHideDockedGallery.Value = true;
        Compare(window, tab);
        var nav = Assert.IsType<NavigableView>(ViewOf(tab));
        var before = nav.Slot.Bounds;

        tab.Gallery.Switcher.Start(docked: true);
        Settle(window);

        Assert.Equal(before, nav.Slot.Bounds);
        Assert.Equal(BoundsIn(nav, nav.BarHost).Top, BoundsIn(nav, nav.GalleryView).Bottom, precision: 1);
        Assert.True(BoundsIn(nav, nav.Slot).Contains(BoundsIn(nav, nav.GalleryView).Center));
    });

    [AvaloniaFact]
    public void HoverBar_BarAtBottom_IsAboveTheBar() => WithWindow((window, vm, tab) =>
    {
        vm.WindowSettings.ShowBottomBar.Value = false;
        vm.WindowSettings.ShowHoverBar.Value = true;
        vm.AppSettings.Activate().ShowFadeButtons.Value = true;
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Bottom;
        Compare(window, tab);
        var nav = Assert.IsType<NavigableView>(ViewOf(tab));

        Assert.True(BoundsIn(nav, nav.HoverBar).Bottom <= BoundsIn(nav, nav.BarHost).Top + 0.5);
    });

    [AvaloniaFact]
    public void CompareBar_GalleryExpanded_IsHiddenAndKeepsItsExtent() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab);
        var nav = Assert.IsType<NavigableView>(ViewOf(tab));

        var extentBefore = tab.Comparison!.BarExtent.Value;
        Assert.True(extentBefore > 0);

        tab.Gallery.IsGalleryExpanded.Value = true;
        Settle(window);
        Assert.False(nav.BarHost.IsVisible);
        Assert.Equal(extentBefore, tab.Comparison!.BarExtent.Value);

        tab.Gallery.IsGalleryExpanded.Value = false;
        Settle(window);
        Assert.True(bar.IsEffectivelyVisible);
        Assert.Equal(extentBefore, tab.Comparison!.BarExtent.Value);
    });

    [AvaloniaTheory]
    [InlineData(ComparisonBarPosition.Bottom)]
    [InlineData(ComparisonBarPosition.Left)]
    public void CompareBar_Docked_ReportsItsThickness(ComparisonBarPosition position) => WithWindow((window, _, tab) =>
    {
        ComparisonConfig.Settings.BarPosition = position;
        Compare(window, tab);
        var nav = Assert.IsType<NavigableView>(ViewOf(tab));

        var thickness = position is ComparisonBarPosition.Left ? nav.BarHost.Bounds.Width : nav.BarHost.Bounds.Height;
        Assert.True(thickness > 0);
        Assert.InRange(tab.Comparison!.BarExtent.Value, thickness - 1, thickness + 1);
    });

    [AvaloniaFact]
    public void CompareBar_InterfaceHidden_StaysShown() => WithWindow((window, vm, tab) =>
    {
        var bar = Compare(window, tab);

        vm.WindowSettings.ShowInterface.Value = false;
        Settle(window);

        Assert.True(bar.IsEffectivelyVisible);
    });

    [AvaloniaFact]
    public void CompareBar_ZoomPercent_ShowsFactorPercentEvenWithFitScale() => WithWindow((window, _, tab) =>
    {
        var previousAvoidZoomingOut = Settings.Zoom.AvoidZoomingOut;
        var previousIsZoomAnimated = Settings.Zoom.IsZoomAnimated;
        Settings.Zoom.AvoidZoomingOut = true;
        Settings.Zoom.IsZoomAnimated = false;
        try
        {
            tab.Zoom.SetFitScale(0.52);
            var bar = Compare(window, tab, ComparisonMode.Synced);
            var viewer = Assert.IsType<ComparisonViewer>(ViewerOf(tab));
            var percentText = Assert.IsType<TextBlock>(bar.FindControl<TextBlock>("ZoomPercentText"));
            var zoomOutButton = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("ZoomOutButton"));

            Assert.Equal("100%", percentText.Text);
            Assert.False(zoomOutButton.IsEnabled);

            ((IZoomScrollTarget)viewer).ZoomIn();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("120%", percentText.Text);
            Assert.True(zoomOutButton.IsEnabled);

            ((IZoomScrollTarget)viewer).ZoomOut();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("100%", percentText.Text);
            Assert.False(zoomOutButton.IsEnabled);
        }
        finally
        {
            Settings.Zoom.AvoidZoomingOut = previousAvoidZoomingOut;
            Settings.Zoom.IsZoomAnimated = previousIsZoomAnimated;
        }
    });

    [AvaloniaFact]
    public void CompareBar_ZoomOut_IsEnabledOnlyWhileTheWindowCanZoom() => WithWindow((window, vm, tab) =>
    {
        var previousAvoidZoomingOut = Settings.Zoom.AvoidZoomingOut;
        // No floor at 100%, so the window's zoom answer alone decides
        Settings.Zoom.AvoidZoomingOut = false;
        try
        {
            var bar = Compare(window, tab);
            var zoomOutButton = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("ZoomOutButton"));
            Assert.True(zoomOutButton.IsEnabled);

            tab.Gallery.IsGalleryExpanded.Value = true;
            Settle(window);
            Assert.False(zoomOutButton.IsEnabled);

            tab.Gallery.IsGalleryExpanded.Value = false;
            Settle(window);
            Assert.True(zoomOutButton.IsEnabled);

            vm.WindowSettings.IsScrollingEnabled.Value = true;
            Settle(window);
            Assert.False(zoomOutButton.IsEnabled);

            vm.WindowSettings.IsScrollingEnabled.Value = false;
            Settle(window);
            Assert.True(zoomOutButton.IsEnabled);
        }
        finally
        {
            Settings.Zoom.AvoidZoomingOut = previousAvoidZoomingOut;
        }
    });

    // The Settings window is first opened after the bar is shown, so the bar hears a change before the record has it
    [AvaloniaFact]
    public void CompareBar_AvoidZoomingOutToggled_ZoomOutFollowsIt() => WithWindow((window, vm, tab) =>
    {
        Settings.Zoom.AvoidZoomingOut = true;
        var settings = vm.AppSettings.Activate();
        var bar = Compare(window, tab);
        var zoomOutButton = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("ZoomOutButton"));
        Assert.False(zoomOutButton.IsEnabled);
        settings.InitializeExtraSettings();

        settings.IsAvoidingZoomingOut.Value = false;
        Assert.True(zoomOutButton.IsEnabled);

        settings.IsAvoidingZoomingOut.Value = true;
        Assert.False(zoomOutButton.IsEnabled);
    });

    [AvaloniaFact]
    public void CompareBar_ShownBeforeTheGlobalSettings_FollowsAvoidZoomingOutOnceTheyExist() =>
        WithWindow((window, vm, tab) =>
        {
            Settings.Zoom.AvoidZoomingOut = true;
            var bar = Compare(window, tab);
            var zoomOutButton = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("ZoomOutButton"));
            Assert.Null(vm.AppSettings.Current);
            Assert.False(zoomOutButton.IsEnabled);

            vm.AppSettings.Activate().IsAvoidingZoomingOut.Value = false;

            Assert.True(zoomOutButton.IsEnabled);
        });

    [AvaloniaFact]
    public void CompareBar_Comparing_HasNoBarPinButton() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab);
        Assert.Null(bar.FindControl<Button>("BarPinButton"));
        Assert.NotNull(bar.FindControl<Button>("PinButton")); // pins the pair; it stays
    });

    [AvaloniaFact]
    public void CompareBar_AfterInactivity_StaysShown() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab);
        Thread.Sleep(3500); // longer than the old 3 s auto-hide
        Settle(window);
        Assert.Equal(1, bar.Opacity);
        Assert.True(bar.IsHitTestVisible);
        Assert.True(bar.IsEffectivelyVisible);
    });

    [AvaloniaFact]
    public void CompareBar_SyncedMode_HidesStretchAndAlign() => WithWindow((window, _, tab) =>
    {
        var bar = Compare(window, tab, ComparisonMode.Overlay);
        var stretch = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("StretchButton"));
        var align = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("AlignButton"));
        Assert.True(stretch.IsVisible);
        Assert.True(align.IsVisible);

        tab.Comparison!.SetMode(ComparisonMode.Synced);
        Settle(window);

        Assert.False(stretch.IsVisible);
        Assert.False(align.IsVisible);
    });

    [AvaloniaFact]
    public void CompareBar_CloseClicked_TurnsOnlyThisTabsComparingOff() => WithWindow((window, vm, tab) =>
    {
        // The harness leaves the Action runner null, so the window's Actions would do nothing
        vm.ActionRunner = new FunctionsMapper(vm, window);
        var bar = Compare(window, tab);
        var close = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("CloseButton"));

        close.Command!.Execute(close.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        Assert.False(tab.IsComparing.Value);
        Assert.False(vm.WindowSettings.IsSideBySide.Value);
    });

    [AvaloniaTheory]
    [InlineData(ComparisonBarPosition.Left)]
    [InlineData(ComparisonBarPosition.Right)]
    public void CompareBar_AtTheSide_StacksItsGroupsVertically(ComparisonBarPosition position)
        => WithWindow((window, _, tab) =>
        {
            ComparisonConfig.Settings.BarPosition = position;
            var bar = Compare(window, tab, ComparisonMode.Overlay);

            AssertGroupsAndSlider(bar, Orientation.Vertical);
            var track = bar.GetVisualDescendants().OfType<Slider>().Single()
                .GetVisualDescendants().OfType<Track>().Single();
            Assert.True(track.Bounds.Height > 0);
            var strip = Assert.IsType<Border>(bar.Content);
            Assert.True(strip.Bounds.Height > strip.Bounds.Width);
        });

    [AvaloniaFact]
    public void CompareBar_AtTheBottom_StacksItsGroupsHorizontally() => WithWindow((window, _, tab) =>
    {
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Bottom;
        var bar = Compare(window, tab, ComparisonMode.Overlay);

        AssertGroupsAndSlider(bar, Orientation.Horizontal);
        var track = bar.GetVisualDescendants().OfType<Slider>().Single()
            .GetVisualDescendants().OfType<Track>().Single();
        Assert.True(track.Bounds.Width > 0);
        var strip = Assert.IsType<Border>(bar.Content);
        Assert.True(strip.Bounds.Width > strip.Bounds.Height);
    });

    [AvaloniaFact]
    public void CompareBar_PositionItemClicked_SetsTheBarPositionAndSaves() => WithWindow((window, _, tab) =>
    {
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Bottom;
        var bar = Compare(window, tab);
        var button = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("BarPositionButton"));
        var menu = Assert.IsType<MenuFlyout>(button.Flyout);

        menu.Items.OfType<MenuItem>().Single(i => string.Equals(i.Name, "BarPositionLeftItem", StringComparison.Ordinal))
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Settle(window);

        Assert.Equal(ComparisonBarPosition.Left, tab.Comparison!.BarPosition.Value);
        Assert.Equal(ComparisonBarPosition.Left, ComparisonConfig.Settings.BarPosition);
        var nav = Assert.IsType<NavigableView>(ViewOf(tab));
        Assert.Equal(Dock.Left, DockPanel.GetDock(nav.BarHost));
    });

    [AvaloniaTheory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void CompareBar_AtTheSide_OpacityRunsFromAAtTheTopToBAtTheBottom(double opacity)
        => WithWindow((window, _, tab) =>
        {
            ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Left;
            var bar = Compare(window, tab, ComparisonMode.Overlay);
            tab.Comparison!.OverlayOpacity.Value = opacity;
            Settle(window);

            var track = bar.GetVisualDescendants().OfType<Slider>().Single()
                .GetVisualDescendants().OfType<Track>().Single();
            var thumb = Assert.IsType<Thumb>(track.Thumb);
            var top = thumb.TranslatePoint(default, track)!.Value.Y;
            if (opacity is 0)
            {
                Assert.InRange(top, -0.5, 0.5);
            }
            else
            {
                Assert.InRange(top + thumb.Bounds.Height, track.Bounds.Height - 0.5, track.Bounds.Height + 0.5);
            }
        });

    [AvaloniaFact]
    public void CompareBar_AtTheSideAligning_KeepsItsThickness() => WithWindow((window, _, tab) =>
    {
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Left;
        var bar = Compare(window, tab, ComparisonMode.Overlay);
        TallEnoughNotToScroll(window);
        var comparison = tab.Comparison!;
        var before = comparison.BarExtent.Value;
        Assert.True(before > 0);

        comparison.ToggleAligning();
        Settle(window);
        AssertDoesNotScroll(bar);
        Assert.InRange(comparison.BarExtent.Value, before - 0.5, before + 0.5);

        comparison.AddAlignmentPoint(10, 10);
        Settle(window);
        Assert.Equal(2, comparison.AlignmentStep.Value);
        AssertDoesNotScroll(bar);
        Assert.InRange(comparison.BarExtent.Value, before - 0.5, before + 0.5);
    });

    [AvaloniaFact]
    public void CompareBar_AtTheSideCustomBlink_KeepsItsThickness() => WithWindow((window, _, tab) =>
    {
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Left;
        var bar = Compare(window, tab, ComparisonMode.Blink);
        TallEnoughNotToScroll(window);
        var comparison = tab.Comparison!;
        comparison.IsBlinkFast.Value = true;
        Settle(window);
        var before = comparison.BarExtent.Value;
        Assert.True(before > 0);

        comparison.IsBlinkFast.Value = false;
        Settle(window);

        AssertDoesNotScroll(bar);
        Assert.InRange(comparison.BarExtent.Value, before - 0.5, before + 0.5);
    });

    [AvaloniaFact]
    public void CompareBar_AtTheBottomAligning_ShowsTheHintOnOneLine() => WithWindow((window, _, tab) =>
    {
        // The hint shows only once there is a translation for it, here the English one
        Assert.True(TranslationManager.LoadLanguage("en"));
        tab.ParentWindowContext.Translation.UpdateLanguage();
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Bottom;
        var bar = Compare(window, tab, ComparisonMode.Overlay);
        var hint = Assert.IsType<TextBlock>(bar.FindControl<TextBlock>("AlignHintText"));

        tab.Comparison!.ToggleAligning();
        Settle(window);

        Assert.False(string.IsNullOrEmpty(hint.Text));
        Assert.Single(hint.TextLayout.TextLines);
    });

    [AvaloniaTheory]
    [InlineData(ComparisonBarPosition.Bottom)]
    [InlineData(ComparisonBarPosition.Top)]
    [InlineData(ComparisonBarPosition.Left)]
    public void CompareBar_WheelOverAnOverflowingBar_ScrollsAlongIt(ComparisonBarPosition position) =>
        WithWindow((window, _, tab) =>
        {
            ComparisonConfig.Settings.BarPosition = position;
            var bar = Compare(window, tab);
            var vertical = position is ComparisonBarPosition.Left;
            // Too small for the bar's row, so it scrolls along it
            window.Width = vertical ? 800 : 300;
            window.Height = vertical ? 250 : 600;
            Settle(window);
            var scroll = bar.GetVisualDescendants().OfType<AutoScrollViewer>().First();
            Assert.True(vertical
                ? scroll.Extent.Height > scroll.Viewport.Height
                : scroll.Extent.Width > scroll.Viewport.Width);

            var over = Assert.IsAssignableFrom<Button>(bar.FindControl<Button>("OverlayModeButton"));
            window.MouseWheel(BoundsIn(window, over).Center, new Vector(0, -1));
            Settle(window);

            Assert.True((vertical ? scroll.Offset.Y : scroll.Offset.X) > 0);
        });

    [Theory]
    [InlineData(100, 100, 40, true, true)]
    [InlineData(99, 100, 40, true, false)]
    [InlineData(140, 100, 40, false, true)]
    [InlineData(139, 100, 40, false, false)]
    public void LabelsFit_DecidesOnTheLabelledWidth(double available, double rowWidth, double labelShare,
        bool labelsShown, bool fits) =>
        Assert.Equal(fits, CompareBar.LabelsFit(available, rowWidth, labelShare, labelsShown));

    // Layout rounds the icon's margin to whole device pixels, so its gap is wider than 5 at 150% and 175%
    [Theory]
    [InlineData(1.0, 5.0)]
    [InlineData(1.25, 4.8)]
    [InlineData(1.5, 8 / 1.5)]
    [InlineData(1.75, 9 / 1.75)]
    [InlineData(2.0, 5.0)]
    public void IconGapAt_IsTheGapAsLayoutRoundsIt(double scale, double gap) =>
        Assert.Equal(gap, CompareBar.IconGapAt(scale), precision: 6);

    [AvaloniaFact]
    public void CompareBar_AtTheBottomWide_ShowsLabels() => WithWindow((window, _, tab) =>
    {
        LoadEnglish(tab);
        var bar = Compare(window, tab);
        window.Width = 1600;
        Settle(window);

        Assert.True(bar.LabelsShown);
        Assert.All(Six(bar), b =>
        {
            Assert.Equal(double.PositiveInfinity, b.TextMaxWidth);
            Assert.Equal(new Thickness(0, 0, 5, 0), b.IconMargin);
        });
    });

    [AvaloniaTheory]
    [InlineData(ComparisonBarPosition.Bottom)]
    [InlineData(ComparisonBarPosition.Top)]
    public void CompareBar_AtTheBottomNarrow_ShowsIconsOnly(ComparisonBarPosition position) =>
        WithWindow((window, _, tab) =>
        {
            LoadEnglish(tab);
            ComparisonConfig.Settings.BarPosition = position;
            var bar = Compare(window, tab);
            window.Width = 600;
            Settle(window);

            Assert.False(bar.LabelsShown);
            Assert.All(Six(bar), b =>
            {
                Assert.Equal(0, b.TextMaxWidth);
                Assert.Equal(default, b.IconMargin);
            });
        });

    [AvaloniaFact]
    public void CompareBar_NarrowThenWide_ShowsLabelsAgain() => WithWindow((window, _, tab) =>
    {
        LoadEnglish(tab);
        var bar = Compare(window, tab);
        window.Width = 600;
        Settle(window);
        Assert.False(bar.LabelsShown);

        window.Width = 1600;
        Settle(window);

        Assert.True(bar.LabelsShown);
    });

    [AvaloniaFact]
    public void CompareBar_AtTheEdge_DecidesByOnePixelAndHolds() => WithWindow((window, _, tab) =>
    {
        LoadEnglish(tab);
        var bar = Compare(window, tab);
        window.Width = 1600;
        Settle(window);
        var slack = Slack(bar);

        window.Width = 1600 - slack + 1;
        Settle(window);
        Settle(window);
        Assert.True(bar.LabelsShown);

        window.Width = 1600 - slack - 1;
        Settle(window);
        Settle(window);
        Assert.False(bar.LabelsShown);
    });

    [AvaloniaFact]
    public void CompareBar_ModeChangeMakesRoom_ShowsLabelsAgain() => WithWindow((window, _, tab) =>
    {
        LoadEnglish(tab);
        var bar = Compare(window, tab, ComparisonMode.Synced);
        window.Width = 1600;
        Settle(window);
        var syncedSlack = Slack(bar);

        tab.Comparison!.SetMode(ComparisonMode.Blink);
        tab.Comparison.IsBlinkFast.Value = false;
        window.Width = 1600 - syncedSlack + 2;
        Settle(window);
        Assert.False(bar.LabelsShown);

        tab.Comparison.SetMode(ComparisonMode.Synced);
        Settle(window);

        Assert.True(bar.LabelsShown);
    });

    [AvaloniaFact]
    public void CompareBar_NarrowThenDockedLeft_ShowsLabelsWithSideMargins() => WithWindow((window, _, tab) =>
    {
        LoadEnglish(tab);
        ComparisonConfig.Settings.BarPosition = ComparisonBarPosition.Bottom;
        var bar = Compare(window, tab);
        window.Width = 600;
        Settle(window);
        Assert.False(bar.LabelsShown);

        tab.Comparison!.BarPosition.Value = ComparisonBarPosition.Left;
        Settle(window);

        Assert.True(bar.LabelsShown);
        Assert.All(Six(bar), b =>
        {
            Assert.Equal(double.PositiveInfinity, b.TextMaxWidth);
            Assert.Equal(string.Equals(b.Name, "BarPositionButton", StringComparison.Ordinal)
                ? new Thickness(5, 0, 5, 0)
                : new Thickness(0, 0, 5, 0), b.IconMargin);
        });
    });

    [AvaloniaTheory]
    [InlineData("OverlayModeButton")]
    [InlineData("SplitModeButton")]
    [InlineData("SyncedModeButton")]
    [InlineData("BlinkModeButton")]
    [InlineData("DifferenceModeButton")]
    public void CompareBar_ModeButtons_HaveTheirNameAsTooltip(string name) => WithWindow((window, _, tab) =>
    {
        LoadEnglish(tab);
        var bar = Compare(window, tab);
        var button = Assert.IsType<TextIconButton>(bar.FindControl<TextIconButton>(name));

        Assert.False(string.IsNullOrEmpty(button.Text));
        Assert.Equal(button.Text, ToolTip.GetTip(button));
    });

    [AvaloniaTheory]
    [InlineData(ComparisonBarPosition.Bottom)]
    [InlineData(ComparisonBarPosition.Top)]
    [InlineData(ComparisonBarPosition.Left)]
    [InlineData(ComparisonBarPosition.Right)]
    public void CompareBar_PositionButton_HasItsSideAsTooltip(ComparisonBarPosition position) =>
        WithWindow((window, _, tab) =>
        {
            LoadEnglish(tab);
            ComparisonConfig.Settings.BarPosition = position;
            var bar = Compare(window, tab);
            var button = Assert.IsType<TextIconButton>(bar.FindControl<TextIconButton>("BarPositionButton"));
            var tr = tab.ParentWindowContext.Translation;
            var side = position switch
            {
                ComparisonBarPosition.Top => tr.Top.Value,
                ComparisonBarPosition.Left => tr.Left.Value,
                ComparisonBarPosition.Right => tr.Right.Value,
                _ => tr.Bottom.Value
            };

            Assert.False(string.IsNullOrEmpty(side));
            Assert.Equal(side, ToolTip.GetTip(button));
        });

    // The labels have text only once there is a translation, here the English one
    private static void LoadEnglish(TabViewModel tab)
    {
        Assert.True(TranslationManager.LoadLanguage("en"));
        tab.ParentWindowContext.Translation.UpdateLanguage();
    }

    private static readonly string[] LabelledButtonNames =
    [
        "OverlayModeButton", "SplitModeButton", "SyncedModeButton", "BlinkModeButton", "DifferenceModeButton",
        "BarPositionButton"
    ];

    private static IEnumerable<TextIconButton> Six(CompareBar bar) =>
        LabelledButtonNames.Select(n => Assert.IsType<TextIconButton>(bar.FindControl<TextIconButton>(n)));

    // How much wider the bar's row could be before it overflows
    private static double Slack(CompareBar bar)
    {
        var scroll = bar.GetVisualDescendants().OfType<AutoScrollViewer>().First();
        var row = bar.GetVisualDescendants().OfType<ContextualStackPanel>().First();
        return scroll.Viewport.Width - row.DesiredSize.Width;
    }

    // Every group panel and the opacity slider run in the orientation
    private static void AssertGroupsAndSlider(CompareBar bar, Orientation orientation)
    {
        var groups = bar.GetVisualDescendants().OfType<StackPanel>()
            .Where(p => p.Classes.Contains("barGroup")).ToList();
        Assert.NotEmpty(groups);
        Assert.All(groups, p => Assert.Equal(orientation, p.Orientation));
        Assert.Equal(orientation, bar.GetVisualDescendants().OfType<Slider>().Single().Orientation);
    }

    // A column taller than the window scrolls, and its scroll bar adds to the side bar's thickness; these tests
    // look only at what the rows themselves do
    private static void TallEnoughNotToScroll(TestMainWindow window)
    {
        window.Height = 1200;
        Settle(window);
    }

    private static void AssertDoesNotScroll(CompareBar bar)
    {
        var scroll = bar.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5);
    }

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }

    private static Rect BoundsIn(Visual root, Control control) =>
        new(control.TranslatePoint(default, root)!.Value, control.Bounds.Size);

    // Shows the tab's pair compared, in the mode when given, in its navigable view in the window
    private static CompareBar Compare(TestMainWindow window, TabViewModel tab, ComparisonMode? mode = null)
    {
        window.Width = 800;
        window.Height = 600;
        tab.Display(BitmapModel("a.jpg"), BitmapModel("b.jpg"));
        tab.SetComparing(true);
        if (mode is { } m)
        {
            tab.Comparison!.SetMode(m);
        }

        window.Content = ViewOf(tab);
        Settle(window);
        var viewer = Assert.IsType<ComparisonViewer>(ViewerOf(tab));
        return Assert.IsType<CompareBar>(viewer.FindControl<CompareBar>("CompareBar"));
    }
}
