using Avalonia;
using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Views.Menu;

/// <summary>
/// The title bar's menu of File, Edit, View, Image, Navigate, Settings and Help, which the title bar's menu button
/// creates the first time it is opened.
/// </summary>
public partial class MainMenu : StyledMenu
{
    private readonly StyledMenuItem[] _topItems;

    public MainMenu()
    {
        InitializeComponent();
        _topItems =
        [
            FileMenuItem, EditMenuItem, ViewMenuItem, ImageMenuItem, NavigateMenuItem, SettingsMenuItem, HelpMenuItem
        ];
    }

    /// <summary>
    /// The number of top-level items, which share the title bar's width when the menu is truncated.
    /// </summary>
    public int TopItemCount => _topItems.Length;

    /// <summary>
    /// Opens the menu with its File item open.
    /// </summary>
    public void OpenFirst()
    {
        // A menu created while hidden has no laid-out items yet, and the File item needs its own to open its popup
        UpdateLayout();
        Open();
        FileMenuItem.Open();
    }

    /// <summary>
    /// Sets the padding of the top-level items: narrow when the title bar truncates the menu, regular otherwise.
    /// </summary>
    public void SetTopItemPadding(Thickness padding)
    {
        foreach (var item in _topItems)
        {
            item.Padding = padding;
        }
    }
}
