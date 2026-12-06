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
    private PointerPressedEventArgs? _pressedEventArgs;
    private Point _pressedPosition;
    private string? _pressedButtonTypeName;

    public ToolbarButtonPickerDialog()
    {
        InitializeComponent();
        ButtonPickerPanel.AddHandler(PointerMovedEvent, OnPickerPointerMoved);
        ButtonPickerPanel.AddHandler(PointerPressedEvent, OnPickerPointerPressed);
        ButtonPickerPanel.AddHandler(PointerReleasedEvent, OnPickerPointerReleased);
        
        DragDrop.AddDragOverHandler(this, OnDragOver);
    }
    
    private static void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DragDropEffects.Move;
    }
    
    private void OnPickerPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not WrapPanel panel || !e.GetCurrentPoint(panel).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var typeName = GetButtonTypeName(e.Source);
        if (typeName is null)
        {
            return;
        }

        _pressedPointer = e.Pointer;
        _pressedEventArgs = e;
        _pressedPosition = e.GetPosition(panel);
        _pressedButtonTypeName = typeName;
        e.Pointer.Capture(panel);
    }

    private async Task OnPickerPointerMoved(object? sender, PointerEventArgs e)
    {
        if (sender is not WrapPanel panel || e.Pointer != _pressedPointer ||
            _pressedButtonTypeName is not { } typeName || _pressedEventArgs is not { } pressedEventArgs)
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
        e.Pointer.Capture(null);

        var dataTransfer = new DataTransfer();
        dataTransfer.Add(DataTransferItem.Create(ToolbarButtonDragDrop.ButtonTypeFormat, typeName));
        await ToolbarButtonDragDrop.DoDragDropWithGhostAsync(panel, e, pressedEventArgs, typeName, dataTransfer)
            .ConfigureAwait(true);
    }

    private void OnPickerPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        ClearPressedPointer(e.Pointer);
    }

    private string? GetButtonTypeName(object? source)
    {
        for (var visual = source as Visual;
             visual is not null && !ReferenceEquals(visual, ButtonPickerPanel);
             visual = visual.GetVisualParent())
        {
            if (visual is StackPanel item && ReferenceEquals(item.GetVisualParent(), ButtonPickerPanel))
            {
                return item.Children.OfType<IconButton>().FirstOrDefault()?.GetType().Name;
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
        _pressedEventArgs = null;
        _pressedButtonTypeName = null;
    }

    private void CloseMenu(object? sender, RoutedEventArgs e)
    {
        _ = AnimatedClosing();
    }
}