using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.DragAndDrop;

namespace PicView.Avalonia.Views.UC.PopUps;

public partial class ToolbarButtonPickerDialog : AnimatedPopUp
{
    private const double DragThreshold = 5;

    private IPointer? _pressedPointer;
    private Point _pressedPosition;
    private string? _pressedButtonId;

    public ToolbarButtonPickerDialog()
    {
        InitializeComponent();
        ButtonPickerPanel.AddHandler(PointerMovedEvent, OnPickerPointerMoved);
        ButtonPickerPanel.AddHandler(PointerPressedEvent, OnPickerPointerPressed);
        ButtonPickerPanel.AddHandler(PointerReleasedEvent, OnPickerPointerReleased);
    }
    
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

    private async Task OnPickerPointerMoved(object? sender, PointerEventArgs e)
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

        var drop = await ToolbarButtonDragDrop.DragWithGhostAsync(panel, e, id).ConfigureAwait(true);
        if (drop is { Target: Visual target } && target.FindAncestorOfType<BottomBar>(includeSelf: true) is { } bottomBar)
        {
            bottomBar.TryAddToolbarButton(id, drop.Value.Position);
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
                return ToolbarButtonDragDrop.GetId(item.Children.OfType<IconButton>().FirstOrDefault());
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