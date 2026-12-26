using PicView.Core.Config;

namespace PicView.Core.Linux;

/// <summary>
/// What a start without settings does differently on Linux.
/// </summary>
public static class LinuxFirstStart
{
    /// <summary>
    /// Leaves the first window without a remembered position, so it opens in the center of its screen instead of in
    /// the top left corner.
    /// </summary>
    public static void ForgetPosition(AppSettings settings)
    {
        if (settings.WindowProperties is { } window)
        {
            window.Left = window.Top = NoPosition;
        }
    }

    // On none of the screens, which a window's placing takes as no position. Not NaN, which JSON cannot hold
    private const double NoPosition = -32000;
}
