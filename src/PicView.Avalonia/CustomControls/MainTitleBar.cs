using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.ViewModels;
using EditableTitlebar = PicView.Avalonia.Views.UC.Interactable.EditableTitlebar;

namespace PicView.Avalonia.CustomControls;

public class MainTitleBar : UserControl, ITitleBar
{
    public Button? SharedDropDownMenuButton { get; protected init; }
    public Button? SharedSearchButton { get; protected init; }
    public EditableTitlebar? SharedEditableTitlebar { get; protected init; }

    /// <summary>
    /// Whether this is the simple titlebar, which has no menu, search, new-tab or drop-down button, so
    /// <see cref="SharedDropDownMenuButton"/> and <see cref="SharedSearchButton"/> are null.
    /// </summary>
    public bool IsSimple { get; protected init; }
    protected MainTitleBar()
    {
        Loaded += OnLoaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        PointerPressed += OnPointerPressed;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if ( TopLevel.GetTopLevel(this) is not MainWindow mainWindow)
        {
            return;
        }
        WindowDragAndDoubleClickBehavior(mainWindow, e);
    }

    private void WindowDragAndDoubleClickBehavior(MainWindow mainWindow, PointerPressedEventArgs e)
    {
        if (VisualRoot is null || DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        // A window started with the simple titlebar has no drop-down menu
        if (vm.IsEditableTitlebarOpen.Value || mainWindow.UIHelper.GetDropDownMenu?.IsOpen == true)
        {
            return;
        }

        if (vm.TopTitlebarViewModel.IsMainMenuVisible.CurrentValue)
        {
            // Clicked in main menu, handle accordingly
            e.Handled = false;
            return;
        }

        WindowFunctions.WindowDragAndDoubleClickBehavior(mainWindow, e);
    }

    protected override void OnDetachedFromLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromLogicalTree(e);
        Loaded -= OnLoaded;
        PointerPressed -= OnPointerPressed;
    }
}