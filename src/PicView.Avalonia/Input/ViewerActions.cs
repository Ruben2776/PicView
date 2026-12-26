using Avalonia.Threading;
using PicView.Avalonia.ImageTransformations;
using PicView.Core.Keybindings;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Input;

/// <summary>
/// Scrolls and zooms the image viewer of the active tab for the Actions of the same name.
/// </summary>
/// <remarks>The viewer is UI-bound, but an Action can arrive on any thread, so these run on the UI thread, inline when
/// they are already on it.</remarks>
public static class ViewerActions
{
    public static ValueTask ScrollLine(MainWindowViewModel vm, bool down) =>
        OnUiThread(vm, down ? ScrollLineDown : ScrollLineUp);

    public static ValueTask ScrollToTop(MainWindowViewModel vm) => OnUiThread(vm, ScrollToTopOf);

    public static ValueTask ScrollToBottom(MainWindowViewModel vm) => OnUiThread(vm, ScrollToBottomOf);

    // The expanded gallery covers the image, and scrolling shows it at its fitted width, so neither is zoomed
    public static ValueTask ZoomIn(MainWindowViewModel vm) =>
        CannotZoom(vm, Actions.ZoomIn) ? ValueTask.CompletedTask : OnUiThread(vm, ZoomInOf);

    public static ValueTask ZoomOut(MainWindowViewModel vm) =>
        CannotZoom(vm, Actions.ZoomOut) ? ValueTask.CompletedTask : OnUiThread(vm, ZoomOutOf);

    /// <summary>
    /// Zooms the active tab's viewer to the Zoom Level <paramref name="percent"/>, for the zoom preset
    /// <paramref name="action"/>. Without <paramref name="showsPreview"/> the zoom preview stays hidden.
    /// </summary>
    public static ValueTask ZoomToLevel(MainWindowViewModel vm, string action, int percent, bool showsPreview = true) =>
        CannotZoom(vm, action)
            ? ValueTask.CompletedTask
            : OnUiThread(vm, showsPreview ? ZoomToFactorOf : ZoomToFactorWithoutPreviewOf,
                vm.WindowTabs.ActiveTab.CurrentValue.Zoom.FactorForLevel(percent));

    private static bool CannotZoom(MainWindowViewModel vm, string action) =>
        !vm.Availability.Allows(action);

    internal static void ScrollLine(IZoomScrollTarget? target, bool down) => target?.ScrollLine(down);

    internal static void ScrollToTop(IZoomScrollTarget? target) => target?.ScrollToHome();

    internal static void ScrollToBottom(IZoomScrollTarget? target) => target?.ScrollToEnd();

    internal static void ZoomIn(IZoomScrollTarget? target) => target?.ZoomIn();

    internal static void ZoomOut(IZoomScrollTarget? target) => target?.ZoomOut();

    internal static void ZoomToFactor(IZoomScrollTarget? target, double factor) => target?.ZoomToFactor(factor);

    internal static void ZoomToFactorWithoutPreview(IZoomScrollTarget? target, double factor) =>
        target?.ZoomToFactor(factor, showsPreview: false);

    // Cached once, so running an Action on the UI thread allocates nothing
    private static readonly Action<IZoomScrollTarget> ScrollLineDown = target => ScrollLine(target, true);
    private static readonly Action<IZoomScrollTarget> ScrollLineUp = target => ScrollLine(target, false);
    private static readonly Action<IZoomScrollTarget> ScrollToTopOf = ScrollToTop;
    private static readonly Action<IZoomScrollTarget> ScrollToBottomOf = ScrollToBottom;
    private static readonly Action<IZoomScrollTarget> ZoomInOf = ZoomIn;
    private static readonly Action<IZoomScrollTarget> ZoomOutOf = ZoomOut;
    private static readonly Action<IZoomScrollTarget, double> ZoomToFactorOf = ZoomToFactor;
    private static readonly Action<IZoomScrollTarget, double> ZoomToFactorWithoutPreviewOf = ZoomToFactorWithoutPreview;

    private static ValueTask OnUiThread(MainWindowViewModel vm, Action<IZoomScrollTarget> action)
    {
        if (vm.WindowTabs.ActiveTab.CurrentValue.CurrentView.Value is not IZoomScrollTarget target)
        {
            return ValueTask.CompletedTask;
        }

        if (!Dispatcher.UIThread.CheckAccess())
        {
            return new ValueTask(Dispatcher.UIThread.InvokeAsync(() => action(target)).GetTask());
        }

        action(target);
        return ValueTask.CompletedTask;
    }

    private static ValueTask OnUiThread(MainWindowViewModel vm, Action<IZoomScrollTarget, double> action, double value)
    {
        if (vm.WindowTabs.ActiveTab.CurrentValue.CurrentView.Value is not IZoomScrollTarget target)
        {
            return ValueTask.CompletedTask;
        }

        if (!Dispatcher.UIThread.CheckAccess())
        {
            return new ValueTask(Dispatcher.UIThread.InvokeAsync(() => action(target, value)).GetTask());
        }

        action(target, value);
        return ValueTask.CompletedTask;
    }
}
