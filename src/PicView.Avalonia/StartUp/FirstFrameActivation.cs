using Avalonia;
using Avalonia.Controls;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Core.DebugTools;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.StartUp;

/// <summary>
/// Publishes the global settings once the first real image has rendered (ADR-0005, ADR-0034). Armed by App Start
/// before any source opens. The foreground viewer's main image reports each successful draw while armed; the first
/// draw of the active tab's real image in a visible Main Window, followed by a rendered composition batch, activates
/// the settings on the UI thread. A start that ends in the start-up menu or an error activates them once that state
/// has rendered instead (<see cref="Settle"/>).
/// <para>
/// Activation never waits for listing, watching or the cache, and nothing waits for it. An explicit user demand, such
/// as a toggle or opening Settings, may activate the settings earlier; after that, arming does nothing.
/// </para>
/// </summary>
internal sealed class FirstFrameActivation
{
    private static FirstFrameActivation? _sArmed;

    private readonly GlobalSettingsAccess _globalSettings;

    // A rendered batch is being waited for; read and written on the UI thread only
    private bool _waiting;

    internal FirstFrameActivation(GlobalSettingsAccess settings)
    {
        _globalSettings = settings;
    }

    /// <summary>Whether a viewer's draw is wanted. A plain read, so a draw that is not wanted costs nothing.</summary>
    internal static bool IsArmed => Volatile.Read(ref _sArmed) is not null;

    /// <summary>Starts observing draws, unless the settings are already published.</summary>
    internal void Arm()
    {
        if (!_globalSettings.IsActive)
        {
            Volatile.Write(ref _sArmed, this);
        }
    }

    /// <summary>Stops observing, as App Shutdown does; the settings are not made just to exit.</summary>
    internal void Disarm() => Interlocked.CompareExchange(ref _sArmed, null, this);

    /// <summary>
    /// Reports a successful draw of a viewer's main image. Callable from <see cref="PicBox.Render"/>: the work is
    /// posted, so nothing settings-related runs while rendering.
    /// </summary>
    internal static void ReportDrawn(PicBox image)
    {
        if (Volatile.Read(ref _sArmed) is null)
        {
            return;
        }

        Dispatcher.UIThread.Post(static state =>
        {
            if (Volatile.Read(ref _sArmed) is { } armed)
            {
                armed.OnDrawn((PicBox)state!);
            }
        }, image, DispatcherPriority.Background);
    }

    /// <summary>
    /// The start in <paramref name="window"/> has reached its final state (its source opened or failed, or it shows the
    /// start-up menu). When no image is shown there, the settings are published once that state has rendered; an
    /// image that is shown is left to its own draw.
    /// </summary>
    internal void Settle(MainWindow window) => Dispatcher.UIThread.Post(() =>
    {
        if (_globalSettings.IsActive || _waiting || !ReferenceEquals(Volatile.Read(ref _sArmed), this))
        {
            return;
        }

        if (window.ViewModel?.WindowTabs.ActiveTab.CurrentValue is { Model.Image: not null })
        {
            return;
        }

        WaitForRender(window, () => window.IsVisible);
    }, DispatcherPriority.Background);

    private void OnDrawn(PicBox image)
    {
        if (_globalSettings.IsActive)
        {
            Disarm();
            return;
        }

        if (!_waiting && IsForegroundImage(image))
        {
            WaitForRender(image, () => IsForegroundImage(image));
        }
    }

    // The active tab's real image, drawn with a size, in a visible Main Window. Not a thumbnail, a zoom preview or a
    // background tab's viewer
    private static bool IsForegroundImage(PicBox image) =>
        image is { IsViewerImage: true, Source: not null, Bounds.Width: > 0, Bounds.Height: > 0,
            DataContext: TabViewModel { Model.Image: not null } tab } &&
        TopLevel.GetTopLevel(image) is MainWindow { IsVisible: true, ViewModel: { } vm } &&
        ReferenceEquals(vm.WindowTabs.ActiveTab.CurrentValue, tab);

    private void WaitForRender(Visual visual, Func<bool> stillValid)
    {
        var composition = ElementComposition.GetElementVisual(visual);
        if (composition is null)
        {
            // Detached: the next draw that qualifies tries again
            return;
        }

        _waiting = true;
        _ = AfterRenderAsync(composition.Compositor, stillValid);
    }

    private async Task AfterRenderAsync(Compositor compositor, Func<bool> stillValid)
    {
        try
        {
            await compositor.RequestCompositionBatchCommitAsync().Rendered.ConfigureAwait(false);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(FirstFrameActivation), nameof(AfterRenderAsync), e);
        }

        Dispatcher.UIThread.Post(() =>
        {
            _waiting = false;
            if (_globalSettings.IsActive)
            {
                Disarm();
                return;
            }

            // Checked again, as the window, tab or image may have changed or closed meanwhile
            if (!ReferenceEquals(Volatile.Read(ref _sArmed), this) || !stillValid())
            {
                return;
            }

            Disarm();
            try
            {
                _globalSettings.Activate();
            }
            catch (Exception e)
            {
                DebugHelper.LogDebug(nameof(FirstFrameActivation), nameof(AfterRenderAsync), e);
            }
        }, DispatcherPriority.Background);
    }
}
