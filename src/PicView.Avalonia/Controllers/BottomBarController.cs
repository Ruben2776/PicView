using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using PicView.Avalonia.Animations;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.DragAndDrop;
using PicView.Avalonia.Views.UC.Buttons;
using PicView.Avalonia.Views.UC.PopUps;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.Config;
using PicView.Core.Localization;
using PicView.Core.ViewModels;
using BottomBar = PicView.Avalonia.Views.Components.BottomBar;

namespace PicView.Avalonia.Controllers;

/// <summary>
/// The bottom bar's behavior: its toolbar buttons laid out from <see cref="UIProperties.ToolbarButtons"/>, dragging
/// them to a new place or into the toolbar button picker while editing, and moving the window from the bar.
/// </summary>
public class BottomBarController(BottomBar view) : IDisposable
{
    private const double DragThreshold = 5;

    /// <summary>
    /// The width <see cref="BottomBar.ButtonsPanel"/> keeps while editing, so an empty bar can still take a drop.
    /// </summary>
    private const double EditingMinWidth = 60;

    /// <summary>
    /// How much a divider shows while editing: enough to find and drag it, faded so it reads as space, not a button.
    /// </summary>
    private const double EditingDividerOpacity = 0.6;

    /// <summary>
    /// How long a button takes to slide to its new place when the buttons are reordered.
    /// </summary>
    private static readonly TimeSpan ReorderDuration = TimeSpan.FromMilliseconds(200);

    private readonly BorderPulse _pulse = new();

    private bool _isDisposed;
    private bool _isEditingButtons;
    private IPointer? _pressedPointer;
    private Point _pressedPosition;
    private string? _pressedButtonId;

    /// <summary>
    /// The see-through copy of a dragged button, at the place it would be dropped, while one is shown.
    /// </summary>
    private Border? _dropPreview;

    private string? _dropPreviewId;

    /// <summary>
    /// The shown button that is dragged, hidden while its preview stands in for it.
    /// </summary>
    private Button? _hiddenForDropPreview;

    /// <summary>
    /// Where each visible child of <see cref="BottomBar.ButtonsPanel"/> was drawn before a reorder, reused between
    /// reorders.
    /// </summary>
    private readonly Dictionary<Control, double> _reorderStartX = [];

    private readonly ObservableCollection<StyledMenuItem> _overflowItems = [];
    private MenuFlyout OverflowMenu => (MenuFlyout)view.OverflowButton.Flyout!;
    private ResponsiveToolbarPanel ButtonsPanel => view.ButtonsPanel;

    // The open picker restores removed buttons to its list, whether dragged off or removed from overflow.
    internal Action<string>? ToolbarButtonRemoved { get; set; }

    public void Initialize()
    {
        ApplyToolbarLayout();
        ButtonsPanel.OverflowButton = view.OverflowButton;
        // The presenter needs its item source before Opening runs.
        OverflowMenu.ItemsSource = _overflowItems;
        OverflowMenu.Opening += OnOverflowOpening;
        view.ResizeGrip.PropertyChanged += OnGripChanged;
        // On the bar, not the buttons panel: a disabled button is not hit tested, so its press comes from the bar.
        // Typed void handlers, since Avalonia calls an untyped Delegate through reflection on every event
        view.AddHandler(InputElement.PointerPressedEvent, OnButtonsPointerPressed, RoutingStrategies.Tunnel);
        view.AddHandler(InputElement.PointerMovedEvent, OnButtonsPointerMoved, RoutingStrategies.Bubble, true);
        view.AddHandler(InputElement.PointerReleasedEvent, OnButtonsPointerReleased, RoutingStrategies.Bubble, true);
        // A handled click does not run the button's command
        view.AddHandler(Button.ClickEvent, OnButtonClick, RoutingStrategies.Bubble);

        view.PointerPressed += OnPointerPressed;
        view.PointerExited += OnPointerExited;

        if (OperatingSystem.IsMacOS())
        {
            view.ResizeGrip.Margin = new Thickness(0, 0, 9, 8);
        }

        UpdateGripSpace();
    }

