using Avalonia;
using Avalonia.Controls;
using PicView.Avalonia.Linux.WindowImpl;
using PicView.Core.Linux.Windows;
using PicView.Core.ProcessHandling;

namespace PicView.Avalonia.Linux;

// ReSharper disable once ClassNeverInstantiated.Global
internal class Program
{
    /// <summary>
    /// Whether there were settings to load, which <see cref="Main"/> does since the window system is one of them. Null when
    /// the app was started some other way, as by a designer, and has yet to load them.
    /// </summary>
    internal static bool? SettingsExist { get; private set; }

    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // A PicView that is already running opens what this one was started with, and comes to the front for it
        if (SingleProcess.HandOverAtStart(args, activationToken: ActivationToken.Take()))
        {
            return;
        }

        SettingsExist = LoadSettings();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
#if DEBUG
            .LogToTrace()
#endif
            .UseR3()
            .UseSkia()
            .With(new SkiaOptions
            {
                MaxGpuResourceSizeBytes = 256_000_000,
                UseOpacitySaveLayer = true
            })
            // Experimental in Avalonia. Without it, the desktop puts its own title bar above the one tool windows draw
#pragma warning disable AVALONIA_X11_CSD
            .With(new X11PlatformOptions { EnableDrawnDecorations = true })
#pragma warning restore AVALONIA_X11_CSD
            .UseHarfBuzz()
            .UseX11();

        return UsedWindowSystem.Choose(Settings?.WindowProperties?.WindowSystem ?? default)
            ? builder
            : builder.UseWaylandWithFallback();
    }
}