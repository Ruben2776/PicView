using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.DragAndDrop;
using PicView.Avalonia.Views.UC.PopUps;
using PicView.Core.Config;
using BottomBar = PicView.Avalonia.Views.Components.BottomBar;

namespace PicView.Avalonia.Controllers;

/// <summary>
/// The toolbar button picker's behavior: it lists the buttons its window's bottom bar does not show, lets them be
/// dragged onto the bar, takes buttons dragged off the bar, and lets the bar's buttons be edited while it is open.
/// </summary>
public class ToolbarButtonPickerDialogController(ToolbarButtonPickerDialog view)
{
    private const double DragThreshold = 5;

    private IPointer? _pressedPointer;
    private Point _pressedPosition;
    private string? _pressedButtonId;

    /// <summary>
    /// The bottom bar of the window the picker is in, while it is attached.
    /// </summary>
    private BottomBar? _bottomBar;

    /// <summary>
    /// The invisible stand-in for the listed button that is dragged, while one is.
    /// </summary>
    private Control? _dragPlaceholder;

    /// <summary>
    /// The see-through copy of a dragged button, at the place it would be listed, while one is shown.
    /// </summary>
    private Control? _dropPreview;

    /// <summary>
    /// Whether <see cref="_dropPreview"/> took the place of <see cref="_dragPlaceholder"/>.
    /// </summary>
    private bool _dropPreviewReplacesPlaceholder;

    private WrapPanel ButtonPickerPanel => view.ButtonPickerPanel;

    public void Initialize()
    {
        ButtonPickerPanel.AddHandler(InputElement.PointerMovedEvent, OnPickerPointerMoved);
        ButtonPickerPanel.AddHandler(InputElement.PointerPressedEvent, OnPickerPointerPressed);
        ButtonPickerPanel.AddHandler(InputElement.PointerReleasedEvent, OnPickerPointerReleased);
        view.CloseButton.Click += OnCloseClick;
        view.ResetButton.Click += OnResetClick;
        view.FilterBox.TextChanged += OnFilterTextChanged;
        view.ClearButton.Click += OnClearFilterClick;
        view.ClearButton.IsVisible = false;
        view.AttachedToVisualTree += OnAttachedToVisualTree;
        view.DetachedFromVisualTree += OnDetachedFromVisualTree;
        view.Opened += OnOpened;
    }

    /// <summary>
    /// Points to the bar the buttons are dragged onto, once the picker has finished opening.
    /// </summary>
    private void OnOpened(object? sender, EventArgs e) =>
        _bottomBar?.Controller.Pulse();

    /// <summary>
    /// Lists every button the window's bottom bar does not show, and lets the bar's buttons be dragged while open.
    /// </summary>
    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        _bottomBar = (TopLevel.GetTopLevel(view) as MainWindow)?.SharedBottomBar;
        ListNotShownButtons();
        if (_bottomBar is null)
        {
            return;
        }

