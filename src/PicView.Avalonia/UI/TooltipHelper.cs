using Avalonia;
using Avalonia.Threading;
using PicView.Avalonia.Animations;
using PicView.Avalonia.CustomControls;
using PicView.Core.DebugTools;
using PicView.Core.Gallery;
using PicView.Core.ViewModels;
using R3;
using VerticalAlignment = Avalonia.Layout.VerticalAlignment;

namespace PicView.Avalonia.UI;

/// <summary>
/// Provides helper methods for displaying the tooltip in the application.
/// </summary>
public static class TooltipHelper
{
    private const double Speed = 0.5;
    
    private static CancellationTokenSource? _cancellationTokenSource;
    
    /// <summary>
    /// Displays a tooltip message with the specified configuration.
    /// </summary>
    /// <param name="vm">The Main Window to show the tooltip in.</param>
    /// <param name="message">The message content to be displayed in the tooltip.</param>
    /// <param name="center">Indicates whether the tooltip should be centered. Defaults to false.</param>
    /// <param name="interval">The time interval for which the tooltip is displayed. If null, a default interval is used.</param>
    public static void ShowTooltipMessage(MainWindowViewModel vm, object message, bool center = false,
        TimeSpan? interval = null)
    {
        var toolTip = vm.ToolTip;

        if (interval is not null)
        {
            toolTip.ToolTipMessageInterval.Value = interval.Value;
        }
        else
        {
            toolTip.ToolTipMessageInterval.Value = TimeSpan.FromSeconds(Speed);
        }
        toolTip.ToolTipMessageCentered.Value = center;
        toolTip.ToolTipMessageSource.Value = message.ToString();
    }
    
    /// <summary>
    /// Shows each message <see cref="ShowTooltipMessage"/> hands to <paramref name="toolTip"/>, on the UI thread, with
    /// the centring and interval it was given. The message is taken out of the view model as it is handed over, so the
    /// same message again shows again. It may be handed over on any thread.
    /// </summary>
    /// <param name="show">Shows a message, centred or not, for an interval; in a Main Window,
    /// <see cref="ShowTooltipMessageAsync"/>.</param>
    /// <returns>Stops following the messages.</returns>
    public static IDisposable FollowMessages(ToolTipViewModel toolTip, Func<string, bool, TimeSpan, Task> show) =>
        toolTip.ToolTipMessageSource
            .Where(static message => message is not null)
            .Subscribe((ToolTip: toolTip, Show: show), static (message, state) =>
            {
                var (toolTip, show) = state;
                // ShowTooltipMessage sets these before the message
                var center = toolTip.ToolTipMessageCentered.CurrentValue;
                var interval = toolTip.ToolTipMessageInterval.CurrentValue;
                toolTip.ToolTipMessageSource.Value = null;
                Dispatcher.UIThread.Post(() => _ = show(message!, center, interval));
            }, DebugHelper.LogError<(ToolTipViewModel ToolTip, Func<string, bool, TimeSpan, Task> Show)>(
                nameof(TooltipHelper), nameof(FollowMessages)));

    public static async Task ShowTooltipMessageAsync(object message, bool center, MainWindow mainWindow, TimeSpan interval)
    {
        // Each call owns its own token and runs its own fade. The newest call cancels the one before it, so the
        // message on screen always has a call waiting to fade it out.
        // ReSharper disable once MethodHasAsyncOverload
        _cancellationTokenSource?.Cancel();
        var cts = new CancellationTokenSource();
        _cancellationTokenSource = cts;
        try
        {
            var endAnimation = AnimationsHelper.OpacityAnimation(1, 0, Speed);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                var toolTip = mainWindow.UIHelper.GetToolTipMessage;
                if (toolTip is null || message is null)
                {
                    return;
                }
                toolTip.ToolTipMessageText.Text = message.ToString();
                toolTip.IsVisible = true;

                Thickness tooltipMargin;
                if (center)
                {
                    tooltipMargin = new Thickness(0);
                }
                else if (mainWindow.DataContext is MainWindowViewModel vm &&
                         vm.WindowTabs.ActiveTab.CurrentValue.Gallery.IsDockedGalleryVisible.CurrentValue)
                {
                    var galleryHeight = GalleryDocking.ReservedBy(vm.WindowTabs.ActiveTab.CurrentValue.Gallery.Appearance.Value).Height;
                    tooltipMargin = new Thickness(0, 0, 0, galleryHeight + 15);
                }
                else
                {
                    tooltipMargin = new Thickness(0, 0, 0, 15);
                }
                toolTip.Margin = tooltipMargin;
                toolTip.VerticalAlignment = center ? VerticalAlignment.Center : VerticalAlignment.Bottom;
                toolTip.Opacity = 1;
            }, DispatcherPriority.Normal, cts.Token);

            await Task.Delay(interval, cts.Token).ConfigureAwait(true);
            if (Settings.Animation!.DisableMenuAnimation)
            {
                mainWindow.UIHelper.GetToolTipMessage?.Opacity = 0;
            }
            else
            {
                await endAnimation.RunAsync(mainWindow.UIHelper.GetToolTipMessage, cts.Token).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException)
        {
            // A newer message, or HideTooltipMessage, took over
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(TooltipHelper), nameof(ShowTooltipMessageAsync), e);
        }
        finally
        {
            if (ReferenceEquals(_cancellationTokenSource, cts))
            {
                _cancellationTokenSource = null;
            }
            cts.Dispose();
        }
    }

    public static void HideTooltipMessage(MainWindow mainWindow)
    {
        // A window without the tooltip control, such as one in tests, has no message to hide, but its fade still stops
        mainWindow.UIHelper.GetToolTipMessage?.IsVisible = false;
        _cancellationTokenSource?.Cancel();
    }
}