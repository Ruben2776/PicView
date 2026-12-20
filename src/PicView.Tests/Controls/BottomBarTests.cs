using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.DragAndDrop;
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
            var first = new FirstToolbarButton();
            var last = new LastToolbarButton();
            var copy = new CopyFileToolbarButton();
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
    public void CreateButton_EveryId_IsTheButtonSavedByThatId()
    {
        var ids = typeof(ToolbarButtonIds).GetFields()
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue()!);

        Assert.All(ids, id => Assert.Equal(id, ToolbarButtonDragDrop.GetId(ToolbarButtonDragDrop.CreateButton(id))));
    }

    [AvaloniaTheory]
    [InlineData(ToolbarButtonIds.PreviousArchive, "-1")]
    [InlineData(ToolbarButtonIds.NextArchive, "+1")]
    public void ArchiveButtons_ShowTheirStepAndTheArchiveIcon(string id, string text)
    {
        var button = Assert.IsAssignableFrom<TextIconButton>(ToolbarButtonDragDrop.CreateButton(id));

        Assert.Equal(text, button.Text);
        Assert.NotNull(button.Icon);
    }

    [AvaloniaFact]
    public void ToolbarButtons_RightClicked_ShareTheMenuOfTheirKind_AndDropItWhenRemoved()
    {
        var zoomIn = new ZoomInToolbarButton();
        var flip = new FlipToolbarButton();
        var open = new OpenToolbarButton();
        var settings = new SettingsToolbarButton();
        var next = new NextToolbarButton();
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
        bar.ButtonsPanel.Children.Select(ToolbarButtonDragDrop.GetId).ToArray();
}
