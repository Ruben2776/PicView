using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PicView.Avalonia.Crop;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.CustomControls.Zoom;
using PicView.Avalonia.ImageTransformations;
using PicView.Avalonia.Input;
using PicView.Avalonia.Services;
using PicView.Avalonia.Views.Components;
using PicView.Avalonia.Views.Config;
using PicView.Core.Config;
using PicView.Core.ImageTransformations;
using PicView.Core.Localization;
using PicView.Core.ToolWindows;
using PicView.Core.ViewModels;
using PicView.Tests.WindowBehavior;
using R3;
using Orientation = PicView.Core.ImageTransformations.Orientation;
using static PicView.Tests.UI.TabViewsHarness;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;
using MouseButton = Avalonia.Input.MouseButton;

namespace PicView.Tests.Crop;

/// <summary>
/// The crop view zooms through its own zoom control (ADR-0027): its handles, border and size label keep their size
/// on screen, the zoom Actions reach it, and holding Space hands the pointer to the pan.
/// </summary>
[Collection("Sequential")]
public class CropControlTests
{
    public CropControlTests()
    {
        SetDefaults();
        TranslationManager.Init();
    }

    [AvaloniaFact]
    public void CropTool_UsesTheCropCommandsAndUpdatesTheSelectionAndCanvas()
        => WithLaidOutCrop((window, _, tab, surface) =>
        {
            var tools = window.MainWindowInitializer.ToolWindows;
            var view = Assert.IsType<CropView>(tools.ViewOf(SecondaryWindowKind.Crop));
            var crop = tab.Crop!;
            Assert.Same(crop.CropImageCommand, view.CropButton.Command);
            Assert.Same(crop.CopyCropImageCommand, view.CopyButton.Command);
            var actions = view.GetVisualDescendants().OfType<IconButton>().ToArray();
            Assert.Equal(6, actions.Length);
            Assert.All(actions, button =>
            {
                Assert.Same(tab.ParentWindowContext.RunActionCommand, button.Command);
                Assert.True(button.IsEffectivelyEnabled);
            });
            crop.SetSelection(20, 30, 320, 240);
            var preset = Assert.Single(view.PresetButtons, b => AutomationProperties.GetName(b) == "16:9");
            preset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(new PixelArea(20, 60, 320, 180), crop.SourceSelection);
            Assert.Equal(60, Canvas.GetTop(surface.MainRectangle));

            var host = Assert.IsType<ContentControl>(window.Content);
            host.Content = null;
            Settle(window);
            Assert.False(tools.IsOpen(SecondaryWindowKind.Crop));
            Assert.Same(crop, tab.Crop);
            host.Content = surface;
            Settle(window);
            Assert.True(tools.IsOpen(SecondaryWindowKind.Crop));
            Assert.Equal(new PixelArea(20, 60, 320, 180), crop.SourceSelection);
        });