    /// <summary>
    /// The button last clicked whose <see cref="ToolbarButtonEntry.KeepsCursor"/> is set, for
    /// <see cref="ClickedButton.BottomBar"/>. It may since have been removed or moved to the overflow menu.
    /// </summary>
    internal Button? LastClickedButton { get; private set; }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e) => MoveWindow(e);

    private void OnPointerExited(object? sender, PointerEventArgs e)
    {
        if (TopLevel.GetTopLevel(view) is MainWindow mainWindow)
        {
            DragAndDropManager.RemoveDragDropView(mainWindow);
        }
    }

    /// <summary>
    /// Whether the bar's buttons can be dragged: to a new place on the bar, or off it into the toolbar button picker.
    /// The picker turns this on while it is open. While editing, the buttons panel keeps a minimum width.
    /// </summary>
    public bool IsEditingButtons
    {
        get => _isEditingButtons;
        set
        {
            OverflowMenu.Hide();
            _isEditingButtons = value;
            ButtonsPanel.MinWidth = value ? EditingMinWidth : 0;
            _pressedPointer = null;
            _pressedButtonId = null;
            foreach (var child in ButtonsPanel.Children)
            {
                if (child is DividerToolbarButton divider)
                {
                    ShowDivider(divider);
                }
            }
        }
    }

    /// <summary>
    /// The ids of the buttons shown in <see cref="BottomBar.ButtonsPanel"/>, in order.
    /// </summary>
    internal string[] ShownButtonIds
    {
        get
        {
            var children = ButtonsPanel.Children;
            var ids = new string[children.Count];
            var count = 0;
            foreach (var child in children)
            {
                if (ToolbarButtonFactory.GetId(child) is { } id)
                {
                    ids[count++] = id;
                }
            }

            return count == ids.Length ? ids : ids.AsSpan(0, count).ToArray();
        }
    }

    private void OnButtonsPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!_isEditingButtons)
        {
            return;
        }
        if (!e.GetCurrentPoint(ButtonsPanel).Properties.IsLeftButtonPressed ||
            ButtonIdAt(e.GetPosition(ButtonsPanel)) is not { } button)
        {
            return;
        }

        _pressedPointer = e.Pointer;
        _pressedPosition = e.GetPosition(ButtonsPanel);
        _pressedButtonId = ToolbarButtonFactory.GetId(button);
    }

    /// <summary>
    /// Keeps the buttons from running their commands while they are being edited, whether clicked, pressed with the
    /// keyboard or repeated. Otherwise remembers a button that keeps the cursor, before its command runs.
    /// </summary>
    private void OnButtonClick(object? sender, RoutedEventArgs e)
    {
        if (_isEditingButtons)
        {
            if (!ReferenceEquals(e.Source, view.OverflowButton))
            {
                e.Handled = true;
            }

            return;
        }

        if (e.Source is Button button && ToolbarButtonFactory.EntryOf(button) is { KeepsCursor: true } &&
            view.DataContext is MainWindowViewModel vm)
        {
            LastClickedButton = button;
            vm.ClickedButton = ClickedButton.BottomBar;
        }
    }

    private void OnButtonsPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isEditingButtons || e.Pointer != _pressedPointer || _pressedButtonId is not { } id)
        {
            return;
        }

        if (!e.GetCurrentPoint(ButtonsPanel).Properties.IsLeftButtonPressed)
        {
            ClearPressedPointer(e.Pointer);
            return;
        }

        var position = e.GetPosition(ButtonsPanel);
        var deltaX = position.X - _pressedPosition.X;
        var deltaY = position.Y - _pressedPosition.Y;
        if (Math.Sqrt(deltaX * deltaX + deltaY * deltaY) < DragThreshold)
        {
            return;
        }

        ClearPressedPointer(e.Pointer);
        _ = DragButtonAsync(e, id);
    }

    /// <summary>
    /// Drags the shown button <paramref name="id"/>: dropped in the toolbar button picker's box it leaves the bar,
    /// dropped on the bar it moves there, and dropped anywhere else nothing changes.
    /// </summary>
    private async Task DragButtonAsync(PointerEventArgs e, string id)
    {
        var preview = new ToolbarButtonDropPreview(id);
        try
        {
            // Capturing the pointer for the drag takes it from the button, which then does not click
            var drop = await ToolbarButtonDragDrop.DragWithGhostAsync(ButtonsPanel, e, id, preview.Update)
                .ConfigureAwait(true);
            if (drop is not { Target: Visual target })
            {
                return;
            }

            if (target.FindAncestorOfType<ToolbarButtonPickerDialog>(includeSelf: true) is { } picker &&
                picker.Controller.IsDropTarget(target))
            {
                HideDropPreview();
                RemoveToolbarButton(id);
            }
            else if (ReferenceEquals(target.FindAncestorOfType<BottomBar>(includeSelf: true), view))
            {
                TryMoveToolbarButton(id, drop.Value.Position);
            }
        }
        finally
        {
            preview.Clear();
        }
    }

    private void OnButtonsPointerReleased(object? sender, PointerReleasedEventArgs e) => ClearPressedPointer(e.Pointer);

    private void ClearPressedPointer(IPointer pointer)
    {
        if (_pressedPointer != pointer)
        {
            return;
        }

        _pressedPointer = null;
        _pressedButtonId = null;
    }

    /// <summary>
    /// The visible button in <see cref="BottomBar.ButtonsPanel"/> at <paramref name="panelPosition"/>, enabled or not.
    /// </summary>
    private Button? ButtonIdAt(Point panelPosition)
    {
        foreach (var child in ButtonsPanel.Children.OfType<Button>())
        {
            if (child.IsVisible && child.Bounds.Contains(panelPosition))
            {
                return child;
            }
        }

        return null;
    }

    private void MoveWindow(PointerPressedEventArgs e)
    {
        // While editing, a press on a button may start a drag of that button
        if (_isEditingButtons && ButtonIdAt(e.GetPosition(ButtonsPanel)) is not null)
        {
            return;
        }

        // No top level: the bar is not in a window
        var topLevel = TopLevel.GetTopLevel(view);
        if (topLevel is null || e.GetCurrentPoint(view).Properties.IsRightButtonPressed ||
            view.DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.TopTitlebarViewModel.CloseDropDownMenu();

        if (topLevel is MainWindow mainWindow)
        {
            WindowFunctions.WindowDragAndDoubleClickBehavior(mainWindow, e);
        }
    }

    /// <summary>
    /// Fills <see cref="BottomBar.ButtonsPanel"/> with the buttons of <see cref="UIProperties.ToolbarButtons"/>, in
    /// order, or with <see cref="ToolbarButtonIds.Default"/> when it is null. Ids that are not known are skipped.
    /// </summary>
    private void ApplyToolbarLayout()
    {
        var children = ButtonsPanel.Children;
        children.Clear();
        foreach (var id in Settings.UIProperties.ToolbarButtons ?? ToolbarButtonIds.Default)
        {
            if (CreateToolbarButton(id) is { } button)
            {
                children.Add(button);
            }
        }

        UpdateButtonBorders();
    }

    /// <summary>
    /// Shows <see cref="ToolbarButtonIds.Default"/> in its order, and saves it as the layout.
    /// </summary>
    public void ResetToolbarLayout()
    {
        StoreToolbarLayout(null);
        ApplyToolbarLayout();
    }

    /// <summary>
    /// Gives every button in <see cref="BottomBar.ButtonsPanel"/> a 1px border on the left, and the last one, or one
    /// before a divider, also on the right, so each button is separated by 1px. A divider has no border.
    /// </summary>
    private void UpdateButtonBorders()
    {
        OverflowMenu.Hide();
        var children = ButtonsPanel.Children;
        var last = children.Count - 1;
        for (var i = 0; i <= last; i++)
        {
            if (children[i] is DividerToolbarButton divider)
            {
                divider.BorderThickness = default;
            }
            else if (children[i] is Button button)
            {
                var closesGroup = i == last || children[i + 1] is DividerToolbarButton;
                button.BorderThickness = closesGroup ? new Thickness(1, 0, 1, 0) : new Thickness(1, 0, 0, 0);
            }
        }
    }

    /// <summary>
    /// Saves the ids of <see cref="BottomBar.ButtonsPanel"/>'s buttons, in order, to
    /// <see cref="UIProperties.ToolbarButtons"/>; the default layout is saved as null.
    /// </summary>
    private void SaveToolbarLayout()
    {
        var children = ButtonsPanel.Children;
        var ids = new string[children.Count];
        var count = 0;
        foreach (var child in children)
        {
            if (ToolbarButtonFactory.GetId(child) is { } id)
            {
                ids[count++] = id;
            }
        }

        var layout = ids.AsSpan(0, count);
        StoreToolbarLayout(ToolbarButtonIds.IsDefault(layout) ? null : layout.ToArray());
    }

    /// <summary>
    /// Writes <paramref name="layout"/> to <see cref="UIProperties.ToolbarButtons"/> and asks for a save of the App
    /// Settings, unless it is the layout they already hold. A bar with no view model only writes.
    /// </summary>
    private void StoreToolbarLayout(string[]? layout)
    {
        var stored = Settings.UIProperties.ToolbarButtons;
        if (stored is null ? layout is null : layout is not null && stored.AsSpan().SequenceEqual(layout))
        {
            return;
        }

        Settings.UIProperties.ToolbarButtons = layout;
        if (view.DataContext is MainWindowViewModel vm)
        {
            vm.Core.SettingsSave.Soon();
        }
    }

    /// <summary>
    /// The first button in <see cref="BottomBar.ButtonsPanel"/> saved as <paramref name="id"/>, or null when the layout
    /// has none.
    /// </summary>
    internal Button? FindButton(string id)
    {
        var children = ButtonsPanel.Children;
        for (var i = 0; i < children.Count; i++)
        {
            if (children[i] is Button button && string.Equals(ToolbarButtonFactory.GetId(button), id, StringComparison.Ordinal))
            {
                return button;
            }
        }

        return null;
    }

    /// <summary>
    /// Adds the toolbar button <paramref name="id"/> to <see cref="BottomBar.ButtonsPanel"/> where it was dropped:
    /// before the first shown button whose middle is right of the drop point, else at the end. The new layout is saved.
    /// </summary>
    /// <param name="topLevelPosition">The drop point, relative to the top level.</param>
    /// <returns>False when the point is outside the panel or the id has no toolbar button.</returns>
    public bool TryAddToolbarButton(string id, Point topLevelPosition)
    {
        if (TakeDropPreview(id) is var previewIndex and >= 0)
        {
            if (CreateToolbarButton(id) is not { } added)
            {
                return false;
            }

            ButtonsPanel.Children.Insert(previewIndex, added);
            UpdateButtonBorders();
            SaveToolbarLayout();
            return true;
        }

        if (TopLevel.GetTopLevel(view) is not { } topLevel ||
            topLevel.TranslatePoint(topLevelPosition, ButtonsPanel) is not { } position ||
            !new Rect(ButtonsPanel.Bounds.Size).Contains(position) ||
            CreateToolbarButton(id) is not { } button)
        {
            return false;
        }

        ButtonsPanel.Children.Insert(DropIndex(position, null), button);
        UpdateButtonBorders();
        SaveToolbarLayout();
        return true;
    }

    /// <summary>
    /// Moves the shown toolbar button <paramref name="id"/> to where it was dropped, by the same rule as
    /// <see cref="TryAddToolbarButton"/>. The new layout is saved.
    /// </summary>
    /// <param name="topLevelPosition">The drop point, relative to the top level.</param>
    /// <returns>False when the point is outside the panel or the button is not shown.</returns>
    public bool TryMoveToolbarButton(string id, Point topLevelPosition)
    {
        if (TakeDropPreview(id) is var previewIndex and >= 0)
        {
            if (FindButton(id) is not { } moved)
            {
                return false;
            }

            var buttons = ButtonsPanel.Children;
            var movedIndex = buttons.IndexOf(moved);
            buttons.RemoveAt(movedIndex);
            buttons.Insert(movedIndex < previewIndex ? previewIndex - 1 : previewIndex, moved);
            UpdateButtonBorders();
            SaveToolbarLayout();
            return true;
        }

        if (TopLevel.GetTopLevel(view) is not { } topLevel ||
            topLevel.TranslatePoint(topLevelPosition, ButtonsPanel) is not { } position ||
            !new Rect(ButtonsPanel.Bounds.Size).Contains(position) ||
            FindButton(id) is not { } button)
        {
            return false;
        }

        var children = ButtonsPanel.Children;
        var index = DropIndex(position, button);
        // The index counts the button itself when it is before the drop point
        if (children.IndexOf(button) < index)
        {
            index--;
        }

        children.Remove(button);
        children.Insert(index, button);
        UpdateButtonBorders();
        SaveToolbarLayout();
        return true;
    }

    /// <summary>
    /// Removes the first shown toolbar button <paramref name="id"/>. The new layout is saved.
    /// </summary>
    /// <returns>False when the button is not shown.</returns>
    public bool RemoveToolbarButton(string id)
    {
        if (FindButton(id) is not { } button)
        {
            return false;
        }

        ButtonsPanel.Children.Remove(button);
        UpdateButtonBorders();
        SaveToolbarLayout();
        ToolbarButtonRemoved?.Invoke(id);
        return true;
    }

    /// <summary>
    /// Shows a see-through copy of the toolbar button <paramref name="id"/> where it would be dropped at
    /// <paramref name="topLevelPosition"/>, by the same rule as <see cref="TryAddToolbarButton"/>, pushing the other
    /// buttons aside. A shown button <paramref name="id"/> is hidden meanwhile. Nothing is saved.
    /// </summary>
    /// <param name="topLevelPosition">The pointer, relative to the top level.</param>
    internal void ShowDropPreview(string id, Point topLevelPosition)
    {
        if (TopLevel.GetTopLevel(view) is not { } topLevel ||
            topLevel.TranslatePoint(topLevelPosition, ButtonsPanel) is not { } position)
        {
            return;
        }

        if (!string.Equals(_dropPreviewId, id, StringComparison.Ordinal))
        {
            HideDropPreview();
        }

        if (_dropPreview is null)
        {
            if (CreateToolbarButton(id) is not { } button)
            {
                return;
            }

            button.IsHitTestVisible = false;
            button.BorderThickness = new Thickness(1, 0, 1, 0);
            // Not a Button itself, so it is never taken for a shown button
            _dropPreview = new Border { Child = button, Opacity = 0.5, IsHitTestVisible = false };
            _dropPreviewId = id;
            if (FindButton(id) is { } shown)
            {
                shown.IsVisible = false;
                _hiddenForDropPreview = shown;
            }
        }

        var children = ButtonsPanel.Children;
        var index = DropIndex(position, _dropPreview);
        var current = children.IndexOf(_dropPreview);
        // The index counts the preview itself when it is before the pointer
        if (current >= 0 && current < index)
        {
            index--;
        }

        if (current == index)
        {
            return;
        }

        CaptureButtonPositions();
        if (current >= 0)
        {
            children.RemoveAt(current);
        }

        children.Insert(index, _dropPreview);
        AnimateToNewPositions();
    }

    /// <summary>
    /// Takes away the drop preview, and shows the button it stood in for again.
    /// </summary>
    /// <param name="animate">Whether the other buttons slide together to close the gap, rather than jump.</param>
    internal void HideDropPreview(bool animate = false)
    {
        animate &= _dropPreview is not null;
        if (animate)
        {
            CaptureButtonPositions();
        }

        if (_dropPreview is not null)
        {
            ButtonsPanel.Children.Remove(_dropPreview);
        }

        _dropPreview = null;
        _dropPreviewId = null;
        _hiddenForDropPreview?.IsVisible = true;
        _hiddenForDropPreview = null;

        if (animate)
        {
            AnimateToNewPositions();
        }
    }

    /// <summary>
    /// Records where each visible child of <see cref="BottomBar.ButtonsPanel"/> is drawn, mid-slide included, for
    /// <see cref="AnimateToNewPositions"/>. Call it before changing the children.
    /// </summary>
    private void CaptureButtonPositions()
    {
        _reorderStartX.Clear();
        var panelX = ButtonsPanel.Bounds.X;
        foreach (var child in ButtonsPanel.Children)
        {
            if (child.IsVisible)
            {
                var offset = child.RenderTransform is TranslateTransform slide ? slide.X : 0;
                _reorderStartX[child] = panelX + child.Bounds.X + offset;
            }
        }
    }

    /// <summary>
    /// Lays out <see cref="BottomBar.ButtonsPanel"/>, then moves every child recorded by
    /// <see cref="CaptureButtonPositions"/> back to where it was drawn and slides it, easing out, to its new place.
    /// Children added since jump there.
    /// </summary>
    private void AnimateToNewPositions()
    {
        ButtonsPanel.UpdateLayout();
        var panelX = ButtonsPanel.Bounds.X;
        foreach (var child in ButtonsPanel.Children)
        {
            if (!child.IsVisible || !_reorderStartX.TryGetValue(child, out var startX))
            {
                continue;
            }

            var delta = startX - (panelX + child.Bounds.X);
            if (Math.Abs(delta) < 0.5)
            {
                continue;
            }

            var slide = GetSlideTransform(child);
            // Without its transition, so it jumps back to where it was drawn before sliding to its new place
            var transitions = slide.Transitions;
            slide.Transitions = null;
            slide.X = delta;
            slide.Transitions = transitions;
            slide.X = 0;
        }

        _reorderStartX.Clear();
    }

    /// <summary>
    /// The transform that slides <paramref name="child"/> sideways, easing out over <see cref="ReorderDuration"/>,
    /// made the first time it is needed.
    /// </summary>
    private static TranslateTransform GetSlideTransform(Control child)
    {
        if (child.RenderTransform is TranslateTransform existing)
        {
            return existing;
        }

        var slide = new TranslateTransform
        {
            Transitions =
            [
                new DoubleTransition
                {
                    Property = TranslateTransform.XProperty,
                    Duration = ReorderDuration,
                    Easing = new CubicEaseOut()
                }
            ]
        };
        child.RenderTransform = slide;
        return slide;
    }

    /// <summary>
    /// Takes away the drop preview of <paramref name="id"/>, like <see cref="HideDropPreview"/>.
    /// </summary>
    /// <returns>
    /// The index it was at in <see cref="BottomBar.ButtonsPanel"/>, or -1 when no preview of the id was shown.
    /// </returns>
    private int TakeDropPreview(string id)
    {
        var index = _dropPreview is not null && string.Equals(_dropPreviewId, id, StringComparison.Ordinal)
            ? ButtonsPanel.Children.IndexOf(_dropPreview)
            : -1;
        HideDropPreview();
        return index;
    }

    /// <summary>
    /// The index in <see cref="BottomBar.ButtonsPanel"/> before the first visible button, other than
    /// <paramref name="skip"/>, whose middle is right of <paramref name="panelPosition"/>; else the end.
    /// </summary>
    private int DropIndex(Point panelPosition, Control? skip)
    {
        var children = ButtonsPanel.Children;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (!ReferenceEquals(child, skip) && child.IsVisible && panelPosition.X < child.Bounds.Center.X)
            {
                return i;
            }
        }

        return children.Count;
    }

    /// <summary>
    /// Draws the eye to the bar, as the toolbar button picker does once it has opened.
    /// </summary>
    public void Pulse() =>
        _pulse.Pulse(view.MainBottomBorder);

    private Button? CreateToolbarButton(string id)
    {
        var button = ToolbarButtonFactory.Create(id);
        if (button is not null)
        {
            ResponsiveToolbarPanel.PrepareButton(button);
        }

        if (button is DividerToolbarButton divider)
        {
            ShowDivider(divider);
        }

        return button;
    }

    /// <summary>
    /// Draws <paramref name="divider"/> only while editing, so it can be found and dragged; otherwise it is empty bar.
    /// </summary>
    private void ShowDivider(DividerToolbarButton divider) =>
        divider.Opacity = _isEditingButtons ? EditingDividerOpacity : 0;

    private void OnGripChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.IsVisibleProperty || e.Property == Layoutable.MarginProperty)
        {
            UpdateGripSpace();
        }
    }

    private void UpdateGripSpace()
    {
        var grip = view.ResizeGrip;
        var space = grip.IsVisible ? grip.Width + grip.Margin.Right + 5 : 0;
        view.ToolbarHost.Margin = new Thickness(0, 0, space, 0);
    }

    private void OnOverflowOpening(object? sender, EventArgs e)
    {
        _overflowItems.Clear();
        foreach (var child in ButtonsPanel.Children)
        {
            if (child is not Button button || !ButtonsPanel.IsOverflowed(button) ||
                ToolbarButtonFactory.EntryOf(button) is not { } entry)
            {
                continue;
            }

            var id = entry.Id;
            var label = entry.Label(TranslationManager.Translation);
            var item = new StyledMenuItem { Header = string.IsNullOrEmpty(label) ? id : label };
            if (_isEditingButtons)
            {
                item.Header = $"{TranslationManager.Translation.Remove} {item.Header}";
                item.Click += (_, _) => RemoveToolbarButton(id);
            }
            else if (id is ToolbarButtonIds.Zoom)
            {
                var editor = ToolbarButtonFactory.Create(id)!;
                editor.DataContext = view.DataContext;
                item.Header = editor;
                item.StaysOpenOnClick = true;
            }
            else
            {
                item.Command = button.Command;
                item.CommandParameter = button.CommandParameter;
                item.IsEnabled = button.IsEnabled;
            }

            _overflowItems.Add(item);
        }
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }
        _isDisposed = true;

        OverflowMenu.Opening -= OnOverflowOpening;
        view.ResizeGrip.PropertyChanged -= OnGripChanged;
        _pulse.Dispose();
        view.PointerPressed -= OnPointerPressed;
        view.PointerExited -= OnPointerExited;
        view.RemoveHandler(InputElement.PointerPressedEvent, OnButtonsPointerPressed);
        view.RemoveHandler(InputElement.PointerMovedEvent, OnButtonsPointerMoved);
        view.RemoveHandler(InputElement.PointerReleasedEvent, OnButtonsPointerReleased);
        view.RemoveHandler(Button.ClickEvent, OnButtonClick);

        GC.SuppressFinalize(this);
    }
}
