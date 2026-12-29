using Avalonia;
using Avalonia.Input.GestureRecognizers;

namespace PicView.Avalonia.Gallery;

/// <summary>
/// The motion after a drag is let go at a speed in pixels per second: it slows down as a finger's scroll does in
/// Avalonia, but ends sooner.
/// </summary>
internal readonly struct GalleryGlide(Vector speed)
{
    // In pixels per second. Avalonia ends a finger's scroll at 5, long after the gallery looks at rest. A press during a
    // glide only stops it, and someone who sees the gallery at rest expects a click to count
    private const double StoppingSpeed = 20;

    /// <summary>
    /// The total distance since the start. It is worked out from the time alone, so the frame rate doesn't matter.
    /// </summary>
    public Vector DistanceAt(double seconds) =>
        speed * ((Math.Pow(ScrollGestureRecognizer.InertialResistance, seconds) - 1) /
                 Math.Log(ScrollGestureRecognizer.InertialResistance));

    public bool IsOverAt(double seconds) =>
        (speed * Math.Pow(ScrollGestureRecognizer.InertialResistance, seconds)).Length <= StoppingSpeed;
}
