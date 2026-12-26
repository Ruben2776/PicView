using Avalonia.Controls;

namespace PicView.Avalonia.Interfaces;

/// <summary>
/// Implemented by the <see cref="PicView.Core.IPlatform.IPlatformSpecificService"/> of a platform where Avalonia's own
/// <see cref="WindowBase.Activate"/> does not always bring a window to the front, as on Linux.
/// </summary>
public interface IWindowActivator
{
    /// <summary>
    /// Brings <paramref name="window"/>, which is shown already or minimized, to the front and gives it the keyboard.
    /// Called on the UI thread, in place of Avalonia's.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="token">What the desktop gave another PicView process to bring a window to the front with, when that
    /// one asked for this, or null.</param>
    void Activate(Window window, string? token);
}
