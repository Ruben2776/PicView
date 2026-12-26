using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using PicView.Avalonia.Views.Menu;
using PicView.Core.Config;

namespace PicView.Avalonia.Views.UC.Buttons;

/// <summary>
/// Makes the toolbar button of a <see cref="ToolbarButtonCatalog"/> entry, and tells which entry a button was made from.
/// </summary>
public static class ToolbarButtonFactory
{
    /// <summary>The entry a button was made from, null for any other button.</summary>
    public static readonly AttachedProperty<ToolbarButtonEntry?> EntryProperty =
        AvaloniaProperty.RegisterAttached<Button, ToolbarButtonEntry?>("Entry", typeof(ToolbarButtonFactory));

    /// <summary>
    /// Makes the toolbar button saved as <paramref name="id"/>, with its menu.
    /// </summary>
    /// <returns>Null when the catalog does not know the id, such as one of a button that was removed.</returns>
    public static Button? Create(string id)
    {
        if (ToolbarButtonCatalog.Find(id) is not { } entry)
        {
            return null;
        }

        var button = entry.Id switch
        {
            ToolbarButtonIds.Zoom => new ZoomToolbarButton(),
            ToolbarButtonIds.OneToOne => new OneToOneToolbarButton(),
            ToolbarButtonIds.Divider => new DividerToolbarButton(),
            _ => (Button)new ToolbarButton(entry)
        };
        button.SetValue(EntryProperty, entry);
        // As in the bottom bar, wherever it is shown: the picker, a drag ghost or the overflow menu (ADR-0060)
        button.FlowDirection = FlowDirection.LeftToRight;
        UseMenu(button, entry.Menu);
        return button;
    }

    /// <returns>Null when <paramref name="button"/> is not a toolbar button made here.</returns>
    public static ToolbarButtonEntry? EntryOf(Control? button) => button?.GetValue(EntryProperty);

    /// <summary>The <see cref="ToolbarButtonIds"/> id that <paramref name="button"/> is saved by.</summary>
    /// <returns><inheritdoc cref="EntryOf"/></returns>
    public static string? GetId(Control? button) => EntryOf(button)?.Id;

    private static void UseMenu(Button button, ToolbarMenu menu)
    {
        switch (menu)
        {
            case ToolbarMenu.File:
                ToolbarContextMenu.Use<OpenContextMenu>(button);
                break;
            case ToolbarMenu.Navigation:
                ToolbarContextMenu.Use<NavigationContextMenu>(button);
                break;
            case ToolbarMenu.Rotation:
                ToolbarContextMenu.Use<RotationContextMenu>(button);
                break;
            case ToolbarMenu.Settings:
                ToolbarContextMenu.Use<SettingsContextMenu>(button);
                break;
            case ToolbarMenu.None:
                break;
        }
    }
}