    [AvaloniaFact]
    public void CropTool_ChoosingPresetAndFreeform_MarksOnlyTheActiveMode()
        => WithLaidOutCrop((window, _, tab, _) =>
        {
            var view = Assert.IsType<CropView>(window.MainWindowInitializer.ToolWindows.ViewOf(SecondaryWindowKind.Crop));
            var crop = tab.Crop!;
            crop.SetSelection(20, 30, 320, 240);
            var index = Array.FindIndex(view.PresetButtons, b => AutomationProperties.GetName(b) == "16:9");
            var preset = view.PresetButtons[index];
            Assert.Contains("selected", view.FreeformButton.Classes);
            preset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);
            Assert.Equal(index, crop.LockedPreset.Value);
            Assert.Equal(new PixelArea(20, 60, 320, 180), crop.SourceSelection);
            Assert.DoesNotContain("selected", view.FreeformButton.Classes);
            Assert.Same(preset, Assert.Single(view.PresetButtons, b => b.Classes.Contains("selected")));

            view.FreeformButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);
            Assert.Equal(-1, crop.LockedPreset.Value);
            Assert.Contains("selected", view.FreeformButton.Classes);
            Assert.DoesNotContain(view.PresetButtons, b => b.Classes.Contains("selected"));
        });

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void ResetSelection_FromMenuOrWindow_SelectsFullImageInFreeform(bool fromMenu)
        => WithLaidOutCrop((window, _, tab, surface) =>
        {
            var view = Assert.IsType<CropView>(window.MainWindowInitializer.ToolWindows.ViewOf(SecondaryWindowKind.Crop));
            var crop = tab.Crop!;
            crop.SetSelection(160, 120, 80, 60);
            view.PresetButtons[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(0, crop.LockedPreset.Value);

            if (fromMenu)
            {
                surface.ResetSelectionItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            }
            else
            {
                view.ResetSelectionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }

            Settle(window);
            Assert.Equal(new PixelArea(0, 0, 400, 300), crop.SourceSelection);
            Assert.Equal(-1, crop.LockedPreset.Value);
            Assert.Contains("selected", view.FreeformButton.Classes);
            Assert.Equal(0, Canvas.GetLeft(surface.MainRectangle));
            Assert.Equal(0, Canvas.GetTop(surface.MainRectangle));
            Assert.Equal(2, surface.ZoomPanControl.Scale);

            // The next preset uses the whole image, even after resetting a smaller selection.
            crop.ChoosePreset(0);
            Assert.Equal(new PixelArea(50, 0, 300, 300), crop.SourceSelection);
        }, openingZoom: 2);

    [AvaloniaFact]
    public void CropTool_MenuSelection_MatchesTheOutlinedPresetAndFreeform()
        => WithLaidOutCrop((window, _, tab, surface) =>
        {
            var view = Assert.IsType<CropView>(window.MainWindowInitializer.ToolWindows.ViewOf(SecondaryWindowKind.Crop));
            for (var i = 0; i < view.PresetButtons.Length; i++)
            {
                var (across, down) = CropViewModel.AspectRatios[i];
                var shape = Assert.Single(view.PresetButtons[i].GetVisualDescendants().OfType<Border>(),
                    b => b.Classes.Contains("ratioShape"));
                Assert.Equal((double)across / down, shape.Width / shape.Height, 6);
            }

            var item = Assert.Single(surface.AspectRatioItem.Items.OfType<MenuItem>(), m => m.Header is "4:3");
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Settle(window);
            var active = Assert.Single(view.PresetButtons, b => b.Classes.Contains("selected"));
            Assert.Equal("4:3", AutomationProperties.GetName(active));
            surface.FreeformItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Settle(window);
            Assert.Equal(-1, tab.Crop!.LockedPreset.Value);
            Assert.Contains("selected", view.FreeformButton.Classes);
        });

    [AvaloniaFact]
    public void DragInsideSelection_AtQuarterSize_MovesWithoutResizing()
        => WithLaidOutCrop((window, _, tab, crop) =>
        {
            tab.Crop!.SetSelection(20, 30, 100, 80);
            crop.UpdateSelectionLayout();
            window.UpdateLayout();

            Drag(window, crop.MainRectangle, 22, -10);

            Assert.Equal(new PixelArea(168, 80, 400, 320), tab.Crop.SourceSelection);
        }, fitScale: 0.25);

    [AvaloniaFact]
    public void RightHandle_AtQuarterSize_LeavesOneImagePixel()
        => WithLaidOutCrop((window, _, tab, crop) =>
        {
            tab.Crop!.SetSelection(20, 30, 320, 240);
            crop.UpdateSelectionLayout();
            window.UpdateLayout();

            Drag(window, crop.RightMiddleButton, -319.75, 0);

            Assert.Equal(new PixelArea(80, 120, 1, 960), tab.Crop.SourceSelection);
        }, fitScale: 0.25);

    [AvaloniaFact]
    public void ShiftCorner_AtBottomEdge_StaysSquareAndKeepsTheOppositeCorner()
        => WithLaidOutCrop((window, _, tab, crop) =>
        {
            tab.Crop!.SetSelection(100, 200, 80, 80);
            crop.UpdateSelectionLayout();
            window.UpdateLayout();

            Drag(window, crop.BottomRightButton, 40, 0, RawInputModifiers.Shift);

            Assert.Equal(new PixelArea(100, 200, 100, 100), tab.Crop.SourceSelection);
        });

    [AvaloniaFact]
    public void BottomRightHandle_DraggedWhileLocked_KeepsTheRatioInExactPixels()
        => WithLaidOutCrop((window, _, tab, crop) =>
        {
            tab.Crop!.SetSelection(20, 30, 320, 240);
            tab.Crop.ChoosePreset(5);
            crop.UpdateSelectionLayout();
            window.UpdateLayout();
            Drag(window, crop.BottomRightButton, 48, 0);

            // 320×180 widened by 48: 368 / 16 → 23 units, the top-left corner staying put
            Assert.Equal(new PixelArea(20, 60, 368, 207), tab.Crop.SourceSelection);
        });

    [AvaloniaFact]
    public void ViewChanged_ZoomedInsideALockedSelection_KeepsItsRatio()
        => WithLaidOutCrop((tab, crop) =>
        {
            tab.Crop!.SetSelection(250, 150, 160, 90);
            tab.Crop.ChoosePreset(5);

            crop.ZoomPanControl.ShowChildAt(4, new Point(350, 250));

            var selection = tab.Crop.SourceSelection;
            Assert.True(selection.Width < 160);
            Assert.Equal(selection.Width * 9, selection.Height * 16);
        });

    [AvaloniaFact]
    public async Task CropTool_ChangingHostsAndClosing_LeavesTheCropOpen()
    {
        using var backup = new ConfigFileBackup(new CropWindowConfig());
        await WithWindowAsync(async (window, vm, tab) =>
        {
            const SecondaryWindowKind kind = SecondaryWindowKind.Crop;
            var tools = window.MainWindowInitializer.ToolWindows;
            var host = new ContentControl();
            var dock = new ToolWindowDock();
            dock.Children.Add(host);
            window.SharedToolDock = dock;
            window.Content = dock;
            using var follow = tab.CurrentView.AsObservable().Subscribe(view => host.Content = view);
            tab.Display(BitmapModel("a.jpg"));
            var service = new CropService(tab, window);
            tab.CropService = service;
            await service.StartCropControlAsync();
            Settle(window);
            var crop = Assert.IsType<CropViewModel>(tab.Crop);
            var view = Assert.IsType<CropView>(tools.ViewOf(kind));
            Assert.Equal(ToolWindowMode.Windowed, tools.ModeOf(kind));
            Assert.False(Assert.IsAssignableFrom<Window>(TopLevel.GetTopLevel(view)).ShowActivated);

            // The platform title bar opens the menu attached to the shared view.
            view.ContextMenu!.Open();
            Settle(window);
            Assert.True(view.CropWindowMenu.IsOpen);
            var floating = Assert.IsAssignableFrom<MenuItem>(view.CropWindowMenu.Items[1]);
            floating.IsChecked = true;
            view.CropWindowMenu.Close();
            Settle(window);
            Assert.Equal(ToolWindowMode.Floating, tools.ModeOf(kind));
            // It opens by itself as a crop starts, so it must not take the Main Window's keys
            Assert.False(Assert.IsType<FloatingToolWindow>(TopLevel.GetTopLevel(view)).ShowActivated);
            Assert.True(await tools.ChangeStateAsync(kind, ToolWindowMode.Docked, ToolWindowEdge.Left));
            Assert.Equal(ToolWindowState.DockedLeft, crop.State.Value);
            Assert.True(await tools.ChangeStateAsync(kind, ToolWindowMode.Docked, ToolWindowEdge.Right));
            Assert.Equal(ToolWindowState.DockedRight, crop.State.Value);
            Assert.Same(view, tools.ViewOf(kind));
            Assert.Same(crop, tab.Crop);

            // Closing hides the tool for this crop only
            await tools.CloseAsync(kind);
            Settle(window);
            Assert.Same(crop, tab.Crop);
            Assert.True(service.IsCropping);
            Assert.False(tools.IsOpen(kind));
            Assert.True(vm.AppSettings.Activate().ShowCropWindow.Value);
            Assert.Empty(dock.TakenEdges);
            service.CloseCropControl();
            await service.StartCropControlAsync();
            Settle(window);
            Assert.True(tools.IsOpen(kind));
            Assert.Equal(ToolWindowEdge.Right, tools.EdgeOf(kind));
            service.CloseCropControl();
            Settle(window);
            Assert.False(tools.IsOpen(kind));
            Assert.True(vm.AppSettings.Activate().ShowCropWindow.Value);
            Assert.Empty(dock.TakenEdges);
        });
    }

    /// <summary>
    /// A move reports the tool's new state to the menu. That report must not come back as a request, which would undo
    /// a move made before it was handled.
    /// </summary>
    [AvaloniaFact]
    public async Task CropTool_MovedTwiceBeforeTheDispatcherRuns_StaysWhereItWasMovedLast()
    {
        using var backup = new ConfigFileBackup(new CropWindowConfig());
        await WithWindowAsync(async (window, _, tab) =>
        {
            const SecondaryWindowKind kind = SecondaryWindowKind.Crop;
            var tools = window.MainWindowInitializer.ToolWindows;
            var host = new ContentControl();
            var dock = new ToolWindowDock();
            dock.Children.Add(host);
            window.SharedToolDock = dock;
            window.Content = dock;
            using var follow = tab.CurrentView.AsObservable().Subscribe(view => host.Content = view);
            tab.Display(BitmapModel("a.jpg"));
            var service = new CropService(tab, window);
            tab.CropService = service;
            await service.StartCropControlAsync();
            Settle(window);
            var crop = Assert.IsType<CropViewModel>(tab.Crop);

            // Neither is awaited before the next, as when the first one's save completes at once
            var left = tools.ChangeStateAsync(kind, ToolWindowMode.Docked, ToolWindowEdge.Left);
            var right = tools.ChangeStateAsync(kind, ToolWindowMode.Docked, ToolWindowEdge.Right);
            Assert.True(await left);
            Assert.True(await right);
            Settle(window);

            Assert.Equal(ToolWindowState.DockedRight, crop.State.Value);
            Assert.Equal(ToolWindowEdge.Right, tools.EdgeOf(kind));
            service.CloseCropControl();
            Settle(window);
        });
    }

    [AvaloniaFact]
    public void CropTool_ContextMenuAndSettings_FollowTheWindowWithoutChangingTheSelection()
        => WithWindow((window, vm, tab) =>
        {
            const SecondaryWindowKind kind = SecondaryWindowKind.Crop;
            var tools = window.MainWindowInitializer.ToolWindows;
            tab.Display(BitmapModel("a.jpg"));
            using var crop = new CropViewModel(tab.Zoom, 400, 300);
            tab.Crop = crop;
            var surface = Assert.IsType<CropControl>(ViewOf(tab));
            var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = surface };
            typeof(VisualLayerManager)
                .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(layers, true);
            window.Content = layers;
            Settle(window);
            crop.SetSelection(20, 30, 320, 180);

            var settings = new CropSettingsView { DataContext = vm.Core };
            var settingsWindow = new Window { Content = settings };
            settingsWindow.Show();
            try
            {
                var toggle = settings.ShowCropWindowToggleButton;
                Assert.True(toggle.IsChecked);
                Assert.False(surface.SizeBorder.IsVisible);
                var hide = settings.HideSizePreviewWhenWindowIsOpenToggleButton;
                Assert.True(hide.IsEnabled);
                hide.IsChecked = false;
                Settle(window);
                Assert.True(surface.SizeBorder.IsVisible);
                Assert.False(Settings.UIProperties.HideSizePreviewWhenWindowIsOpen);
                hide.IsChecked = true;
                Settle(window);
                Assert.False(surface.SizeBorder.IsVisible);
                Assert.IsAssignableFrom<Window>(TopLevel.GetTopLevel(tools.ViewOf(kind))).Close();
                Settle(window);
                Assert.False(tools.IsOpen(kind));
                Assert.True(surface.SizeBorder.IsVisible);
                Assert.True(toggle.IsChecked);
                Assert.True(Settings.UIProperties.ShowCropWindow);
                Assert.Same(crop, tab.Crop);

                // Closing the window hides it for this crop. One click in the crop menu should reopen it.
                surface.CropContextMenu.Open(surface);
                Settle(window);
                var actions = surface.CropContextMenu.Items.OfType<MenuItem>()
                    .Where(item => item.CommandParameter is string).ToArray();
                Assert.Equal(6, actions.Length);
                Assert.All(actions, item => Assert.True(item.IsEffectivelyEnabled));
                var show = surface.ShowCropWindowItem;
                Assert.False(show.IsChecked);
                ClickShowCropWindow();
                Assert.True(toggle.IsChecked);
                Assert.True(tools.IsOpen(kind));
                Assert.True(show.IsChecked);
                Assert.False(surface.SizeBorder.IsVisible);

                // Ordinary menu clicks still update the preference in Settings.
                ClickShowCropWindow();
                Assert.False(tools.IsOpen(kind));
                Assert.False(toggle.IsChecked);
                Assert.False(show.IsChecked);
                ClickShowCropWindow();
                Assert.True(tools.IsOpen(kind));
                Assert.True(toggle.IsChecked);
                Assert.True(show.IsChecked);

                toggle.IsChecked = false;
                Settle(window);
                Assert.False(tools.IsOpen(kind));
                Assert.True(surface.SizeBorder.IsVisible);
                Assert.False(hide.IsEnabled);
                settings.ShowSizePreviewToggleButton.IsChecked = false;
                Settle(window);
                Assert.False(surface.SizeBorder.IsVisible);
                Assert.False(Settings.UIProperties.ShowSizePreview);
                settings.ShowSizePreviewToggleButton.IsChecked = true;
                toggle.IsChecked = true;
                Settle(window);
                Assert.True(tools.IsOpen(kind));
                Assert.False(surface.SizeBorder.IsVisible);
                var view = Assert.IsType<CropView>(tools.ViewOf(kind));
                view.CropWindowMenu.Open();
                Settle(window);
                var close = Assert.IsAssignableFrom<MenuItem>(view.CropWindowMenu.Items.Last());
                close.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Settle(window);
                Assert.False(tools.IsOpen(kind));
                Assert.False(show.IsChecked);
                Assert.True(toggle.IsChecked);
                Assert.Same(crop, tab.Crop);
                Assert.Equal(new PixelArea(20, 30, 320, 180), crop.SourceSelection);

                void ClickShowCropWindow()
                {
                    if (!surface.CropContextMenu.IsOpen)
                    {
                        surface.CropContextMenu.Open(surface);
                        Settle(window);
                    }

                    var center = new Point(show.Bounds.Width / 2, show.Bounds.Height / 2);
                    var point = show.TranslatePoint(center, window)!.Value;
                    window.MouseDown(point, MouseButton.Left);
                    window.MouseUp(point, MouseButton.Left);
                    Settle(window);
                }
            }
            finally
            {
                settingsWindow.Close();
                window.Content = null;
                tab.Crop = null;
            }
        });

    [AvaloniaFact]
    public void ScaleChanged_ToTwo_HalvesTheHandlesAndTheBorder()
        => WithCrop((_, _, tab, crop) =>
        {
            crop.ZoomPanControl.SetScaleImmediate(2);

            AssertScaled(crop.TopLeftButton, 0.5);
            AssertScaled(crop.BottomRightButton, 0.5);
            AssertScaled(crop.RightMiddleButton, 0.5);
            AssertScaled(crop.SizeBorder, 0.5);
            Assert.Equal(new Thickness(1), crop.MainRectangle.BorderThickness);
        });

    [AvaloniaFact]
    public void ScaleChanged_BelowOne_GrowsTheHandles()
    {
        Settings.Zoom.AvoidZoomingOut = false;
        WithCrop((_, _, _, crop) =>
        {
            crop.ZoomPanControl.SetScaleImmediate(0.5);

            AssertScaled(crop.TopLeftButton, 2);
            Assert.Equal(new Thickness(4), crop.MainRectangle.BorderThickness);
        });
    }

    [AvaloniaFact]
    public void ScaleChanged_ReportsTheZoomFactorToTheTab()
        => WithCrop((_, _, tab, crop) =>
        {
            crop.ZoomPanControl.SetScaleImmediate(2);

            Assert.Equal(2, tab.Zoom.Factor);
        });

    [AvaloniaFact]
    public void ZoomIn_ThroughTheZoomTarget_ZoomsTheCrop()
        => WithCrop((_, _, _, crop) =>
        {
            ((IZoomScrollTarget)crop).ZoomIn();

            Assert.Equal(1.2, crop.ZoomPanControl.Scale);
        });

    [AvaloniaFact]
    public void ResetZoom_ActionWhileCropping_ResetsTheCrop()
        => WithCrop((_, vm, _, crop) =>
        {
            crop.ZoomPanControl.SetScaleImmediate(2);

            RotationManager.ResetZoom(vm);

            Assert.Equal(1, crop.ZoomPanControl.Scale);
        });

    [AvaloniaFact]
    public void CanScrollVertically_IsFalse()
        => WithCrop((_, _, _, crop) =>
        {
            IZoomScrollTarget target = crop;

            Assert.False(target.CanScrollVertically);
            Assert.False(target.IsImageTallerThanViewer);
        });

    [AvaloniaFact]
    public void SpaceHeld_TurnsOffTheSelectionsHitTesting()
        => WithCrop((window, _, _, crop) =>
        {
            // The test window has no main view, so a host presents the crop, as the main view does
            window.Content = new ContentControl { Content = crop };
            Settle(window);
            Assert.True(crop.IsLoaded);
            Assert.True(crop.RootCanvas.IsHitTestVisible);

            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Assert.False(crop.RootCanvas.IsHitTestVisible);

            window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Assert.True(crop.RootCanvas.IsHitTestVisible);
        });

    [AvaloniaFact]
    public void UpdateSelectionLayout_AtAFractionOfAViewUnit_DimsAllButTheSelectionInOneShape()
        => WithCrop((_, vm, tab, crop) =>
        {
            // A selection on image pixels lies at fractions of a view unit. Four dimming rectangles side by side
            // left seams there, and layout rounding moved the border off the pixels it marks
            vm.ImageWidth.Value = 1000;
            vm.ImageHeight.Value = 750;
            tab.Zoom.SetFitScale(0.25);
            tab.Crop = new CropViewModel(tab.Zoom, 4000, 3000);
            tab.Crop.SetSelection(100.25, 50.5, 200.25, 100.75);

            crop.UpdateSelectionLayout();

            var dimming = Assert.IsType<GeometryGroup>(crop.Dimming.Data);
            Assert.Equal(FillRule.EvenOdd, dimming.FillRule);
            Assert.Equal(2, dimming.Children.Count);
            Assert.Equal(new Rect(0, 0, 1000, 750), Assert.IsType<RectangleGeometry>(dimming.Children[0]).Rect);
            Assert.Equal(new Rect(100.25, 50.5, 200.25, 100.75),
                Assert.IsType<RectangleGeometry>(dimming.Children[1]).Rect);
            Assert.Equal(100.25, Canvas.GetLeft(crop.MainRectangle));
            Assert.Equal(50.5, Canvas.GetTop(crop.MainRectangle));
            Assert.False(crop.RootCanvas.UseLayoutRounding);
            Assert.False(crop.MainRectangle.UseLayoutRounding);
        });

    [AvaloniaFact]
    public void ViewChanged_AwayFromTheSelection_MovesTheSelectionIntoView()
        => WithLaidOutCrop((tab, crop) =>
        {
            tab.Crop!.SetSelection(10, 10, 40, 30);
            crop.UpdateSelectionLayout();

            // Four times zoom about a point near the bottom right shows 100 by 75 of the image, from 300, 212.5
            crop.ZoomPanControl.ShowChildAt(4, new Point(350, 250));

            Assert.Equal(new Rect(300, 212.5, 100, 75), crop.VisibleSurfaceRect());
            Assert.Equal(300, tab.Crop.SelectionX.Value);
            Assert.Equal(213, tab.Crop.SelectionY.Value);
            Assert.Equal(40, tab.Crop.SelectionWidth.Value);
            Assert.Equal(30, tab.Crop.SelectionHeight.Value);
            Assert.Equal(300, Canvas.GetLeft(crop.MainRectangle));
        });

    [AvaloniaFact]
    public void ViewChanged_WithTheSelectionAtTheTopOfAZoomedView_KeepsTheSizeLabelInView()
        => WithLaidOutCrop((tab, crop) =>
        {
            // The view shows 100 by 75 of the image from 300, 212.5, and the selection touches its top
            tab.Crop!.WindowClosed.Value = true;
            crop.UpdateLayout();
            tab.Crop!.SetSelection(320, 213, 40, 30);

            crop.ZoomPanControl.ShowChildAt(4, new Point(350, 250));

            // The label is drawn at a quarter of its box, from the box's bottom left
            var label = crop.SizeBorder.Bounds.Size;
            var shownTop = Canvas.GetTop(crop.SizeBorder) + label.Height - label.Height / 4;
            var shownRight = Canvas.GetLeft(crop.SizeBorder) + label.Width / 4;
            Assert.True(label.Height > 0);
            Assert.Equal(212.5, shownTop, 6);
            Assert.True(shownRight <= 400);
            Assert.True(Canvas.GetLeft(crop.SizeBorder) >= 300);
        });

    [AvaloniaFact]
    public void UpdateSelectionLayout_WithAnEdgeOutOfView_HidesThatEdgesHandles()
        => WithLaidOutCrop((tab, crop) =>
        {
            crop.ZoomPanControl.ShowChildAt(4, new Point(350, 250));
            // Wider than the view shows: its left edge is out of view while its top, bottom and right edges are in.
            // Set after the zoom, which would cut it to the view
            tab.Crop!.SetSelection(10, 230, 380, 30);
            crop.UpdateSelectionLayout();

            Assert.False(crop.LeftMiddleButton.IsVisible);
            Assert.True(crop.RightMiddleButton.IsVisible);
            Assert.True(crop.TopRightButton.IsVisible);
            Assert.False(crop.TopLeftButton.IsVisible);
            Assert.True(crop.TopMiddleButton.IsVisible);
            Assert.True(crop.BottomMiddleButton.IsVisible);

            crop.ZoomPanControl.ShowChildAt(1, new Point(200, 150));

            Assert.True(crop.LeftMiddleButton.IsVisible);
            Assert.True(crop.TopLeftButton.IsVisible);
        });

    [AvaloniaFact]
    public void ContextMenuOpened_WithSpaceHeld_ForgetsSpace()
        => WithLaidOutCrop((tab, crop) =>
        {
            // The menu takes the keyboard, so the window may never see Space released
            var window = (Window)TopLevel.GetTopLevel(crop)!;
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Assert.True(crop.ZoomPanControl.IsSpaceHeld);

            // The headless window cannot show a popup, so the menu's own event stands in for opening it
            crop.ContextMenu!.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));

            Assert.False(crop.ZoomPanControl.IsSpaceHeld);
            Assert.True(crop.RootCanvas.IsHitTestVisible);
        });

    [AvaloniaFact]
    public void TallImageInAShorterView_ZoomedIn_ReachesItsTopAndBottom()
        => WithLaidOutCrop((_, crop) =>
        {
            // With scrolling on, an image is fitted taller than the view
            crop.ZoomPanControl.ShowChildAt(2, new Point(200, 0));
            Assert.Equal(0, crop.VisibleSurfaceRect().Y);

            crop.ZoomPanControl.ShowChildAt(2, new Point(200, 600));
            Assert.Equal(600, crop.VisibleSurfaceRect().Bottom);
        }, imageHeight: 600);

    [AvaloniaFact]
    public void ViewChanged_WithTheSelectionInView_LeavesTheSelection()
        => WithLaidOutCrop((tab, crop) =>
        {
            tab.Crop!.SetSelection(320, 230, 40, 30);

            crop.ZoomPanControl.ShowChildAt(4, new Point(350, 250));

            Assert.Equal(320, tab.Crop.SelectionX.Value);
            Assert.Equal(230, tab.Crop.SelectionY.Value);
        });

    [AvaloniaFact]
    public void ViewChanged_ZoomedInsideTheSelection_CutsTheSelectionToTheView()
        => WithLaidOutCrop((tab, crop) =>
        {
            tab.Crop!.SetSelection(250, 150, 150, 150);

            // Shows 100 by 75 from 300, 212.5, whose whole pixels run from 300, 213 to 400, 287
            crop.ZoomPanControl.ShowChildAt(4, new Point(350, 250));

            Assert.Equal(new PixelArea(300, 213, 100, 74), tab.Crop.SourceSelection);
            Assert.Equal(300, Canvas.GetLeft(crop.MainRectangle));
            Assert.Equal(213, Canvas.GetTop(crop.MainRectangle));
        });

    [AvaloniaFact]
    public void ViewChanged_WithASelectionWiderThanTheView_KeepsItsEdgeInView()
        => WithLaidOutCrop((tab, crop) =>
        {
            // Its right edge at 390 is in the view, its left edge at 10 is not
            tab.Crop!.SetSelection(10, 230, 380, 30);

            crop.ZoomPanControl.ShowChildAt(4, new Point(350, 250));

            Assert.Equal(new PixelArea(300, 230, 90, 30), tab.Crop.SourceSelection);
            Assert.True(crop.LeftMiddleButton.IsVisible);
            Assert.True(crop.TopLeftButton.IsVisible);
        });

    [AvaloniaFact]
    public void TurnRight_SizesTheSurfaceToTheTurnedImage()
        => WithLaidOutCrop((window, _, tab, crop) =>
        {
            tab.Orientation.TurnRight();
            Settle(window);

            Assert.Equal(new Size(300, 400), crop.CropSurface.Bounds.Size);
        });

    [AvaloniaFact]
    public void HalfTurn_MovesTheDrawnSelection()
        => WithLaidOutCrop((window, _, tab, crop) =>
        {
            tab.Crop!.SetSelection(10, 20, 100, 50);
            tab.Orientation.TurnTo(2);
            Settle(window);

            Assert.Equal(290, Canvas.GetLeft(crop.MainRectangle));
            Assert.Equal(230, Canvas.GetTop(crop.MainRectangle));
        });

    [AvaloniaFact]
    public void TurnRight_UnzoomedWithTheSelectionAtTheBottomRight_KeepsTheSameContentSelected()
        => WithLaidOutCrop((window, vm, tab, crop) =>
        {
            // Turned right, the selection lies at 0, 300 of the 300 by 400 image as shown: outside the unturned
            // surface, and below the 300 a view this high shows until the window fits the turned image
            tab.Crop!.SetSelection(300, 250, 100, 50);
            tab.Orientation.TurnRight();
            // The window's fitter posts its fit of the turned image, here 225 by 300 at three quarters
            Dispatcher.UIThread.Post(() =>
            {
                tab.Zoom.SetFitScale(0.75);
                vm.ImageWidth.Value = 225;
                vm.ImageHeight.Value = 300;
            }, DispatcherPriority.Normal);
            Settle(window);

            Assert.Equal(new PixelArea(300, 250, 100, 50), tab.Crop.SourceSelection);
            Assert.Equal(new Size(225, 300), crop.CropSurface.Bounds.Size);
            Assert.Equal(0, Canvas.GetLeft(crop.MainRectangle));
            Assert.Equal(225, Canvas.GetTop(crop.MainRectangle));
        });

    [AvaloniaFact]
    public void TurnRight_WhileZoomedIn_PullsTheSelectionIntoView()
        => WithLaidOutCrop((window, _, tab, crop) =>
        {
            // In the part the view shows, 100 by 75 from 300, 212.5, so the zoom itself leaves it
            tab.Crop!.SetSelection(320, 230, 40, 30);
            crop.ZoomPanControl.ShowChildAt(4, new Point(350, 250));
            Assert.Equal(new PixelArea(320, 230, 40, 30), tab.Crop.SourceSelection);

            tab.Orientation.TurnRight();
            Settle(window);

            // Turned right the same pixels lie at 40, 320 of the image as shown, out of what the view now shows
            var turned = new Rect(40, 320, 30, 40);
            var visible = crop.VisibleSurfaceRect();
            Assert.False(visible.Contains(turned.TopLeft) && visible.Contains(turned.BottomRight),
                $"{turned} {visible}");

            var selection = new Rect(tab.Crop.SelectionX.Value, tab.Crop.SelectionY.Value,
                tab.Crop.SelectionWidth.Value, tab.Crop.SelectionHeight.Value);
            Assert.True(visible.Contains(selection.TopLeft) && visible.Contains(selection.BottomRight),
                $"{selection} {visible}");
            Assert.Equal(new Size(30, 40), selection.Size);
        });

    [AvaloniaFact]
    public void Reloaded_AfterBeingDetached_StillFollowsATurn()
        => WithLaidOutCrop((window, _, tab, crop) =>
        {
            tab.Crop!.SetSelection(10, 20, 100, 50);
            // As when another tab is shown during the crop and this one again after
            var host = (ContentControl)window.Content!;
            window.Content = null;
            Settle(window);
            Assert.False(crop.IsLoaded);
            window.Content = host;
            Settle(window);
            Assert.True(crop.IsLoaded);

            tab.Orientation.TurnTo(2);
            Settle(window);

            Assert.Equal(290, Canvas.GetLeft(crop.MainRectangle));
            Assert.Equal(230, Canvas.GetTop(crop.MainRectangle));
        });

    [AvaloniaFact]
    public void CloseCropControl_StopsTheClosedCropFollowingTheTab()
        => WithLaidOutCrop((window, _, tab, _) =>
        {
            var service = new CropService(tab, window);
            var closed = tab.Crop!;
            var turned = 0;
            using var subscription = closed.Turned.Subscribe(_ => turned++);

            service.CloseCropControl();
            Settle(window);
            tab.Orientation.TurnRight();
            Settle(window);

            Assert.Null(tab.Crop);
            Assert.Equal(0, turned);
            Assert.Equal(Orientation.Upright, closed.Orientation);
            // A binding still holding the closed crop reads its last values without throwing
            Assert.Equal(400, closed.ShownWidth.Value);
            Assert.True(closed.SelectionWidth.Value > 0);
        });

    [AvaloniaFact]
    public void CloseCropCommand_ThroughTheService_ClosesAndStopsTheCropFollowingTheTab()
        => WithLaidOutCrop((window, _, tab, _) =>
        {
            // Wired as the service wires a crop it opens: the close runs inside the crop's own command
            var service = new CropService(tab, window);
            var closed = tab.Crop!;
            using var wiring = closed.CloseCropCommand.Subscribe(_ => service.CloseCropControl());

            closed.CloseCropCommand.Execute(Unit.Default);
            Settle(window);
            tab.Orientation.TurnRight();
            Settle(window);

            Assert.Null(tab.Crop);
            Assert.Equal(Orientation.Upright, closed.Orientation);
        });

    [AvaloniaFact]
    public void RotationManagerRotateRight_WithACropShown_TurnsTheTab()
        => WithLaidOutCrop((window, vm, tab, _) =>
        {
            RotationManager.RotateRight(vm, window);

            Assert.Equal(1, tab.Orientation.Current.CurrentValue.QuarterTurns);
        });

    [AvaloniaFact]
    public void RotationManagerFlip_WithACropShown_FlipsTheTab()
        => WithLaidOutCrop((_, vm, tab, _) =>
        {
            RotationManager.Flip(vm);

            Assert.True(tab.Orientation.Current.CurrentValue.IsFlipped);
        });

    [AvaloniaTheory]
    [InlineData(1, 300)]
    [InlineData(4, 300)]
    [InlineData(1, 600)]
    public void OpeningCrop_SelectsEverySourcePixel(double zoom, int height)
        => WithLaidOutCrop((_, _, tab, surface) =>
        {
            Assert.Equal(new PixelArea(0, 0, 400, (uint)height), tab.Crop!.SourceSelection);
            Assert.Equal(400 / zoom, surface.VisibleSurfaceRect().Width, 5);
        }, height, zoom);

    private static void WithLaidOutCrop(Action<TabViewModel, CropControl> test, double imageHeight = 300)
        => WithLaidOutCrop((_, _, tab, crop) => test(tab, crop), imageHeight);

    private static void Drag(TestMainWindow window, Control handle, double dx, double dy,
        RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var from = handle.TranslatePoint(new Point(handle.Bounds.Width / 2, handle.Bounds.Height / 2), window)!.Value;
        var to = new Point(from.X + dx, from.Y + dy);
        window.MouseDown(from, MouseButton.Left, modifiers);
        Dispatcher.UIThread.RunJobs();
        modifiers |= RawInputModifiers.LeftMouseButton;
        window.MouseMove(new Point(from.X + dx / 2, from.Y + dy / 2), modifiers);
        Dispatcher.UIThread.RunJobs();
        window.MouseMove(to, modifiers);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(to, MouseButton.Left, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    // A crop fitted to a width of 400 in a 400 by 300 view, hosted and laid out
    private static void WithLaidOutCrop(
        Action<TestMainWindow, MainWindowViewModel, TabViewModel, CropControl> test, double imageHeight = 300,
        double openingZoom = 1, double fitScale = 1)
        => WithWindow((window, vm, tab) =>
        {
            vm.ImageWidth.Value = 400;
            vm.ImageHeight.Value = imageHeight;
            vm.ScrollViewerWidth.Value = 400;
            vm.ScrollViewerHeight.Value = 300;
            tab.Display(BitmapModel("a.jpg"));
            tab.Zoom.SetFitScale(fitScale);
            tab.Crop = new CropViewModel(tab.Zoom, (uint)(400 / fitScale), (uint)(imageHeight / fitScale), tab.Orientation);
            var crop = Assert.IsType<CropControl>(ViewOf(tab));
            if (openingZoom > 1)
            {
                crop.SetZoomView(new ZoomView(openingZoom, 0.5, 0.5));
            }

            window.Content = new ContentControl { Content = crop };
            Settle(window);
            Assert.True(crop.IsLoaded);
            test(window, vm, tab, crop);
        });

    private static void AssertScaled(Control element, double expected)
    {
        var transform = Assert.IsType<ScaleTransform>(element.RenderTransform);
        Assert.Equal(expected, transform.ScaleX);
        Assert.Equal(expected, transform.ScaleY);
    }

    // A tab that shows a bitmap and has a crop open, so its view is the crop control
    private static void WithCrop(Action<TestMainWindow, MainWindowViewModel, TabViewModel, CropControl> test)
        => WithWindow((window, vm, tab) =>
        {
            tab.Display(BitmapModel("a.jpg"));
            tab.Crop = new CropViewModel(tab.Zoom, 2, 2);
            test(window, vm, tab, Assert.IsType<CropControl>(ViewOf(tab)));
        });
}
