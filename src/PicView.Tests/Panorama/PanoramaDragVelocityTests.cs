using PicView.Avalonia.Panorama;

namespace PicView.Tests.Panorama;

/// <summary>
/// The speed the view coasts at after the pointer lets go is measured over at least 16 ms of moves, as Win32 stamps
/// pointer events in steps of about 15.6 ms and two moves often share a timestamp.
/// </summary>
public class PanoramaDragVelocityTests
{
    [Fact]
    public void Release_MovesEverySixteenMilliseconds_IsDistancePerSecond()
    {
        var velocity = new PanoramaDragVelocity();
        velocity.Start(1000);
        velocity.Add(10, -5, 1016);
        velocity.Add(10, -5, 1032);
        velocity.Add(10, -5, 1048);

        var (yaw, pitch) = velocity.Release(1050);

        Assert.Equal(625, yaw, 6);
        Assert.Equal(-312.5, pitch, 6);
    }

    [Fact]
    public void Release_CoarseTimestamps_DoesNotSpike()
    {
        // 5° per move at a steady 5° per 7.8 ms (about 640°/s), stamped in 15.6 ms steps as Win32 does
        var velocity = new PanoramaDragVelocity();
        velocity.Start(1000);
        velocity.Add(5, 0, 1000);
        velocity.Add(5, 0, 1016);
        velocity.Add(5, 0, 1016);
        velocity.Add(5, 0, 1031);
        velocity.Add(5, 0, 1031);
        velocity.Add(5, 0, 1047);

        var (yaw, _) = velocity.Release(1047);

        // A single move over a 1 ms floor would read 5000°/s
        Assert.InRange(yaw, 400, 900);
    }

    [Fact]
    public void Release_LongAfterTheLastMove_IsZero()
    {
        var velocity = new PanoramaDragVelocity();
        velocity.Start(1000);
        velocity.Add(10, 10, 1016);
        velocity.Add(10, 10, 1032);

        Assert.Equal((0d, 0d), velocity.Release(1083));
    }

    [Fact]
    public void Release_PauseThenMove_MeasuresFromTheEndOfThePause()
    {
        // Held still for half a second, then flung: the pause is not averaged into the fling
        var velocity = new PanoramaDragVelocity();
        velocity.Start(1000);
        velocity.Add(1, 0, 1016);
        velocity.Add(10, 0, 1516);
        velocity.Add(10, 0, 1532);

        var (yaw, _) = velocity.Release(1532);

        Assert.InRange(yaw, 600, 700);
    }

    [Fact]
    public void Release_NoMoves_IsZero()
    {
        var velocity = new PanoramaDragVelocity();
        velocity.Start(1000);

        Assert.Equal((0d, 0d), velocity.Release(1010));
    }
}
