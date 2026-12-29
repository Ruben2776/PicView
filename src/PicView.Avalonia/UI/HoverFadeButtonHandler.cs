using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using PicView.Avalonia.Animations;
using PicView.Core.DebugTools;

namespace PicView.Avalonia.UI;

/// <summary>
///     Handles fade-in and fade-out animation for a button (or button group) based on pointer proximity.
/// </summary>
public class HoverFadeButtonHandler : IDisposable
{
    private readonly Control? _childButton;
    private readonly Control _mainButton;
    private readonly Control? _trackingArea;
    private readonly Func<PointerEventArgs, bool>? _inOverlayZone;
    private CancellationTokenSource? _fadeCts;
    private bool _isInZone;
    private bool _isKeptShown;

    /// <summary>
    ///     Initializes the hover fade logic for a button or button group.
    /// </summary>
    /// <param name="mainButton">The main button or parent control.</param>
    /// <param name="childButton">Optional child button (e.g., an icon inside the button).</param>
    public HoverFadeButtonHandler(Control mainButton, Control? childButton = null)
    {
        _mainButton = mainButton ?? throw new ArgumentNullException(nameof(mainButton));
        _childButton = childButton;

        AttachEvents();
    }

    /// <summary>
    ///     Initializes the hover fade logic where the pointer proximity zone is the bounds of
    ///     <paramref name="mainButton" />, tracked through pointer movement on <paramref name="trackingArea" />.
    ///     This lets <paramref name="mainButton" /> have no hit-testable background, so its empty area doesn't take
    ///     presses (such as panning) from the controls beneath it.
    /// </summary>
    /// <param name="mainButton">The control whose bounds are the proximity zone, and which is faded.</param>
    /// <param name="childButton">Optional child button (e.g., an icon inside the button).</param>
    /// <param name="trackingArea">An ancestor whose pointer movement is tracked.</param>
    public HoverFadeButtonHandler(Control mainButton, Control? childButton, Control trackingArea)
    {
        _mainButton = mainButton ?? throw new ArgumentNullException(nameof(mainButton));
        _childButton = childButton;
        _trackingArea = trackingArea ?? throw new ArgumentNullException(nameof(trackingArea));

        _trackingArea.AddHandler(InputElement.PointerMovedEvent, OnTrackingAreaPointerMoved,
            RoutingStrategies.Tunnel, handledEventsToo: true);
        _trackingArea.AddHandler(InputElement.PointerExitedEvent, OnTrackingAreaPointerExited,
            RoutingStrategies.Direct, handledEventsToo: true);
    }

    /// <summary>
    /// Fades an independently enabled overlay. Its ancestor can detect the pointer even while the overlay
    /// lets input through to the viewer.
    /// </summary>
    internal HoverFadeButtonHandler(Control overlay, Control trackingArea, Func<PointerEventArgs, bool> inOverlayZone)
        : this(overlay, null, trackingArea)
    {
        _inOverlayZone = inOverlayZone;
        overlay.Opacity = 0;
        overlay.IsHitTestVisible = false;
    }

    /// <summary>
    ///     Keeps the overlay shown wherever the pointer goes, as while it is dragged. Once let go, it hides if the
    ///     pointer has left the tracking area, since no move may follow to decide it.
    /// </summary>
    internal void KeepShown(bool keep)
    {
        _isKeptShown = keep;
        if (keep)
        {
            // The pointer may have left already, as in a fast flick
            SetInZone(true);
        }
        else if (_trackingArea?.IsPointerOver is false)
        {
            SetInZone(false);
        }
    }

    private void OnTrackingAreaPointerMoved(object? sender, PointerEventArgs e)
    {
        var isInZone = _mainButton.IsEffectivelyVisible && (_inOverlayZone?.Invoke(e) ??
            (_mainButton.IsHitTestVisible && new Rect(_mainButton.Bounds.Size).Contains(e.GetPosition(_mainButton))));
        SetInZone(isInZone);
    }

    private void OnTrackingAreaPointerExited(object? sender, PointerEventArgs e) => SetInZone(false);

    private void SetInZone(bool isInZone)
    {
        if (isInZone == _isInZone || (!isInZone && _isKeptShown))
        {
            return;
        }

        _isInZone = isInZone;
        if (_inOverlayZone is not null)
        {
            _mainButton.IsHitTestVisible = isInZone;
        }

        if (!isInZone)
        {
            FadeTo(0, FadeOutDuration);
        }
        else
        {
            FadeIn();
        }
    }

