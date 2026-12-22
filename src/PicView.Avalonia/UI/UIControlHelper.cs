using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Views.Main;
using PicView.Avalonia.Views.Menu;
using PicView.Core.ViewModels;
using BottomBar = PicView.Avalonia.Views.Components.BottomBar;
using DropDownMenu = PicView.Avalonia.Views.Menu.DropDownMenu;
using EditableTitlebar = PicView.Avalonia.Views.UC.Interactable.EditableTitlebar;
using ToolTipMessage = PicView.Avalonia.Views.UC.Decorations.ToolTipMessage;

namespace PicView.Avalonia.UI;

public class UIControlHelper
{
    public MainWindow? GetMainWindow { get; private set; }
    public MainView? GetMainView { get; private set; }
    public DraggableTabControl? GetMainTabControl { get; private set; }
    public Control? GetTitlebar { get; private set; }
    public EditableTitlebar? GetEditableTitlebar { get; private set; }
    public BottomBar? GetBottomBar { get; private set; }
    public DropDownMenu? GetDropDownMenu { get; private set; }
    public ToolTipMessage? GetToolTipMessage { get; private set; }

    public void Initialize(MainWindow mainWindow)
    {
        GetMainWindow = mainWindow;
        GetMainView = mainWindow.SharedMainView;
        GetTitlebar = mainWindow.SharedTitleBar;
        GetEditableTitlebar = mainWindow.SharedTitleBar.FindControl<EditableTitlebar>("EditableTitlebar");
        GetBottomBar = mainWindow.SharedBottomBar;
        GetToolTipMessage = GetMainView?.MainPanel.FindControl<ToolTipMessage>("ToolTipMessage");
        GetMainTabControl = GetMainView.MainTabControl;
    }
    
    /// <summary>
    /// Points <see cref="GetTitlebar"/> and <see cref="GetEditableTitlebar"/> at <paramref name="titleBar"/>, the
    /// titlebar the window shows now.
    /// </summary>
    public void SetTitlebar(MainTitleBar titleBar)
    {
        GetTitlebar = titleBar;
        GetEditableTitlebar = titleBar.SharedEditableTitlebar;
    }

    /// <summary>
    /// Adds the drop-down menu to the main view, once: a window with the simple titlebar has none until it switches
    /// to the standard one.
    /// </summary>
    public void AddDropDownMenu(MainWindow mainWindow)
    {
        if (GetDropDownMenu is not null || GetMainView is null)
        {
            return;
        }

        var dropDownMenu = new DropDownMenu(mainWindow)
        {
            Name = "DropDownMenu",
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(3, 0, 3, 0),
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right,
            ZIndex = 9
        };
        GetMainView.MainPanel.Children.Add(dropDownMenu);
        GetDropDownMenu = dropDownMenu;
    }
}