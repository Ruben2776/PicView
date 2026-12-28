using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using PicView.Avalonia.DragAndDrop;
using PicView.Core.Gallery;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Gallery;

/// <summary>
/// Scrolls the gallery with the left mouse button while its mouse behavior is Drag to scroll. It belongs to the
/// gallery's scroll presenter rather than to an item, since an item pressed is used for another one once it scrolls out
/// of view. Avalonia's own recognizer scrolls for finger and pen, and leaves the mouse out.
/// </summary>
/// <param name="onHolding">Called with true when a drag starts to scroll, and with false when it ends.</param>
internal sealed class GalleryDragScrollRecognizer(Action<bool> onHolding) : GestureRecognizer
{
    private readonly GalleryDragSpeed _speed = new();

    // The mouse, from a press that can become a drag until it is let go or lost
    private IPointer? _pointer;

    // Where it was pressed, and once it scrolls, where the gallery followed it to
    private Point _position;

    private bool _isScrolling;
    private int _scrollId;

    // The item a second press opens
    private GalleryItemViewModel? _firstPressed;

    // Whether the press on its way here has just opened an item
    private bool _hasOpenedItem;

    private GalleryGlide _glide;
    private TimeSpan? _glideStart;
    private Vector _glidedDistance;

    // A frame can't be taken back, so a glide that follows a stopped one uses the frame that one asked for
    private bool _isFrameRequested;

    // Kept, so a frame allocates no delegate
    private Action<TimeSpan> FrameHandler => field ??= OnFrame;

    public bool IsGliding { get; private set; }

    /// <summary>Asks for an animation frame: the top level's, unless a test gives its own.</summary>
    internal Action<Action<TimeSpan>>? FrameRequester { get; set; }

    /// <summary>
    /// Tells of a left mouse press on an item, before the recognizer gets the press itself.
    /// </summary>
    /// <returns>True when it is the second press of a double-click, which opens the item.</returns>
    public bool PressItem(GalleryItemViewModel item, int clickCount)
    {
        if (IsGliding)
        {
            // This press only stops the glide
            _firstPressed = null;
            return false;
        }

        _hasOpenedItem = clickCount > 1 && ReferenceEquals(item, _firstPressed);
        _firstPressed = _hasOpenedItem ? null : item;
        return _hasOpenedItem;
    }

    public void StopGlide()
    {
        if (!IsGliding)
        {
            return;
        }

        IsGliding = false;
        EndScroll();
    }

    protected override void PointerPressed(PointerPressedEventArgs e)
    {
        StopGlide();

        // The gallery centers an item it opened, and a hand that still moves must not scroll it away
        var hasOpenedItem = _hasOpenedItem;
        _hasOpenedItem = false;
        if (hasOpenedItem || e.Pointer.Type is not PointerType.Mouse || !e.Properties.IsLeftButtonPressed ||
            e.KeyModifiers is not KeyModifiers.None ||
            GalleryMouseBehaviors.Validate(Settings.Gallery.GalleryMouseBehavior) is not
                GalleryMouseBehavior.DragToScroll)
        {
            return;
        }

        _pointer = e.Pointer;
        _position = e.GetPosition(null);
        _speed.Restart(_position, e.Timestamp);
    }

    protected override void PointerMoved(PointerEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer, _pointer))
        {
            return;
        }

        if (!e.Properties.IsLeftButtonPressed)
        {
            // Let go while another button is held, which Avalonia sends as a move
            EndDrag(default);
            return;
        }

        var position = e.GetPosition(null);
        _speed.Add(position, e.Timestamp);
        if (!_isScrolling)
        {
            Vector moved = position - _position;
            if (Math.Abs(moved.X) < GalleryItemDrag.StartDistance && Math.Abs(moved.Y) < GalleryItemDrag.StartDistance)
            {
                return;
            }

            StartDrag(e.Pointer, moved);
        }

        Scroll(_position - position);
        _position = position;
    }

    protected override void PointerReleased(PointerReleasedEventArgs e)
    {
        if (ReferenceEquals(e.Pointer, _pointer))
        {
            // Pulling the items one way scrolls the other way
            EndDrag(-_speed.AtRelease(e.Timestamp));
        }
    }

    protected override void PointerCaptureLost(IPointer pointer)
    {
        if (ReferenceEquals(pointer, _pointer))
        {
            EndDrag(default);
        }
    }

    private void StartDrag(IPointer pointer, Vector moved)
    {
        // Followed from where the drag starts, so the gallery doesn't jump by the distance that started it
        _position += new Vector(
            Math.Clamp(moved.X, -GalleryItemDrag.StartDistance, GalleryItemDrag.StartDistance),
            Math.Clamp(moved.Y, -GalleryItemDrag.StartDistance, GalleryItemDrag.StartDistance));
        _isScrolling = true;
        _firstPressed = null;
        _scrollId = ScrollGestureEventArgs.GetNextFreeId();
        Capture(pointer);
        onHolding(true);
    }

    /// <summary>
    /// Ends the drag, if the press became one, and lets the gallery glide on at the speed given.
    /// </summary>
    private void EndDrag(Vector speed)
    {
        // Forgotten before the glide starts: losing the pointer follows every release, and must not end it
        _pointer = null;
        if (!_isScrolling)
        {
            return;
        }

        _isScrolling = false;
        onHolding(false);

        speed = AlongTheGallery(speed);
        if (speed == default)
        {
            EndScroll();
            return;
        }

        _glide = new GalleryGlide(speed);
        _glideStart = null;
        _glidedDistance = default;
        IsGliding = true;
        RequestFrame();
    }

    // A flick across the gallery moves nothing, and gliding on from it would only take the next click
    private Vector AlongTheGallery(Vector speed) => Target is ScrollContentPresenter presenter
        ? new Vector(presenter.CanHorizontallyScroll ? speed.X : 0, presenter.CanVerticallyScroll ? speed.Y : 0)
        : default;

    private void RequestFrame()
    {
        if (_isFrameRequested)
        {
            return;
        }

        if (FrameRequester is { } requester)
        {
            _isFrameRequested = true;
            requester(FrameHandler);
        }
        else if (TopLevel.GetTopLevel(Target as Visual) is { } topLevel)
        {
            _isFrameRequested = true;
            topLevel.RequestAnimationFrame(FrameHandler);
        }
        else
        {
            StopGlide();
        }
    }

    private void OnFrame(TimeSpan time)
    {
        _isFrameRequested = false;
        if (!IsGliding || Target is not ScrollContentPresenter presenter)
        {
            return;
        }

        if (_glideStart is not { } start)
        {
            _glideStart = time;
            RequestFrame();
            return;
        }

        var seconds = (time - start).TotalSeconds;
        var distance = _glide.DistanceAt(seconds);
        var offset = presenter.Offset;
        Scroll(distance - _glidedDistance);
        _glidedDistance = distance;

        // At the first or last item it no longer moves, and has to end for the next press to count as a click
        if (_glide.IsOverAt(seconds) || presenter.Offset == offset)
        {
            StopGlide();
            return;
        }

        RequestFrame();
    }

    private void Scroll(Vector distance) => Target?.RaiseEvent(new ScrollGestureEventArgs(_scrollId, distance));

    private void EndScroll() => Target?.RaiseEvent(new ScrollGestureEndedEventArgs(_scrollId));
}
