using Avalonia;

namespace PicView.Avalonia.Gallery;

/// <summary>
/// How fast a drag was moving when it was let go. The numbers are the ones Avalonia uses for a finger's scroll.
/// </summary>
internal sealed class GalleryDragSpeed
{
    // Only the end of a drag says how fast it was let go
    private const ulong SampleWindow = 100;

    // A pointer that rested this long before the release was not flicked
    private const ulong LongestRest = 40;

    private const double SlowestSpeed = 50;
    private const double FastestSpeed = 8000;

    // A fixed ring, since a sample is added on every pointer move
    private readonly (Point Position, ulong Timestamp)[] _samples = new (Point, ulong)[20];
    private int _count;
    private int _newest;

    /// <summary>
    /// Forgets the last drag and begins a new one.
    /// </summary>
    public void Restart(Point position, ulong timestamp)
    {
        _count = 0;
        Add(position, timestamp);
    }

    public void Add(Point position, ulong timestamp)
    {
        // Windows times the moves in steps of about 16 ms, and a fast mouse sends more of them in a step than the ring
        // holds. With a slot for each, the samples would all have the same time, and no speed could be told from them
        if (_count > 0 && _samples[_newest].Timestamp == timestamp)
        {
            _samples[_newest].Position = position;
            return;
        }

        _newest = (_newest + 1) % _samples.Length;
        _samples[_newest] = (position, timestamp);
        _count = Math.Min(_count + 1, _samples.Length);
    }

    /// <summary>
    /// The speed in pixels per second, in the pointer's direction. A way that doesn't count is left out before the
    /// speed is judged, so a drag that was only fast that way is too slow.
    /// </summary>
    /// <param name="timestamp">When the drag was let go.</param>
    /// <param name="horizontal">Whether the speed sideways counts.</param>
    /// <param name="vertical">Whether the speed up and down counts.</param>
    public Vector AtRelease(ulong timestamp, bool horizontal = true, bool vertical = true)
    {
        var newest = _samples[_newest];
        if (Elapsed(newest.Timestamp, timestamp) > LongestRest)
        {
            return default;
        }

        var oldest = newest;
        for (var i = 1; i < _count; i++)
        {
            var sample = _samples[(_newest - i + _samples.Length) % _samples.Length];
            if (Elapsed(sample.Timestamp, newest.Timestamp) > SampleWindow)
            {
                break;
            }

            oldest = sample;
        }

        var milliseconds = Elapsed(oldest.Timestamp, newest.Timestamp);
        if (milliseconds == 0)
        {
            return default;
        }

        Vector moved = newest.Position - oldest.Position;
        var distance = new Vector(horizontal ? moved.X : 0, vertical ? moved.Y : 0);
        var speed = distance * 1000 / milliseconds;
        var length = speed.Length;
        if (length < SlowestSpeed)
        {
            return default;
        }

        return length > FastestSpeed ? speed * (FastestSpeed / length) : speed;
    }

    // Timestamps are unsigned, so a later one that came first must not wrap around into a huge time
    private static ulong Elapsed(ulong from, ulong to) => to > from ? to - from : 0;
}
