using System.Globalization;
using PicView.Core.Linux.FileFunctions;

namespace PicView.Core.Linux.Taskbar;

/// <summary>
///     Shows progress on the Linux launcher icon using the Unity LauncherEntry D-Bus API
///     (<c>com.canonical.Unity.LauncherEntry.Update</c>). Unity, KDE Plasma, Dash to Dock, Plank and
///     budgie-panel listen for this signal; desktops without it, such as stock GNOME Shell, ignore it.
/// </summary>
public static class LinuxTaskbarProgress
{
    internal const string DefaultDesktopFileId = "picview.desktop";
    internal const string ObjectPath = "/com/canonical/unity/launcherentry/1";
    internal const string Interface = "com.canonical.Unity.LauncherEntry";
    private const int TimeoutMs = 4000;

    private static readonly object Sync = new();
    private static double _pendingProgress;
    private static bool _pendingVisible;
    private static long _pendingVersion;
    private static bool _workerRunning;

    /// <summary>
    ///     Shows how far <paramref name="progress" /> is towards <paramref name="maximum" />.
    ///     Updates are coalesced on a worker thread so the latest value wins and the UI thread
    ///     never waits for gdbus.
    /// </summary>
    public static void SetProgress(ulong progress, ulong maximum)
    {
        if (!TryGetFraction(progress, maximum, out var fraction))
        {
            return;
        }

        QueueUpdate(fraction, visible: true);
    }

    /// <summary>
    ///     Hides the progress indicator on the launcher icon.
    /// </summary>
    public static void Stop() => QueueUpdate(0, visible: false);

    internal static bool TryGetFraction(ulong progress, ulong maximum, out double fraction)
    {
        fraction = 0;
        if (maximum == 0)
        {
            return false;
        }

        fraction = Math.Clamp((double)progress / maximum, 0.0, 1.0);
        return true;
    }

    internal static string GetDesktopFileId() =>
        ResolveDesktopFileId(
            Environment.GetEnvironmentVariable("GIO_LAUNCHED_DESKTOP_FILE"),
            Environment.GetEnvironmentVariable("BAMF_DESKTOP_FILE_HINT"));

    internal static string ResolveDesktopFileId(string? launchedDesktopFile, string? bamfDesktopFileHint) =>
        ToDesktopFileId(launchedDesktopFile) ??
        ToDesktopFileId(bamfDesktopFileHint) ??
        DefaultDesktopFileId;

    internal static string? ToDesktopFileId(string? desktopFile)
    {
        if (string.IsNullOrWhiteSpace(desktopFile))
        {
            return null;
        }

        var name = Path.GetFileName(desktopFile.Trim());
        return name.EndsWith(".desktop", StringComparison.Ordinal) ? name : null;
    }

    internal static string GetAppUri(string desktopFileId) => "application://" + desktopFileId;

    internal static string FormatGvariantProperties(double progress, bool visible)
    {
        var value = progress.ToString("0.############", CultureInfo.InvariantCulture);
        var visibleValue = visible ? "true" : "false";
        return $"{{\'progress\': <{value}>, \'progress-visible\': <{visibleValue}>}}";
    }

    internal static IReadOnlyList<string> BuildGdbusArguments(string appUri, double progress, bool visible) =>
    [
        "emit",
        "--session",
        "--object-path",
        ObjectPath,
        "--signal",
        $"{Interface}.Update",
        FileManagerDbus.QuoteGvariantString(appUri),
        FormatGvariantProperties(progress, visible)
    ];

    internal static bool Emit(string desktopFileId, double progress, bool visible,
        Func<string, IReadOnlyList<string>, bool>? runCommand = null)
    {
        var appUri = GetAppUri(desktopFileId);
        var arguments = BuildGdbusArguments(appUri, progress, visible);
        runCommand ??= RunGdbus;
        return runCommand("gdbus", arguments);
    }

    private static void QueueUpdate(double progress, bool visible)
    {
        lock (Sync)
        {
            _pendingProgress = progress;
            _pendingVisible = visible;
            _pendingVersion++;
            if (_workerRunning)
            {
                return;
            }

            _workerRunning = true;
        }

        _ = Task.Run(ProcessPendingUpdates);
    }

    private static void ProcessPendingUpdates()
    {
        while (true)
        {
            double progress;
            bool visible;
            long version;
            lock (Sync)
            {
                progress = _pendingProgress;
                visible = _pendingVisible;
                version = _pendingVersion;
            }

            Emit(GetDesktopFileId(), progress, visible);

            lock (Sync)
            {
                if (version == _pendingVersion)
                {
                    _workerRunning = false;
                    return;
                }
            }
        }
    }

    private static bool RunGdbus(string fileName, IReadOnlyList<string> arguments) =>
        LinuxProcess.RunCapture(fileName, arguments, TimeoutMs, out _, out _);
}