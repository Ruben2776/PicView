using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using PicView.Avalonia.Views.Menu;
using PicView.Avalonia.Views.UC.Buttons;
using PicView.Core.Config;
using PicView.Tests.UI;
using BottomBar = PicView.Avalonia.Views.Components.BottomBar;

namespace PicView.Tests.Controls;

[Collection("Sequential")]
public class BottomBarTests
{
    public BottomBarTests()
    {
        SetDefaults();
    }

    [AvaloniaFact]
    public void ToolbarButtons_FollowTheActiveTabsFileAndNavigationAvailability()
    {
        TabViewsHarness.WithWindow((window, vm, tab) =>
        {
            var first = ToolbarButtonFactory.Create(ToolbarButtonIds.First)!;
            var last = ToolbarButtonFactory.Create(ToolbarButtonIds.Last)!;
            var copy = ToolbarButtonFactory.Create(ToolbarButtonIds.CopyFile)!;
            window.Content = new StackPanel { Children = { first, last, copy } };
            TabViewsHarness.Settle(window);
            Assert.False(copy.IsEffectivelyEnabled);
            Assert.False(first.IsEffectivelyEnabled);
            Assert.False(last.IsEffectivelyEnabled);

            vm.WindowSettings.IsLooping.Value = false;
            tab.Display(TabViewsHarness.BitmapModel("a.jpg"));
            tab.Initialize();
            FileInfo[] files = [new("a.jpg"), new("b.jpg")];
            tab.ImageIterator!.Initialize(files, 0);
            TabViewsHarness.Settle(window);
            Assert.True(copy.IsEffectivelyEnabled);
            Assert.False(first.IsEffectivelyEnabled);
            Assert.True(last.IsEffectivelyEnabled);

            tab.ImageIterator.Initialize(files, 1);
            TabViewsHarness.Settle(window);
            Assert.True(first.IsEffectivelyEnabled);
            Assert.False(last.IsEffectivelyEnabled);
        });
    }

    [AvaloniaFact]
    public void ButtonsPanel_NoSavedLayout_IsTheDefaultLayout()
    {
        var bar = new BottomBar();

        Assert.Equal(ToolbarButtonIds.Default, Ids(bar));
    }

    [AvaloniaFact]
    public void ButtonsPanel_SavedLayout_IsInItsOrderAndSkipsUnknownIds()
    {
        Settings.UIProperties.ToolbarButtons =
            [ToolbarButtonIds.Next, "RemovedButton", ToolbarButtonIds.Print, ToolbarButtonIds.Open];
        try
        {
            var bar = new BottomBar();

            Assert.Equal([ToolbarButtonIds.Next, ToolbarButtonIds.Print, ToolbarButtonIds.Open], Ids(bar));
        }
        finally
        {
            Settings.UIProperties.ToolbarButtons = null;
        }
    }

    [AvaloniaFact]
    public void ButtonsPanel_Buttons_HaveALeftBorder_AndTheLastAlsoARightBorder()
    {
        var buttons = new BottomBar().ButtonsPanel.Children.Cast<TemplatedControl>().ToArray();

        Assert.All(buttons[..^1], button => Assert.Equal(new Thickness(1, 0, 0, 0), button.BorderThickness));
        Assert.Equal(new Thickness(1, 0, 1, 0), buttons[^1].BorderThickness);
    }

    [AvaloniaFact]
    public void EveryId_CanBeSavedAndShown()
    {
        Settings.UIProperties.ToolbarButtons = [.. ToolbarButtonIds.All];
        try
        {
            Assert.Equal(ToolbarButtonIds.All, Ids(new BottomBar()));
        }
        finally
        {
            Settings.UIProperties.ToolbarButtons = null;
        }
    }

    [AvaloniaTheory]
    [InlineData(ToolbarButtonIds.PreviousArchive, "-1")]
    [InlineData(ToolbarButtonIds.NextArchive, "+1")]
    public void ArchiveButtons_ShowTheirStepAndTheArchiveIcon(string id, string text)
    {
        var button = Assert.IsType<ToolbarButton>(ToolbarButtonFactory.Create(id));

        Assert.Equal(text, button.StepText?.Text);
        Assert.NotNull(button.Icon);
    }

    [AvaloniaFact]
    public void ToolbarButtons_RightClicked_ShareTheMenuOfTheirKind_AndDropItWhenRemoved()
    {
        var zoomIn = ToolbarButtonFactory.Create(ToolbarButtonIds.ZoomIn)!;
        var flip = ToolbarButtonFactory.Create(ToolbarButtonIds.Flip)!;
        var open = ToolbarButtonFactory.Create(ToolbarButtonIds.Open)!;
        var settings = ToolbarButtonFactory.Create(ToolbarButtonIds.Settings)!;
        var next = ToolbarButtonFactory.Create(ToolbarButtonIds.Next)!;
        var panel = new StackPanel { Children = { zoomIn, flip, open, settings, next } };
        // Headless has no popup windows, so the menus open in a popup overlay layer, as in SettingsSearchViewTests
        var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = panel };
        typeof(VisualLayerManager)
            .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(layers, true);
        var window = new Window { Content = layers };
        window.Show();
        try
        {
            Assert.Null(zoomIn.ContextMenu);

            RightClick(zoomIn);

            var menu = Assert.IsType<RotationContextMenu>(zoomIn.ContextMenu);
            Assert.True(menu.IsOpen);
            menu.Close();
            RightClick(zoomIn);
            Assert.True(menu.IsOpen, "A button that has its menu opens it again");
            menu.Close();

            RightClick(flip);
            RightClick(open);
            RightClick(settings);
            RightClick(next);
            Assert.Same(menu, flip.ContextMenu);
            Assert.IsType<OpenContextMenu>(open.ContextMenu);
            Assert.IsType<SettingsContextMenu>(settings.ContextMenu);
            Assert.IsType<NavigationContextMenu>(next.ContextMenu);
            next.ContextMenu!.Close();

            panel.Children.Remove(zoomIn);

            Assert.Null(zoomIn.ContextMenu);
        }
        finally
        {
            window.Close();
        }

        static void RightClick(Control button) => button.RaiseEvent(new ContextRequestedEventArgs());
    }

    private static string?[] Ids(BottomBar bar) =>
        bar.ButtonsPanel.Children.Select(ToolbarButtonFactory.GetId).ToArray();
}
