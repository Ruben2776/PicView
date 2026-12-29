using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using PicView.Avalonia.Input;

namespace PicView.Tests.Input;

/// <summary>
/// Wayland ends the connection of an app that closes a window before its popups, and with it all of its windows.
/// </summary>
public class OpenPopupsTests
{
    public OpenPopupsTests() => OpenPopups.Follow();

    [AvaloniaFact]
    public void ClosingWindow_ClosesItsPopupsFirst()
    {
        var (window, target) = ShownWindow();
        ToolTip.SetTip(target, "Copy");
        ToolTip.SetIsOpen(target, true);
        Assert.True(ToolTip.GetIsOpen(target));
        // The window stays, so only what happens before it closes counts
        window.Closing += (_, e) => e.Cancel = true;

        window.Close();

        Assert.False(ToolTip.GetIsOpen(target));
    }

    [AvaloniaFact]
    public void CloseIn_ClosesTheNewestPopupFirst()
    {
        var (window, target) = ShownWindow();
        List<string> closed = [];
        var first = new Popup { PlacementTarget = target, Child = new Border() };
        var second = new Popup { PlacementTarget = target, Child = new Border() };
        ((Panel)target).Children.AddRange([first, second]);
        first.Closed += (_, _) => closed.Add("first");
        second.Closed += (_, _) => closed.Add("second");
        first.Open();
        second.Open();

        OpenPopups.CloseIn(window);

        Assert.Equal(["second", "first"], closed);
        window.Close();
    }

    [AvaloniaFact]
    public void CloseIn_LeavesThePopupsOfAnotherWindow()
    {
        var (window, target) = ShownWindow();
        var (other, _) = ShownWindow();
        ToolTip.SetTip(target, "Copy");
        ToolTip.SetIsOpen(target, true);

        OpenPopups.CloseIn(other);

        Assert.True(ToolTip.GetIsOpen(target));
        window.Close();
        other.Close();
    }

    [AvaloniaFact]
    public void CloseMenusIn_LeavesAToolTip()
    {
        var (window, target) = ShownWindow();
        ToolTip.SetTip(target, "Copy");
        ToolTip.SetIsOpen(target, true);

        Assert.False(OpenPopups.CloseMenusIn(window));

        Assert.True(ToolTip.GetIsOpen(target));
        window.Close();
    }

    [AvaloniaFact]
    public void CloseMenusIn_MenuInAnotherWindow_IsLeftOpen()
    {
        var (window, target) = ShownWindow();
        var (other, _) = ShownWindow();
        var menu = new ContextMenu { Items = { new MenuItem { Header = "Copy" } } };
        menu.Open(target);

        Assert.False(OpenPopups.CloseMenusIn(other));
        Assert.True(menu.IsOpen);
        Assert.True(OpenPopups.CloseMenusIn(window));
        Assert.False(OpenPopups.CloseMenusIn(window));
        window.Close();
        other.Close();
    }

    // Headless has no popup windows, so popups open in an overlay layer, as in RotationContextMenuTests
    private static (Window Window, Control Target) ShownWindow()
    {
        var target = new Panel();
        var layers = new VisualLayerManager { EnableOverlayLayer = true, Child = target };
        typeof(VisualLayerManager)
            .GetProperty("EnablePopupOverlayLayer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(layers, true);
        var window = new Window { Content = layers };
        window.Show();
        return (window, target);
    }
}
