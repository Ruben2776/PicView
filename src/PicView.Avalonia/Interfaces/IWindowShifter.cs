using Avalonia.Controls;

namespace PicView.Avalonia.Interfaces;

/// <summary>
/// Implemented by the <see cref="PicView.Core.IPlatform.IPlatformSpecificService"/> of a platform where only the desktop
/// places windows, and tells no one where they are, but moves one from there when asked to, as on Wayland.
/// </summary>
public interface IWindowShifter
{
    /// <summary>
    /// Moves <paramref name="window"/> from wherever it is, together with its next frame, so that a new size and its
    /// place show at once. Call on the UI thread, and once for a frame: of several shifts it may take only the last along.
    /// </summary>
    /// <param name="x">How far to the right, in device-independent pixels.</param>
    /// <param name="y">How far down, in device-independent pixels.</param>
    void Shift(Window window, int x, int y);
}
