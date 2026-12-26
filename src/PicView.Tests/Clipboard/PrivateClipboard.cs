#if WINDOWS
using System.ComponentModel;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace PicView.Tests.Clipboard;

/// <summary>
/// Runs a test on a Windows clipboard no other program uses, and leaves the user's own as it was. The clipboard
/// belongs to a window station, so the process moves to one of its own for the time the test runs.
/// </summary>
/// <remarks>
/// On the user's clipboard, programs that watch it, such as Clipboard History, open it as soon as it changes. While
/// one has it open, opening it to read back what was just written fails.
/// </remarks>
internal static class PrivateClipboard
{
    private const uint WINSTA_ALL_ACCESS = 0x37F;
    private const uint DESKTOP_ALL_ACCESS = 0x1FF;

    /// <summary>
    /// Runs <paramref name="test"/> on a thread of its own, since a thread stays on the desktop it started with. The
    /// window station is the whole process's, so the calling test must be in the <c>Sequential</c> collection.
    /// </summary>
    public static void Run(Action test)
    {
        var station = ThrowIfZero(CreateWindowStation(null, 0, WINSTA_ALL_ACCESS, IntPtr.Zero));
        var desktop = IntPtr.Zero;
        ExceptionDispatchInfo? failure = null;
        var userStation = ThrowIfZero(GetProcessWindowStation());
        try
        {
            ThrowIfFalse(SetProcessWindowStation(station));
            // Made in the station the process is in
            desktop = ThrowIfZero(CreateDesktop("PicViewTests", IntPtr.Zero, IntPtr.Zero, 0, DESKTOP_ALL_ACCESS,
                IntPtr.Zero));
            var thread = new Thread(() =>
            {
                try
                {
                    ThrowIfFalse(SetThreadDesktop(desktop));
                    test();
                }
                catch (Exception e)
                {
                    failure = ExceptionDispatchInfo.Capture(e);
                }
            });
            thread.Start();
            thread.Join();
        }
        finally
        {
            SetProcessWindowStation(userStation);
            if (desktop != IntPtr.Zero)
            {
                CloseDesktop(desktop);
            }

            CloseWindowStation(station);
        }

        failure?.Throw();
    }

    private static IntPtr ThrowIfZero(IntPtr handle) => handle != IntPtr.Zero ? handle : throw new Win32Exception();

    private static void ThrowIfFalse(bool succeeded)
    {
        if (!succeeded)
        {
            throw new Win32Exception();
        }
    }

    [DllImport("user32.dll", EntryPoint = "CreateWindowStationW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowStation(string? name, uint flags, uint access, IntPtr security);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseWindowStation(IntPtr station);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetProcessWindowStation();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetProcessWindowStation(IntPtr station);

    [DllImport("user32.dll", EntryPoint = "CreateDesktopW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr devMode, uint flags, uint access,
        IntPtr security);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseDesktop(IntPtr desktop);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetThreadDesktop(IntPtr desktop);
}
#endif
