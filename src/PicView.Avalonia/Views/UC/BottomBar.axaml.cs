using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.DragAndDrop;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.Config;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Views.UC;

public partial class BottomBar : UserControl, IDisposable
{
    public BottomBar()
    {
        InitializeComponent();
        ApplyToolbarLayout();

        Loaded += OnLoaded;

        if (OperatingSystem.IsMacOS())
        {
            ResizeGrip.Margin = new Thickness(0, 0, 9, 8);
        }
    }

    internal IconButton? PreviousButton => FindButton(ToolbarButtonIds.Previous);
    internal IconButton? NextButton => FindButton(ToolbarButtonIds.Next);
    internal IconButton? RotateLeftButton => FindButton(ToolbarButtonIds.RotateLeft);
    internal IconButton? RotateRightButton => FindButton(ToolbarButtonIds.RotateRight);

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        PointerPressed += OnPointerPressed;
        PointerExited += OnPointerExited;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e) => MoveWindow(e);

    private void OnPointerExited(object? sender, PointerEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is MainWindow mainWindow)
        {
            DragAndDropManager.RemoveDragDropView(mainWindow);
        }
    }

    private void MoveWindow(PointerPressedEventArgs e)
    {
        if (VisualRoot is null || e.GetCurrentPoint(this).Properties.IsRightButtonPressed ||
            DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.TopTitlebarViewModel.CloseDropDownMenu();

        if (TopLevel.GetTopLevel(this) is MainWindow mainWindow)
        {
            WindowFunctions.WindowDragAndDoubleClickBehavior(mainWindow, e);
        }
    }

    /// <summary>
    /// Fills <see cref="ButtonsPanel"/> with the buttons of <see cref="UIProperties.ToolbarButtons"/>, in order, or
    /// with <see cref="ToolbarButtonIds.Default"/> when it is null. Ids that are not known are skipped.
    /// </summary>
    private void ApplyToolbarLayout()
    {
        var children = ButtonsPanel.Children;
        children.Clear();
        foreach (var id in Settings.UIProperties.ToolbarButtons ?? ToolbarButtonIds.Default)
        {
            if (ToolbarButtonDragDrop.CreateButton(id) is { } button)
            {
                children.Add(button);
            }
        }

        UpdateButtonBorders();
    }

    /// <summary>
    /// Gives every button in <see cref="ButtonsPanel"/> a 1px border on the left, and the last one also on the right,
    /// so each button is separated by 1px.
    /// </summary>
    private void UpdateButtonBorders()
    {
        var children = ButtonsPanel.Children;
        var last = children.Count - 1;
        for (var i = 0; i <= last; i++)
        {
            if (children[i] is IconButton button)
            {
                button.BorderThickness = i == last ? new Thickness(1, 0, 1, 0) : new Thickness(1, 0, 0, 0);
            }
        }
    }

    /// <summary>
    /// Saves the ids of <see cref="ButtonsPanel"/>'s buttons, in order, to <see cref="UIProperties.ToolbarButtons"/>;
    /// the default layout is saved as null.
    /// </summary>
    private void SaveToolbarLayout()
    {
        var children = ButtonsPanel.Children;
        var ids = new string[children.Count];
        var count = 0;
        foreach (var child in children)
        {
            if (ToolbarButtonDragDrop.GetId(child) is { } id)
            {
                ids[count++] = id;
            }
        }

        var layout = ids.AsSpan(0, count);
        Settings.UIProperties.ToolbarButtons = ToolbarButtonIds.IsDefault(layout) ? null : layout.ToArray();
    }

    /// <summary>
    /// The first button in <see cref="ButtonsPanel"/> saved as <paramref name="id"/>, or null when the layout has none.
    /// </summary>
    private IconButton? FindButton(string id)
    {
        var children = ButtonsPanel.Children;
        for (var i = 0; i < children.Count; i++)
        {
            if (children[i] is IconButton button && ToolbarButtonDragDrop.GetId(button) == id)
            {
                return button;
            }
        }

        return null;
    }

    /// <summary>
    /// Adds the toolbar button <paramref name="id"/> to <see cref="ButtonsPanel"/> where it was dropped:
    /// before the first shown button whose middle is right of the drop point, else at the end. The new layout is saved.
    /// </summary>
    /// <param name="topLevelPosition">The drop point, relative to the top level.</param>
    /// <returns>False when the point is outside the panel or the id has no toolbar button.</returns>
    public bool TryAddToolbarButton(string id, Point topLevelPosition)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel ||
            topLevel.TranslatePoint(topLevelPosition, ButtonsPanel) is not { } position ||
            !new Rect(ButtonsPanel.Bounds.Size).Contains(position) ||
            ToolbarButtonDragDrop.CreateButton(id) is not { } button)
        {
            return false;
        }

        var children = ButtonsPanel.Children;
        var index = children.Count;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (child.IsVisible && position.X < child.Bounds.Center.X)
            {
                index = i;
                break;
            }
        }

        children.Insert(index, button);
        UpdateButtonBorders();
        SaveToolbarLayout();
        return true;
    }

    public void ResponsiveNavigationBtnSize(double width)
    {
        // TODO: Size the toolbar buttons for the window width, now that the layout is customizable
    }

    public void Dispose()
    {
        Loaded -= OnLoaded;
        PointerPressed -= OnPointerPressed;
        PointerExited -= OnPointerExited;

        GC.SuppressFinalize(this);
    }
}
