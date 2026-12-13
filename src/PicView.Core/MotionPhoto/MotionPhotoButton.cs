namespace PicView.Core.MotionPhoto;

/// <summary>
/// When a viewer shows the motion photo button. Hiding it leaves the motion photo active, so the play/pause key still
/// plays it.
/// </summary>
public static class MotionPhotoButton
{
    /// <summary>
    /// Whether the button is shown: it is on, the UI is shown, and the window is not fullscreen unless it is also on
    /// in fullscreen.
    /// </summary>
    public static bool IsShown(bool show, bool showInFullscreen, bool isFullscreen, bool isUIShown) =>
        show && isUIShown && (showInFullscreen || !isFullscreen);
}