    /// <summary>
    ///     Duration of fade-in and fade-out in seconds.
    /// </summary>
    private static double FadeInDuration => 0.3;
    private static double FadeOutDuration => 0.45;

    private void AttachEvents()
    {
        _mainButton.PointerEntered += OnPointerEntered;
        _mainButton.PointerExited += OnPointerExited;
        if (_childButton == null)
        {
            return;
        }

        _childButton.PointerEntered += OnPointerEntered;
        _childButton.PointerExited += OnPointerExited;
    }

    private void OnPointerEntered(object? sender, PointerEventArgs e) => FadeIn();

    private void FadeIn()
    {
        if (_inOverlayZone is null && !ShouldShowButton())
        {
            SetOpacity(0);
            return;
        }

        FadeTo(1, FadeInDuration);
    }

    private void OnPointerExited(object? sender, PointerEventArgs e)
    {
        // Disabled buttons can get a pointer exit without ever starting a fade.
        if (_fadeCts is null)
        {
            return;
        }

        // Delay fade-out to ensure pointer is truly outside both parent and child
        _ = Dispatcher.UIThread.Invoke(async () =>
        {
            await Task.Delay(30, _fadeCts.Token).ConfigureAwait(true); // short delay to allow pointer transitions
            if (!IsPointerOver())
            {
                FadeTo(0, FadeOutDuration);
            }
        });
    }

    private static bool ShouldShowButton() => Settings.UIProperties.ShowAltInterfaceButtons;

    /// <summary>
    ///     Checks if the pointer is over the main button or the child button.
    /// </summary>
    private bool IsPointerOver()
    {
        if (_mainButton?.IsPointerOver == true)
        {
            return true;
        }

        return _childButton?.IsPointerOver == true;
    }

    /// <summary>
    ///     Fades the button(s) from their current opacity to the target value, or sets it at once when fading
    ///     animations are turned off. Either way the fade before it stops.
    /// </summary>
    private void FadeTo(double targetOpacity, double durationSeconds)
    {
        _fadeCts?.Cancel();
        var cts = new CancellationTokenSource();
        _fadeCts = cts;

        if (Settings.Animation!.DisableFadeAnimation)
        {
            SetOpacity(targetOpacity);
            return;
        }

        var controls = _childButton != null ? new[] { _mainButton, _childButton } : new[] { _mainButton };

        foreach (var ctrl in controls)
        {
            // Run animation for each control
            _ = AnimateOpacityAsync(ctrl, targetOpacity, durationSeconds, cts.Token);
        }
    }

    private static async Task AnimateOpacityAsync(Control control, double targetOpacity, double durationSeconds,
        CancellationToken token)
    {
        var from = control.Opacity;
        if (Math.Abs(from - targetOpacity) < 0.01)
        {
            control.Opacity = targetOpacity;
            return;
        }

        var anim = AnimationsHelper.OpacityAnimation(from, targetOpacity, durationSeconds);
        await anim.RunAsync(control, token).ConfigureAwait(true);
        // A new fade or a change back to an always-visible control owns the opacity after cancellation.
        if (!token.IsCancellationRequested)
        {
            control.Opacity = targetOpacity;
        }
    }

    private void SetOpacity(double opacity)
    {
        _mainButton.Opacity = opacity;
        _childButton?.Opacity = opacity;
    }

    public void Dispose()
    {
        if (_trackingArea != null)
        {
            _trackingArea.RemoveHandler(InputElement.PointerMovedEvent, OnTrackingAreaPointerMoved);
            _trackingArea.RemoveHandler(InputElement.PointerExitedEvent, OnTrackingAreaPointerExited);
        }

        _mainButton.PointerEntered -= OnPointerEntered;
        _mainButton.PointerExited -= OnPointerExited;

        if (_childButton != null)
        {
            _childButton.PointerEntered -= OnPointerEntered;
            _childButton.PointerExited -= OnPointerExited;
        }

        try
        {
            _fadeCts?.Cancel();
            _fadeCts?.Dispose();
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(HoverFadeButtonHandler), nameof(Dispose), e);
        }
        
        if (_inOverlayZone is not null)
        {
            _mainButton.Opacity = 1;
            _mainButton.IsHitTestVisible = true;
        }

        GC.SuppressFinalize(this);
    }
}