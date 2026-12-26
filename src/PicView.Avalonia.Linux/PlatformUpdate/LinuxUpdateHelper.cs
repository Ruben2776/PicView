using PicView.Core.DebugTools;
using PicView.Core.ProcessHandling;
using PicView.Core.Update;

namespace PicView.Avalonia.Linux.PlatformUpdate;

/// <summary>
///     Handles Linux-specific update logic
/// </summary>
public static class LinuxUpdateHelper
{
    private const string DownloadPage = "https://picview.org/download";

    /// <summary>
    ///     Handles the update process for Linux: opens the download page in the default browser.
    /// </summary>
    // TODO: Temporary, until Linux can download and install the update itself
    public static Task HandleLinuxUpdate(UpdateInfo updateInfo, string tempPath)
    {
        try
        {
            ProcessHelper.OpenLink(DownloadPage);
        }
        catch (Exception e)
        {
            // No xdg-open or no browser to open the page with
            DebugHelper.LogDebug(nameof(LinuxUpdateHelper), nameof(HandleLinuxUpdate), e);
        }

        return Task.CompletedTask;
    }
}