        _bottomBar.Controller.ToolbarButtonRemoved = AddListedButton;
        _bottomBar.Controller.IsEditingButtons = true;
    }

    /// <summary>
    /// Every way the picker closes takes it out of its panel, which ends editing the bar.
    /// </summary>
    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_bottomBar is not null)
        {
            _bottomBar.Controller.ToolbarButtonRemoved = null;
            _bottomBar.Controller.IsEditingButtons = false;
        }

        _bottomBar = null;
    }

    /// <summary>
    /// Lists every button the bottom bar does not show, and nothing else.
    /// </summary>
    private void ListNotShownButtons()
    {
        ButtonPickerPanel.Children.Clear();
        var shown = _bottomBar?.Controller.ShownButtonIds ?? [];
        foreach (var id in ToolbarButtonIds.NotShown(shown))
        {
            AddListedButton(id);
        }
    }

    /// <summary>
    /// Puts the bottom bar back to its default buttons and order, and lists the buttons that leaves out.
    /// </summary>
    internal void ResetToDefault()
    {
        _bottomBar?.Controller.ResetToolbarLayout();
        ListNotShownButtons();
    }

    private void OnResetClick(object? sender, RoutedEventArgs e) =>
        ResetToDefault();

    private void OnCloseClick(object? sender, RoutedEventArgs e) =>
        _ = view.AnimatedClosing();

    /// <summary>
    /// The text the listed buttons' labels are filtered by; empty shows them all.
    /// </summary>
    private string Filter =>
        view.FilterBox.Text ?? string.Empty;

    /// <summary>
    /// Empties the filter box, which shows every listed button again.
    /// </summary>
    private void OnClearFilterClick(object? sender, RoutedEventArgs e) =>
        view.FilterBox.Text = string.Empty;

    private void OnFilterTextChanged(object? sender, TextChangedEventArgs e)
    {
        view.ClearButton.IsVisible = Filter.Length > 0;
        ApplyFilter();
    }

    /// <summary>
    /// Shows only the listed buttons whose label contains <see cref="Filter"/>, ignoring case, first in the list. The
    /// others turn into invisible placeholders after them, so the list keeps its size. An empty filter shows every
    /// button in <see cref="ToolbarButtonIds.All"/> order again.
    /// </summary>
    private void ApplyFilter()
    {
        var filter = Filter;
        var onlyListedButtons = true;
        foreach (var child in ButtonPickerPanel.Children)
        {
            if (GetItemId(child) is not null)
            {
                SetFilteredOut(child, !MatchesFilter(GetItemLabel(child), filter));
            }
            else
            {
                onlyListedButtons = false;
            }
        }

        // A dragged button's placeholder or a drop preview holds a place that sorting would lose
        if (onlyListedButtons)
        {
            SortListedButtons(filter);
        }
    }

    /// <summary>
    /// Puts the listed buttons in <see cref="SortKey(string, string, string)"/> order, moving as few as it can.
    /// </summary>
    private void SortListedButtons(string filter)
    {
        var children = ButtonPickerPanel.Children;
        for (var i = 1; i < children.Count; i++)
        {
            var key = SortKey(children[i], filter);
            var target = i;
            while (target > 0 && SortKey(children[target - 1], filter) > key)
            {
                target--;
            }

            if (target != i)
            {
                children.Move(i, target);
            }
        }
    }

    /// <summary>
    /// Where the button <paramref name="id"/> goes in the list: the buttons <paramref name="filter"/> matches first,
    /// then the filtered-out ones, each in <see cref="ToolbarButtonIds.All"/> order.
    /// </summary>
    private static int SortKey(string id, string label, string filter) =>
        (MatchesFilter(label, filter) ? 0 : ToolbarButtonIds.All.Length) + Array.IndexOf(ToolbarButtonIds.All, id);

    private static int SortKey(Control item, string filter) =>
        SortKey(GetItemId(item)!, GetItemLabel(item), filter);

    /// <summary>
    /// Makes a listed button an invisible placeholder of its own size, like a dragged button's, or shows it again.
    /// </summary>
    private static void SetFilteredOut(Control item, bool filteredOut)
    {
        item.Opacity = filteredOut ? 0 : 1;
        item.IsHitTestVisible = !filteredOut;
    }

    private static bool MatchesFilter(string label, string filter) =>
        filter.Length == 0 || label.Contains(filter, StringComparison.CurrentCultureIgnoreCase);

    private static string GetItemLabel(Control item) =>
        item is StackPanel { Children: [_, TextBlock { Text: { } label }, ..] } ? label : string.Empty;

    // Only used in unit tests
#if DEBUG
    /// <summary>
    /// The ids of the listed buttons the filter shows, in order.
    /// </summary>
    internal string[] VisibleButtonIds
    {
        get
        {
            var children = ButtonPickerPanel.Children;
            var count = 0;
            foreach (var child in children)
            {
                if (child.IsHitTestVisible && GetItemId(child) is not null)
                {
                    count++;
                }
            }

            var ids = new string[count];
            var index = 0;
            foreach (var child in children)
            {
                if (child.IsHitTestVisible && GetItemId(child) is { } id)
                {
                    ids[index++] = id;
                }
            }

            return ids;
        }
    }
    
    /// <summary>
    /// The ids of the listed buttons, in order. A dragged button's placeholder is not one.
    /// </summary>
    internal string[] ListedButtonIds
    {
        get
        {
            var children = ButtonPickerPanel.Children;
            var count = 0;
            foreach (var child in children)
            {
                if (GetItemId(child) is not null)
                {
                    count++;
                }
            }

            var ids = new string[count];
            var index = 0;
            foreach (var child in children)
            {
                if (GetItemId(child) is { } id)
                {
                    ids[index++] = id;
                }
            }

            return ids;
        }
    }
    
    /// <summary>
    /// Takes the button <paramref name="id"/> off the list, when it is listed.
    /// </summary>
    internal void RemoveListedButton(string id)
    {
        var children = ButtonPickerPanel.Children;
        for (var i = 0; i < children.Count; i++)
        {
            if (!string.Equals(GetItemId(children[i]), id, StringComparison.Ordinal))
            {
                continue;
            }

            children.RemoveAt(i);
            return;
        }
    }
