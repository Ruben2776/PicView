using System.Runtime.InteropServices;
using Avalonia.Controls;
using PicView.Core.Sizing;

namespace PicView.Avalonia.WindowBehavior;

/// <summary>
/// How a window takes on its size in its Window Mode.
/// </summary>
/// <param name="SizeToContent">How the window sizes itself to its content.</param>
/// <param name="MaxWidth">The window's largest width, or NaN for no limit.</param>
/// <param name="MaxHeight">The window's largest height, or NaN for no limit.</param>
/// <param name="Width">An explicit width to set now, NaN to clear it, or null to leave the window's width alone.</param>
/// <param name="Height">An explicit height to set now, NaN to clear it, or null to leave the window's height alone.</param>
/// <param name="SettleToContentAfterRender">
/// Whether, after the next render, the window goes back to sizing itself to its content with no explicit size.
/// </param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct WindowSizingPlan(
    SizeToContent SizeToContent,
    double MaxWidth,
    double MaxHeight,
    double? Width,
    double? Height,
    bool SettleToContentAfterRender)
{
    /// <param name="desktopGivesSize">Whether the desktop sizes a fullscreen or maximized window itself, as on Linux,
    /// where limits of PicView's would hold it to a screen it may have left already.</param>
    public static WindowSizingPlan For(WindowMode mode, bool autoFit, bool isShown, Fit fit, ScreenSize screen,
        bool desktopGivesSize = false) => mode switch
    {
        WindowMode.Fullscreen or WindowMode.Maximized when desktopGivesSize =>
            TakesScreenSize(double.NaN, double.NaN),
        WindowMode.Fullscreen => TakesScreenSize(screen.Width, screen.Height),
        WindowMode.Maximized => TakesScreenSize(screen.WorkingAreaWidth, screen.WorkingAreaHeight),
        // Without AutoFit, which resizing the window by hand turns off, the window keeps the size the user gave it
        WindowMode.Normal when !autoFit => Limited(double.NaN, double.NaN),
        // Before it is shown, the window gets the Fit as its size so the image never appears in a resizing window
        WindowMode.Normal when !isShown => new(SizeToContent.Manual, fit.WindowWidth, fit.WindowHeight,
            fit.WindowWidth, fit.WindowHeight, true),
        WindowMode.Normal => new(SizeToContent.WidthAndHeight, fit.WindowWidth, fit.WindowHeight, null, null, true),
        _ => Limited(double.NaN, double.NaN)
    };

    private static WindowSizingPlan Limited(double maxWidth, double maxHeight) =>
        new(SizeToContent.Manual, maxWidth, maxHeight, null, null, false);

    /// <summary>
    /// The window takes its size from the screen or work area, so an explicit size it was given before is cleared.
    /// On macOS, the green button resizes the window as the user first, which gives it one.
    /// </summary>
    private static WindowSizingPlan TakesScreenSize(double maxWidth, double maxHeight) =>
        new(SizeToContent.Manual, maxWidth, maxHeight, double.NaN, double.NaN, false);
}
