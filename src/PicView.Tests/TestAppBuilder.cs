using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using PicView.Avalonia;

[assembly: AvaloniaTestApplication(typeof(PicView.Tests.TestAppBuilder))]

namespace PicView.Tests;

public class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
    {
        // Skia instead of headless drawing, so bitmaps can be encoded (saving a clipboard image)
        var builder = AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

        // The runtime platform is the first thing each test's set-up initializes
        var initializeRuntimePlatform = builder.RuntimePlatformServicesInitializer!;
        return builder.UseRuntimePlatformSubsystem(() =>
        {
            TakeUIThread();
            initializeRuntimePlatform();
        }, builder.RuntimePlatformServicesName!);
    }

    /// <summary>
    /// Makes the calling thread, the headless session's, Avalonia's UI thread.
    /// </summary>
    /// <remarks>
    /// The session forgets the UI thread before each test, and the first thread to ask for
    /// <see cref="Dispatcher.UIThread"/> after that becomes it. That can be a pool thread finishing an earlier test's
    /// work, such as a Print Job drawing its last page, and then the set-up throws that a different thread owns the
    /// object. Avalonia hands out the UI thread under its lock, so forgetting and taking it under that same lock leaves
    /// no moment for another thread to take it.
    /// </remarks>
    private static void TakeUIThread()
    {
        lock (GetGlobalLock(null))
        {
            ResetBeforeUnitTests(null);
            _ = Dispatcher.UIThread;
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.StaticField, Name = "s_globalLock")]
    private static extern ref object GetGlobalLock(Dispatcher? dispatcher);

    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "ResetBeforeUnitTests")]
    private static extern void ResetBeforeUnitTests(Dispatcher? dispatcher);
}
