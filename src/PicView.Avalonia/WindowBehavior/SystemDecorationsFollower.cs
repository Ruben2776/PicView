using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Threading;
using PicView.Core.DebugTools;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.WindowBehavior;

/// <summary>
/// Hides a Main Window's system decorations (the title bar, caption buttons and frame the operating system draws)
/// while its interface is hidden, and gives back the decorations it had when the interface shows again.
/// </summary>
public static class SystemDecorationsFollower
{
    /// <summary>
    /// Whether the decorations are hidden. A Fullscreen window keeps them, as macOS shows its fullscreen window's
    /// title bar from them, and on Windows fullscreen draws none anyway; so leaving Fullscreen gives back the mode's
    /// own state.
    /// </summary>
    /// <param name="showInterface">The window's interface setting.</param>
    /// <param name="shownMode">The mode the window is shown in, or comes back to after Minimized.</param>
    public static bool AreHidden(bool showInterface, WindowMode shownMode) =>
        !showInterface && shownMode is not WindowMode.Fullscreen;

    /// <summary>
    /// Makes <paramref name="window"/>'s decorations follow <paramref name="vm"/>'s interface, starting now, so a
    /// window whose interface is already hidden opens without them.
    /// </summary>
    /// <returns>Stops following and gives the decorations back.</returns>
    public static IDisposable Follow(Window window, MainWindowViewModel vm)
    {
        // Hidden above the local value, the theme's and the window's own XAML value, so removing it gives back
        // whichever of them the window has, even one set while hidden
        IDisposable? hidden = null;
        var subscription = vm.WindowSettings.ShowInterface
            .CombineLatest(vm.WindowModeState, static (show, state) => AreHidden(show, state.Shown))
            .DistinctUntilChanged()
            .Subscribe(hide =>
            {
                if (Dispatcher.UIThread.CheckAccess())
                {
                    Apply(hide);
                }
                else
                {
                    Dispatcher.UIThread.Post(() => Apply(hide));
                }
            }, DebugHelper.LogError(nameof(SystemDecorationsFollower), nameof(Follow)));

        return Disposable.Combine(subscription, Disposable.Create(() => Apply(false)));

        void Apply(bool hide)
        {
            if (!hide)
            {
                hidden?.Dispose();
                hidden = null;
                return;
            }

            hidden ??= window.SetValue(Window.WindowDecorationsProperty, WindowDecorations.None,
                BindingPriority.Animation);
        }
    }
}
