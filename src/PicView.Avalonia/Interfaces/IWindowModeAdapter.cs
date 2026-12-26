using PicView.Avalonia.CustomControls;
using PicView.Core.Sizing;

namespace PicView.Avalonia.Interfaces;

/// <summary>
/// What one platform does natively when a window changes Window Mode. It only puts the window in a native state and
/// handles the platform's quirks; <see cref="WindowBehavior.WindowModeSwitcher"/> runs the rest of the change.
/// </summary>
public interface IWindowModeAdapter
{
    /// <summary>
    /// Whether the first native state a window reports is ignored, so only later changes reach its Window Mode.
    /// </summary>
    bool SkipsInitialNativeState { get; }

    /// <summary>
    /// Whether the desktop answers a request for a native state later, and gives the window its size then. The switcher
    /// then leaves the window's size alone until the window reports the state, and changes its Window Mode after that.
    /// </summary>
    bool WaitsForNativeState => false;

    /// <summary>
    /// Puts the window in the native state of the mode of <paramref name="state"/>. Never called with Minimized.
    /// </summary>
    void EnterNativeState(MainWindow window, WindowModeState state);

    /// <summary>
    /// Puts the window in the native state of the mode of <paramref name="state"/> once more, after the operating
    /// system put it there while the window still followed its content and was limited to its Fit, as Win+Up does,
    /// and the switcher has since lifted those limits. A platform whose native state keeps the size it took under the
    /// limits takes its full size here; others need nothing.
    /// </summary>
    void ReenterNativeState(MainWindow window, WindowModeState state) { }
}
