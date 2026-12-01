using Avalonia.Controls;

namespace PicView.Avalonia.Interfaces;

/// <summary>
/// A window that shows a Tool Window's view and lets go of it again: a platform's window with its title bar, for
/// Windowed, or the shared window for Floating. The view is what moves between the Tool Window States.
/// </summary>
public interface IToolWindowShell
{
    /// <summary>
    /// The tool's view, shown below the window's title bar if it has one. Null takes the view out, so it can be shown
    /// elsewhere.
    /// </summary>
    public Control? ToolView { get; set; }
}
