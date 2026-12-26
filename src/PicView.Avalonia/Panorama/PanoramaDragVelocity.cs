namespace PicView.Avalonia.Panorama;

/// <summary>
/// Measures how fast a drag turns the view, so the view can coast at that speed once the pointer lets go.
/// <para>
/// Win32 stamps pointer events in steps of about 15.6 ms, so two moves often share a timestamp and the next one is
/// 15 or 16 ms later. A speed taken from one move swings tenfold, so moves are added up until at least
/// <see cref="WindowMilliseconds"/> have passed, and the speed is that distance over that time.
/// </para>
/// </summary>
internal sealed class PanoramaDragVelocity
{
    /// <summary>The shortest stretch of moves a speed is measured over.</summary>
    internal const ulong WindowMilliseconds = 16;

    /// <summary>How long the pointer may stand still before letting go, and still fling the view.</summary>
    internal const ulong ReleaseTimeoutMilliseconds = 50;

    private ulong _windowStart;
    private double _windowYaw;
    private double _windowPitch;
    private ulong _lastMove;
    private double _yawVelocity;
    private double _pitchVelocity;

    /// <summary>Forgets the last drag, for one that starts at <paramref name="timestamp"/> (in milliseconds).</summary>
    public void Start(ulong timestamp)
    {
        _windowStart = timestamp;
        _lastMove = timestamp;
        _windowYaw = 0;
        _windowPitch = 0;
        _yawVelocity = 0;
        _pitchVelocity = 0;
    }

    /// <summary>Adds a move that turned the view by these degrees, stamped <paramref name="timestamp"/>.</summary>
    public void Add(double yawDelta, double pitchDelta, ulong timestamp)
    {
        if (timestamp < _lastMove)
        {
            timestamp = _lastMove;
        }

        if (timestamp - _lastMove > ReleaseTimeoutMilliseconds)
        {
            // The pointer stood still, which says nothing about how fast it moves now
            _windowStart = _lastMove;
            _windowYaw = 0;
            _windowPitch = 0;
            _yawVelocity = 0;
            _pitchVelocity = 0;
        }

        _lastMove = timestamp;
        _windowYaw += yawDelta;
        _windowPitch += pitchDelta;

        var elapsed = timestamp - _windowStart;
        if (elapsed < WindowMilliseconds)
        {
            return;
        }

        _yawVelocity = _windowYaw / elapsed * 1000;
        _pitchVelocity = _windowPitch / elapsed * 1000;
        _windowStart = timestamp;
        _windowYaw = 0;
        _windowPitch = 0;
    }

    /// <summary>
    /// The speed in degrees per second to coast at when the pointer lets go at <paramref name="timestamp"/>: zero when
    /// it stood still for longer than <see cref="ReleaseTimeoutMilliseconds"/> first.
    /// </summary>
    public (double Yaw, double Pitch) Release(ulong timestamp) =>
        timestamp > _lastMove && timestamp - _lastMove > ReleaseTimeoutMilliseconds
            ? (0, 0)
            : (_yawVelocity, _pitchVelocity);
}
