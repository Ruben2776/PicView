using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Core.DebugTools;
using PicView.Core.Gallery;

namespace PicView.Avalonia.Gallery;

/// <summary>
/// Tracks pointer proximity along the docked edge of a <see cref="Control"/> and reveals or hides an Auto-hide
/// overlay <see cref="GalleryAnimationControl"/> without blocking pointer presses or panning over the image.
/// </summary>
public sealed class GalleryAutoHideHandler : IDisposable
{
    /// <summary>
    /// Thickness of the invisible activation strip along the active dock edge, in device-independent pixels.
    /// </summary>
    public const double EdgeTriggerThickness = 24;

    /// <summary>
    /// Default grace period before hiding the overlay gallery after the pointer leaves it, to prevent flicker.
    /// </summary>
    public static readonly TimeSpan DefaultHideDelay = TimeSpan.FromMilliseconds(250);

    private readonly Control _trackingArea;
    private readonly GalleryAnimationControl _gallery;
    private readonly Func<bool>? _isPopupOpen;
    private readonly TimeSpan _hideDelay;
    private CancellationTokenSource? _hideCts;
    private bool _disposed;

    public GalleryAutoHideHandler(
        Control trackingArea,
        GalleryAnimationControl gallery,
        Func<bool>? isPopupOpen = null,
        TimeSpan? hideDelay = null)
    {
        _trackingArea = trackingArea ?? throw new ArgumentNullException(nameof(trackingArea));
        _gallery = gallery ?? throw new ArgumentNullException(nameof(gallery));
        _isPopupOpen = isPopupOpen;
        _hideDelay = hideDelay ?? DefaultHideDelay;

        _trackingArea.AddHandler(InputElement.PointerMovedEvent, OnTrackingAreaPointerMoved,
            RoutingStrategies.Tunnel, handledEventsToo: true);
        _trackingArea.AddHandler(InputElement.PointerExitedEvent, OnTrackingAreaPointerExited,
            RoutingStrategies.Direct, handledEventsToo: true);
    }

    private void OnTrackingAreaPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_disposed || !_gallery.IsOverlayActive)
        {
            CancelPendingHide();
            return;
        }

        var bounds = _trackingArea.Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        var pos = e.GetPosition(_trackingArea);
        var inZone = IsInEdgeTriggerZone(pos, bounds, _gallery.ActiveOverlayDock) ||
                     (_gallery.IsOverlayRevealed && IsOverGallery(e));

        if (inZone)
        {
            CancelPendingHide();
            if (!_gallery.IsOverlayRevealed)
            {
                _gallery.SetOverlayRevealed(true);
            }
        }
        else if (_gallery.IsOverlayRevealed && !IsPopupOpen())
        {
            ScheduleHide();
        }
    }

    private void OnTrackingAreaPointerExited(object? sender, PointerEventArgs e)
    {
        if (_disposed || !_gallery.IsOverlayActive || !_gallery.IsOverlayRevealed)
        {
            return;
        }

        if (!IsPopupOpen())
        {
            ScheduleHide();
        }
    }

    private bool IsOverGallery(PointerEventArgs e)
    {
        if (!_gallery.IsVisible)
        {
            return false;
        }

        var galleryBounds = _gallery.Bounds;
        if (galleryBounds.Width <= 0 || galleryBounds.Height <= 0)
        {
            return false;
        }

        var localPos = e.GetPosition(_gallery);
        return localPos.X >= 0 && localPos.X <= galleryBounds.Width &&
               localPos.Y >= 0 && localPos.Y <= galleryBounds.Height;
    }

    internal static bool IsInEdgeTriggerZone(Point position, Rect bounds, GalleryDockPosition dock)
    {
        if (position.X < 0 || position.X > bounds.Width || position.Y < 0 || position.Y > bounds.Height)
        {
            return false;
        }

        return dock switch
        {
            GalleryDockPosition.Top => position.Y <= EdgeTriggerThickness,
            GalleryDockPosition.Left => position.X <= EdgeTriggerThickness,
            GalleryDockPosition.Right => position.X >= bounds.Width - EdgeTriggerThickness,
            _ => position.Y >= bounds.Height - EdgeTriggerThickness
        };
    }

    private bool IsPopupOpen() => _isPopupOpen?.Invoke() == true;

    private void ScheduleHide()
    {
        if (_hideCts is not null)
        {
            return;
        }

        if (_hideDelay <= TimeSpan.Zero)
        {
            _gallery.SetOverlayRevealed(false);
            return;
        }

        var cts = new CancellationTokenSource();
        _hideCts = cts;
        _ = HideAfterDelayAsync(cts);
    }

    private async Task HideAfterDelayAsync(CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(_hideDelay, cts.Token).ConfigureAwait(true);
            if (_disposed || cts.IsCancellationRequested || !ReferenceEquals(_hideCts, cts))
            {
                return;
            }

            _hideCts = null;
            cts.Dispose();

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (_disposed || !_gallery.IsOverlayActive || !_gallery.IsOverlayRevealed)
                {
                    return;
                }

                if (IsPopupOpen() || _gallery.IsPointerOver)
                {
                    return;
                }

                _gallery.SetOverlayRevealed(false);
            });
        }
        catch (OperationCanceledException)
        {
            // Pointer re-entered the trigger zone or gallery before the delay elapsed
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(GalleryAutoHideHandler), nameof(HideAfterDelayAsync), ex);
        }
    }

    private void CancelPendingHide()
    {
        var cts = _hideCts;
        if (cts is null)
        {
            return;
        }

        _hideCts = null;
        try
        {
            cts.Cancel();
            cts.Dispose();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _trackingArea.RemoveHandler(InputElement.PointerMovedEvent, OnTrackingAreaPointerMoved);
        _trackingArea.RemoveHandler(InputElement.PointerExitedEvent, OnTrackingAreaPointerExited);
        CancelPendingHide();
    }
}
