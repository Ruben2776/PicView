using Avalonia;

namespace PicView.Avalonia.Input;

/// <summary>
/// What the mouse wheel scrolls and zooms in a window: its image viewer.
/// </summary>
public interface IZoomScrollTarget
{
    /// <summary>
    /// Whether the shown image is taller than the viewer, so the wheel scrolls it instead of running an Action.
    /// </summary>
    bool CanScrollVertically { get; }

    /// <summary>
    /// Whether the shown image is taller than the viewer, so Up and Down scroll it instead of rotating it.
    /// </summary>
    bool IsImageTallerThanViewer { get; }

    void ScrollLine(bool down);

    void ScrollToHome();

    void ScrollToEnd();

    void ZoomIn();

    void ZoomOut();

    /// <summary>
    /// Zooms to exactly <paramref name="factor"/>, a Zoom Factor, as a zoom preset does. Without
    /// <paramref name="showsPreview"/> the zoom preview stays hidden until the next zoom that shows it.
    /// </summary>
    void ZoomToFactor(double factor, bool showsPreview = true);

    /// <summary>
    /// Zooms in or out towards <paramref name="pointer"/>, in the viewer's zoom control's coordinates.
    /// </summary>
    void ZoomAt(bool zoomIn, Point pointer);
}
