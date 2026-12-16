using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using PicView.Core.ViewModels;
using CropControl = PicView.Avalonia.Views.UC.Interactable.CropControl;

namespace PicView.Avalonia.Crop;

public class CropResizeHandler(CropControl control)
{
    private bool _isResizing;
    private Rect _originalRect;
    private Point _resizeStart;

    public void OnResizeStart(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed ||
            control.DataContext is not TabViewModel tab)
        {
            return;
        }

        if (tab.Crop == null)
        {
            return;
        }

        _resizeStart = e.GetPosition(control.RootCanvas);
        _originalRect = new Rect(tab.Crop.SelectionX.Value, tab.Crop.SelectionY.Value, tab.Crop.SelectionWidth.Value,
            tab.Crop.SelectionHeight.Value);
        _isResizing = true;
    }

    public void OnResizeMove(object? sender, PointerEventArgs e, CropResizeMode mode)
    {
        if (!_isResizing || control.DataContext is not TabViewModel tab)
        {
            return;
        }

        if (tab.Crop == null)
        {
            return;
        }

        CropResizer.Resize(control, e, _resizeStart, _originalRect, tab.ParentWindowContext, tab.Crop, mode);
    }

    public void OnResizeEnd(object? sender, PointerReleasedEventArgs e)
    {
        Reset();
    }

    public void Reset()
    {
        _isResizing = false;
    }
}