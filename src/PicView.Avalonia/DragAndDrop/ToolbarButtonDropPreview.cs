using Avalonia;
using Avalonia.Input;
using Avalonia.VisualTree;
using PicView.Avalonia.Views.UC.PopUps;
using BottomBar = PicView.Avalonia.Views.Components.BottomBar;

namespace PicView.Avalonia.DragAndDrop;

/// <summary>
/// While the toolbar button <paramref name="id"/> is dragged, shows a preview of it where it would land: in the bottom
/// bar under the pointer, pushing the other buttons aside, or in the toolbar button picker's box under the pointer.
/// </summary>
internal sealed class ToolbarButtonDropPreview(string id)
{
    private BottomBar? _bar;
    private ToolbarButtonPickerDialog? _picker;

    /// <summary>
    /// Moves the preview to the element under the pointer.
    /// </summary>
    /// <param name="target">The element under the pointer.</param>
    /// <param name="position">The pointer, relative to the top level.</param>
    public void Update(IInputElement? target, Point position)
    {
        var visual = target as Visual;

        var bar = visual?.FindAncestorOfType<BottomBar>(includeSelf: true);
        if (!ReferenceEquals(bar, _bar))
        {
            _bar?.Controller.HideDropPreview(animate: true);
            _bar = bar;
        }

        bar?.Controller.ShowDropPreview(id, position);

        var picker = visual?.FindAncestorOfType<ToolbarButtonPickerDialog>(includeSelf: true) is { } found &&
                     found.Controller.IsDropTarget(visual)
            ? found
            : null;
        if (ReferenceEquals(picker, _picker))
        {
            return;
        }

        _picker?.Controller.HideDropPreview();
        _picker = picker;
        picker?.Controller.ShowDropPreview(id);
    }

    /// <summary>
    /// Takes away whatever preview is still shown.
    /// </summary>
    public void Clear()
    {
        // Animated: a drag that ends off the bar lets its buttons slide together again
        _bar?.Controller.HideDropPreview(animate: true);
        _picker?.Controller.HideDropPreview();
        _bar = null;
        _picker = null;
    }
}