#endif
    
    /// <summary>
    /// Lists the button <paramref name="id"/> at its place in <see cref="ToolbarButtonIds.All"/> order, among the
    /// buttons the filter shows or after them when it filters it out.
    /// Nothing happens when it is already listed or has no toolbar button.
    /// </summary>
    public void AddListedButton(string id)
    {
        if (ListIndex(id) is not (var index and >= 0) || CreateItem(id) is not { } item)
        {
            return;
        }

        SetFilteredOut(item, !MatchesFilter(GetItemLabel(item), Filter));
        ButtonPickerPanel.Children.Insert(index, item);
    }
    

    /// <summary>
    /// The index in the list the button <paramref name="id"/> goes at, in <see cref="SortKey(string, string, string)"/>
    /// order.
    /// </summary>
    /// <returns>-1 when it is already listed.</returns>
    private int ListIndex(string id)
    {
        var filter = Filter;
        var key = SortKey(id, ToolbarButtonDragDrop.GetLabel(id).Label, filter);
        var children = ButtonPickerPanel.Children;
        var index = children.Count;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            var other = GetItemId(child);
            if (string.Equals(other, id, StringComparison.Ordinal))
            {
                return -1;
            }

            if (index == children.Count && other is not null && SortKey(child, filter) > key)
            {
                index = i;
            }
        }

        return index;
    }

    /// <summary>
    /// A list item of the button <paramref name="id"/> over its label, or null when it has no toolbar button.
    /// </summary>
    private static StackPanel? CreateItem(string id)
    {
        if (ToolbarButtonDragDrop.CreateButton(id) is not { } button)
        {
            return null;
        }

        button.IsHitTestVisible = false;
        var (label, toolTip) = ToolbarButtonDragDrop.GetLabel(id);
        var text = new TextBlock
        {
            Text = label,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        if (toolTip is not null)
        {
            ToolTip.SetTip(text, toolTip);
        }

        return new StackPanel
        {
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Spacing = 10,
            Children = { button, text }
        };
    }

    /// <summary>
    /// Shows a see-through copy of the button <paramref name="id"/> where it would be listed: in place of the
    /// invisible stand-in when it is a listed button being dragged, else at its <see cref="ToolbarButtonIds.All"/>
    /// order place.
    /// </summary>
    internal void ShowDropPreview(string id)
    {
        HideDropPreview();
        var children = ButtonPickerPanel.Children;
        var placeholderIndex = _dragPlaceholder is null ? -1 : children.IndexOf(_dragPlaceholder);
        var index = placeholderIndex >= 0 ? placeholderIndex : ListIndex(id);
        if (index < 0 || CreateItem(id) is not { } item)
        {
            return;
        }

        // Not a StackPanel itself, so it is never taken for a listed button
        var preview = new Border { Child = item, Opacity = 0.5, IsHitTestVisible = false };
        if (placeholderIndex >= 0)
        {
            children[placeholderIndex] = preview;
            _dropPreviewReplacesPlaceholder = true;
        }
        else
        {
            children.Insert(index, preview);
        }

        _dropPreview = preview;
    }

    /// <summary>
    /// Takes away the drop preview, putting back the invisible stand-in it replaced.
    /// </summary>
    internal void HideDropPreview()
    {
        if (_dropPreview is not null)
        {
            var children = ButtonPickerPanel.Children;
            var index = children.IndexOf(_dropPreview);
            switch (index)
            {
                case >= 0 when _dropPreviewReplacesPlaceholder && _dragPlaceholder is not null:
                    children[index] = _dragPlaceholder;
                    break;
                case >= 0:
                    children.RemoveAt(index);
                    break;
            }
        }

        _dropPreview = null;
        _dropPreviewReplacesPlaceholder = false;
    }

    /// <summary>
    /// Whether a bar button dropped on <paramref name="target"/> goes into the picker: only inside the dialog box,
    /// not on the dimmed overlay around it.
    /// </summary>
    internal bool IsDropTarget(Visual target) =>
        view.Content is Visual box && (ReferenceEquals(box, target) || box.IsVisualAncestorOf(target));

    private static string? GetItemId(Control item) =>
        item is StackPanel { Children: [Button button, ..] } ? ToolbarButtonDragDrop.GetId(button) : null;

    private void OnPickerPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not WrapPanel panel || !e.GetCurrentPoint(panel).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var id = GetButtonId(e.Source);
        if (id is null)
        {
            return;
        }

        _pressedPointer = e.Pointer;
        _pressedPosition = e.GetPosition(panel);
        _pressedButtonId = id;
        e.Pointer.Capture(panel);
    }

    private void OnPickerPointerMoved(object? sender, PointerEventArgs e)
    {
        if (sender is not WrapPanel panel || e.Pointer != _pressedPointer ||
            _pressedButtonId is not { } id)
        {
            return;
        }

        if (!e.GetCurrentPoint(panel).Properties.IsLeftButtonPressed)
        {
            ClearPressedPointer(e.Pointer);
            return;
        }

        var position = e.GetPosition(panel);
        var deltaX = position.X - _pressedPosition.X;
        var deltaY = position.Y - _pressedPosition.Y;
        if (Math.Sqrt(deltaX * deltaX + deltaY * deltaY) < DragThreshold)
        {
            return;
        }

        ClearPressedPointer(e.Pointer);

        _ = DragListedButtonAsync(panel, e, id);
    }

    /// <summary>
    /// Drags the listed button <paramref name="id"/>: while dragged, an invisible placeholder of the same size holds
    /// its place in the list, and a see-through preview shows where it would land. The placeholder is removed when the
    /// bar takes the button, and otherwise swapped back for the button.
    /// </summary>
    private async Task DragListedButtonAsync(WrapPanel panel, PointerEventArgs e, string id)
    {
        var children = panel.Children;
        var item = FindListedItem(id);
        Control? placeholder = null;
        if (item is not null)
        {
            placeholder = CreatePlaceholder(item);
            children[children.IndexOf(item)] = placeholder;
            _dragPlaceholder = placeholder;
        }

        var preview = new ToolbarButtonDropPreview(id);
        bool added;
        try
        {
            var drop = await ToolbarButtonDragDrop.DragWithGhostAsync(panel, e, id, preview.Update)
                .ConfigureAwait(true);
            added = drop is { Target: Visual target } &&
                    target.FindAncestorOfType<BottomBar>(includeSelf: true) is { } bottomBar &&
                    bottomBar.Controller.TryAddToolbarButton(id, drop.Value.Position);
        }
        finally
        {
            preview.Clear();
            _dragPlaceholder = null;
        }

        var placeholderIndex = placeholder is null ? -1 : children.IndexOf(placeholder);
        if (added)
        {
            if (placeholderIndex >= 0)
            {
                children.RemoveAt(placeholderIndex);
            }
        }
        else if (placeholderIndex >= 0 && FindListedItem(id) is null)
        {
            children[placeholderIndex] = item!;
        }
        else
        {
            if (placeholderIndex >= 0)
            {
                children.RemoveAt(placeholderIndex);
            }

            AddListedButton(id);
        }
    }

    /// <summary>
    /// An invisible stand-in with blank text, the size of <paramref name="item"/>.
    /// </summary>
    private static TextBlock CreatePlaceholder(Control item) =>
        new()
        {
            Text = string.Empty,
            Width = item.Bounds.Width,
            Height = item.Bounds.Height,
            Opacity = 0,
            IsHitTestVisible = false
        };

    private Control? FindListedItem(string id)
    {
        foreach (var child in ButtonPickerPanel.Children)
        {
            if (string.Equals(GetItemId(child), id, StringComparison.Ordinal))
            {
                return child;
            }
        }

        return null;
    }

    private void OnPickerPointerReleased(object? sender, PointerReleasedEventArgs e) =>
        ClearPressedPointer(e.Pointer);

    private string? GetButtonId(object? source)
    {
        for (var visual = source as Visual;
             visual is not null && !ReferenceEquals(visual, ButtonPickerPanel);
             visual = visual.GetVisualParent())
        {
            if (visual is StackPanel item && ReferenceEquals(item.GetVisualParent(), ButtonPickerPanel))
            {
                return GetItemId(item);
            }
        }

        return null;
    }

    private void ClearPressedPointer(IPointer pointer)
    {
        if (_pressedPointer != pointer)
        {
            return;
        }

        _pressedPointer = null;
        _pressedButtonId = null;
    }
}
