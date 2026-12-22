using Avalonia;
using Avalonia.Controls;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using PicView.Avalonia.Converters;
using PicView.Avalonia.CustomControls;
using PicView.Core.DebugTools;
using PicView.Core.Titles;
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

    // Coalesce repeat draws of the same image, without dropping another viewer's first draw.
    private Visual? _waitingFor;
    private object? _waitingSource;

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

        image.Dispatcher.Post(static state =>
        {
            if (Volatile.Read(ref _sArmed) is { } armed)
            {
                armed.OnDrawn((PicBox)state!);
            }
        }, image, DispatcherPriority.Background);
    }

    /// <summary>Only the menu and failed opens need a fallback. A successful file open has its own draw.</summary>
    internal static void Settle(MainWindow window)
    {
        if (!IsArmed)
        {
            return;
        }

        window.Dispatcher.Post(static state =>
        {
            var window = (MainWindow)state!;
            if (Volatile.Read(ref _sArmed) is { } armed &&
                window.ViewModel is { } vm && ReferenceEquals(vm.AppSettings, armed._globalSettings))
            {
                var tab = vm.WindowTabs.ActiveTab.CurrentValue;
                if (IsTerminalWithoutImage(window, tab))
                {
                    armed.WaitForRender(window, tab);
                }
            }
        }, window, DispatcherPriority.Background);
    }

    // A failed decode can leave a file in the viewer. A replacement load still owns the view until it finishes.
    private static bool IsTerminalWithoutImage(MainWindow window, TabViewModel tab) =>
        window.IsVisible && !tab.Image.IsDisposed && tab.Model.Image is null &&
        ReferenceEquals(window.ViewModel?.WindowTabs.ActiveTab.CurrentValue, tab) &&
        (tab.ViewKind.Value == TabViewKind.StartUpMenu ||
         tab.Model.FileInfo is not null && tab.Titles.Phase is not (TitlePhase.Loading or TitlePhase.Downloading));

    private void OnDrawn(PicBox image)
    {
        if (_globalSettings.IsActive)
        {
            Disarm();
            return;
        }

        if (image.Source is { } source && IsForegroundImage(image, source))
        {
            WaitForRender(image, source);
        }
    }

    // A Stand-in changes Image but leaves Model intact. A parsed SVG is drawn through its cached DrawingImage.
    private bool IsForegroundImage(PicBox image, object source) =>
        image is { IsViewerImage: true, Bounds.Width: > 0, Bounds.Height: > 0,
            DataContext: TabViewModel { Image.IsDisposed: false, Model.Image: { } model } tab } &&
        ReferenceEquals(image.Source, source) && ReferenceEquals(tab.Image.CurrentValue, model) &&
        DisplayableConverter.Represents(source, model) &&
        TopLevel.GetTopLevel(image) is MainWindow { IsVisible: true, ViewModel: { } vm } &&
        ReferenceEquals(vm.AppSettings, _globalSettings) && ReferenceEquals(vm.WindowTabs.ActiveTab.CurrentValue, tab);

    private void WaitForRender(Visual visual, object source)
    {
        if (ReferenceEquals(_waitingFor, visual) && ReferenceEquals(_waitingSource, source))
        {
            return;
        }

        var composition = ElementComposition.GetElementVisual(visual);
        if (composition is null)
        {
            return;
        }

        _waitingFor = visual;
        _waitingSource = source;
        _ = AfterRenderAsync(visual, source, composition.Compositor);
    }

    private async Task AfterRenderAsync(Visual visual, object source, Compositor compositor)
    {
        try
        {
            // Rendered may complete on the compositor thread. Recheck the visual on its own dispatcher.
            await visual.Dispatcher.AwaitWithPriority(compositor.RequestCompositionBatchCommitAsync().Rendered,
                DispatcherPriority.Background);

            if (!ReferenceEquals(Volatile.Read(ref _sArmed), this))
            {
                return;
            }

            if (_globalSettings.IsActive)
            {
                Disarm();
                return;
            }

            var valid = visual is PicBox image
                ? IsForegroundImage(image, source)
                : IsTerminalWithoutImage((MainWindow)visual, (TabViewModel)source);
            if (valid)
            {
                _globalSettings.Activate();
                Disarm();
            }
        }
        catch (Exception e)
        {
            // Failed batches do not count as rendered. Leave the observer armed for the next eligible draw.
            DebugHelper.LogDebug(nameof(FirstFrameActivation), nameof(AfterRenderAsync), e);
        }
        finally
        {
            if (ReferenceEquals(_waitingFor, visual) && ReferenceEquals(_waitingSource, source))
            {
                _waitingFor = null;
                _waitingSource = null;
            }
        }
    }
}
