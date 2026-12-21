using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using PicView.Core.ImageTransformations;
using PicView.Core.ViewModels;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;

namespace PicView.Avalonia.Crop;

/// <summary>Tracks a drag on the selection or one of its handles, always relative to the press.</summary>
internal sealed class CropDragHandler(CropControl control)
{
    private IPointer? _pointer;
    private Point _start;
    private CropHandle _handle;
    private PixelArea _origin;

    public void Attach(Control target, CropHandle handle)
    {
        target.PointerPressed += (_, e) => Start(e, handle);
        target.PointerMoved += Move;
        target.PointerReleased += (_, e) => End(e.Pointer);
        target.PointerCaptureLost += (_, e) => End(e.Pointer);
    }

    private void Start(PointerPressedEventArgs e, CropHandle handle)
    {
        if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed ||
            control.DataContext is not TabViewModel { Crop: { } crop })
        {
            return;
        }

        _pointer = e.Pointer;
        _start = e.GetPosition(control.RootCanvas);
        _origin = crop.ShownSelection;
        _handle = handle;
    }

    private void Move(object? sender, PointerEventArgs e)
    {
        if (_pointer != e.Pointer || !e.GetCurrentPoint(control).Properties.IsLeftButtonPressed ||
            control.DataContext is not TabViewModel { Crop: { } crop })
        {
            return;
        }

        var delta = e.GetPosition(control.RootCanvas) - _start;
        crop.DragSelection(_origin, _handle, delta.X, delta.Y, control.VisibleArea(),
            (e.KeyModifiers & KeyModifiers.Shift) != KeyModifiers.None);
        control.UpdateSelectionLayout();
    }

    private void End(IPointer pointer)
    {
        if (pointer == _pointer)
        {
            Reset();
        }
    }

    public void Reset() => _pointer = null;
}
