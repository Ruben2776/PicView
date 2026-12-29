using Avalonia;
using PicView.Avalonia.Gallery;

namespace PicView.Tests.Gallery;

public class GalleryGlideTests
{
    [Fact]
    public void AtRelease_SteadyDrag_IsItsSpeed()
    {
        var speed = SteadyDrag();

        Assert.Equal(new Vector(1000, 0), speed.AtRelease(20));
    }

    [Fact]
    public void AtRelease_HeldStill_IsZero()
    {
        var speed = SteadyDrag();

        Assert.Equal(default, speed.AtRelease(61));
    }

    [Fact]
    public void AtRelease_WithinTheHold_KeepsItsSpeed()
    {
        var speed = SteadyDrag();

        Assert.Equal(new Vector(1000, 0), speed.AtRelease(60));
    }

    [Fact]
    public void AtRelease_HeldThenFlicked_CountsOnlyTheFlick()
    {
        var speed = Drag((0, 0), (0, 500), (5, 510), (10, 520));

        Assert.Equal(new Vector(500, 0), speed.AtRelease(520));
    }

    [Fact]
    public void AtRelease_NoTimePassed_IsZero()
    {
        var speed = Drag((0, 5), (30, 5));

        Assert.Equal(default, speed.AtRelease(5));
    }

    [Fact]
    public void AtRelease_TooSlow_IsZero()
    {
        var speed = Drag((0, 0), (1, 40));

        Assert.Equal(default, speed.AtRelease(40));
    }

    [Fact]
    public void AtRelease_VeryFast_IsCapped()
    {
        var speed = Drag((0, 0), (100, 10));

        Assert.Equal(new Vector(8000, 0), speed.AtRelease(10));
    }

    [Fact]
    public void AtRelease_VeryFastDiagonal_CapsTheLengthAndKeepsTheDirection()
    {
        var speed = new GalleryDragSpeed();
        speed.Restart(new Point(0, 0), 0);
        speed.Add(new Point(-300, 400), 10);

        var result = speed.AtRelease(10);

        Assert.Equal(-4800, result.X, 0.001);
        Assert.Equal(6400, result.Y, 0.001);
    }

    [Fact]
    public void AtRelease_StampedBeforeTheNewestSample_KeepsItsSpeed()
    {
        var speed = SteadyDrag();

        Assert.Equal(new Vector(1000, 0), speed.AtRelease(19));
    }

    [Fact]
    public void AtRelease_SamplesOutOfOrder_IsZero()
    {
        var speed = Drag((0, 30), (10, 20));

        Assert.Equal(default, speed.AtRelease(20));
    }

    [Fact]
    public void AtRelease_MoreSamplesThanAreKept_UsesTheNewest()
    {
        var speed = new GalleryDragSpeed();
        speed.Restart(default, 0);
        for (var i = 1; i <= 30; i++)
        {
            speed.Add(new Point(i, 0), (ulong)i);
        }

        for (var i = 31; i <= 50; i++)
        {
            speed.Add(new Point(30 + (i - 30) * 2, 0), (ulong)i);
        }

        Assert.Equal(new Vector(2000, 0), speed.AtRelease(50));
    }

    // Windows times the moves in steps of about 16 ms, however often the mouse reports
    [Theory]
    [InlineData(8000)]
    [InlineData(125)]
    public void AtRelease_TimesThatStep_IsTheSpeedAtEveryPollingRate(int movesPerSecond)
    {
        const double pixelsPerSecond = 1500;
        const int step = 16;
        const int milliseconds = 400;
        var speed = new GalleryDragSpeed();
        speed.Restart(default, 0);
        ulong timestamp = 0;
        for (var i = 1; i <= milliseconds * movesPerSecond / 1000; i++)
        {
            timestamp = (ulong)(i * 1000 / movesPerSecond / step * step);
            speed.Add(new Point(i * pixelsPerSecond / movesPerSecond, 0), timestamp);
        }

        var result = speed.AtRelease(timestamp);

        Assert.Equal(pixelsPerSecond, result.X, pixelsPerSecond * 0.2);
        Assert.Equal(0, result.Y);
    }

    [Fact]
    public void Restart_ForgetsTheLastDrag()
    {
        var speed = SteadyDrag();

        speed.Restart(new Point(500, 0), 30);

        Assert.Equal(default, speed.AtRelease(30));
    }

    [Theory]
    [InlineData(1000, 527.1)]
    [InlineData(-1000, -527.1)]
    public void DistanceAt_AddsUpTheSlowingSpeed(double speed, double expected)
    {
        var glide = new GalleryGlide(new Vector(speed, 0));

        Assert.Equal(default, glide.DistanceAt(0));
        Assert.Equal(expected, glide.DistanceAt(10).X, 0.1);
    }

    [Fact]
    public void IsOverAt_IsTrueOnceTheGlideHasAllButStopped()
    {
        var glide = new GalleryGlide(new Vector(1000, 0));

        Assert.False(glide.IsOverAt(2.0));
        Assert.True(glide.IsOverAt(2.1));
    }

    private static GalleryDragSpeed SteadyDrag() => Drag((0, 0), (10, 10), (20, 20));

    private static GalleryDragSpeed Drag(params (double X, ulong Timestamp)[] samples)
    {
        var speed = new GalleryDragSpeed();
        speed.Restart(new Point(samples[0].X, 0), samples[0].Timestamp);
        foreach (var (x, timestamp) in samples[1..])
        {
            speed.Add(new Point(x, 0), timestamp);
        }

        return speed;
    }
}
