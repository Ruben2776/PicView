using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.DragAndDrop;
using PicView.Core.Config;

namespace PicView.Avalonia.Views.UC.PopUps;

public partial class ToolbarButtonPickerDialog : AnimatedPopUp
{
    private const double DragThreshold = 5;

    private IPointer? _pressedPointer;
    private Point _pressedPosition;
    private string? _pressedButtonId;

    /// <summary>
    /// The bottom bar of the window the picker is in, while it is attached.
    /// </summary>
    private BottomBar? _bottomBar;

    public ToolbarButtonPickerDialog()
    {
        InitializeComponent();
        ButtonPickerPanel.AddHandler(PointerMovedEvent, OnPickerPointerMoved);
        ButtonPickerPanel.AddHandler(PointerPressedEvent, OnPickerPointerPressed);
        ButtonPickerPanel.AddHandler(PointerReleasedEvent, OnPickerPointerReleased);
    }
    
    /// <summary>
    /// The ids of the listed buttons, in order.
    /// </summary>
    internal string[] ListedButtonIds
    {
        get
        {
            var children = ButtonPickerPanel.Children;
            var ids = new string[children.Count];
            for (var i = 0; i < ids.Length; i++)
            {
                ids[i] = GetItemId(children[i])!;
            }

            return ids;
        }
    }

    /// <summary>
    /// Lists every button the window's bottom bar does not show, and lets the bar's buttons be dragged while open.
    /// </summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _bottomBar = (TopLevel.GetTopLevel(this) as MainWindow)?.SharedBottomBar;
        ListNotShownButtons();
        _bottomBar?.IsEditingButtons = true;
    }

    /// <summary>
    /// Lists every button the bottom bar does not show, and nothing else.
    /// </summary>
    private void ListNotShownButtons()
    {
        ButtonPickerPanel.Children.Clear();
        var shown = _bottomBar?.ShownButtonIds ?? [];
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
        _bottomBar?.ResetToolbarLayout();
        ListNotShownButtons();
    }

    private void OnResetClick(object? sender, RoutedEventArgs e) => ResetToDefault();

    /// <summary>
    /// Every way the picker closes takes it out of its panel, which ends editing the bar.
    /// </summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _bottomBar?.IsEditingButtons = false;
        _bottomBar = null;
    }

    /// <summary>
    /// Lists the button <paramref name="id"/> at its place in <see cref="ToolbarButtonIds.All"/> order.
    /// Nothing happens when it is already listed or has no toolbar button.
    /// </summary>
    public void AddListedButton(string id)
    {
        var allIndex = Array.IndexOf(ToolbarButtonIds.All, id);
        var children = ButtonPickerPanel.Children;
        var index = children.Count;
        for (var i = 0; i < children.Count; i++)
        {
            var other = GetItemId(children[i]);
            if (string.Equals(other, id, StringComparison.Ordinal))
            {
                return;
            }

            if (index == children.Count && Array.IndexOf(ToolbarButtonIds.All, other) > allIndex)
            {
                index = i;
            }
        }

        if (ToolbarButtonDragDrop.CreateButton(id) is not { } button)
        {
            return;
        }

        button.IsHitTestVisible = false;
        var (label, toolTip) = ToolbarButtonDragDrop.GetLabel(id);
        var text = new TextBlock { Text = label, HorizontalAlignment = HorizontalAlignment.Center };
        if (toolTip is not null)
        {
            ToolTip.SetTip(text, toolTip);
        }

        var item = new StackPanel
        {
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Spacing = 5,
            Children = { button, text }
        };
        children.Insert(index, item);
    }

    /// <summary>
    /// Takes the button <paramref name="id"/> off the list, when it is listed.
    /// </summary>
    internal void RemoveListedButton(string id)
    {
        var children = ButtonPickerPanel.Children;
        for (var i = 0; i < children.Count; i++)
        {
            if (string.Equals(GetItemId(children[i]), id, StringComparison.Ordinal))
            {
                children.RemoveAt(i);
                return;
            }
        }
    }

    /// <summary>
    /// Whether a bar button dropped on <paramref name="target"/> goes into the picker: only inside the dialog box,
    /// not on the dimmed overlay around it.
    /// </summary>
    internal bool IsDropTarget(Visual target) =>
        Content is Visual box && (ReferenceEquals(box, target) || box.IsVisualAncestorOf(target));

    private static string? GetItemId(Control item) =>
        item is StackPanel { Children: [IconButton button, ..] } ? ToolbarButtonDragDrop.GetId(button) : null;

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
    /// Drags the listed button <paramref name="id"/>: it leaves the list while dragged, and comes back unless the
    /// bar takes it.
    /// </summary>
    private async Task DragListedButtonAsync(WrapPanel panel, PointerEventArgs e, string id)
    {
        RemoveListedButton(id);
        var drop = await ToolbarButtonDragDrop.DragWithGhostAsync(panel, e, id).ConfigureAwait(true);
        if (drop is not { Target: Visual target } ||
            target.FindAncestorOfType<BottomBar>(includeSelf: true) is not { } bottomBar ||
            !bottomBar.TryAddToolbarButton(id, drop.Value.Position))
        {
            AddListedButton(id);
        }
    }

    private void OnPickerPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        ClearPressedPointer(e.Pointer);
    }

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

    private void CloseMenu(object? sender, RoutedEventArgs e)
    {
        _ = AnimatedClosing();
    }
}