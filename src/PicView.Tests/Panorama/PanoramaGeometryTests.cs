using PicView.Core.Panorama;

namespace PicView.Tests.Panorama;

public class PanoramaGeometryTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(360, 0)]
    [InlineData(-90, 270)]
    [InlineData(450, 90)]
    public void WrapDegrees_AnyHeading_WrapsIntoOneTurn(double degrees, double expected) =>
        Assert.Equal(expected, PanoramaGeometry.WrapDegrees(degrees), 6);

    [Fact]
    public void Basis_ZeroYawAndPitch_LooksStraightAhead()
    {
        var camera = PanoramaCamera.FromDegrees(0, 0, PanoramaGeometry.DefaultVerticalFov);
        var (forward, right, up) = PanoramaGeometry.Basis(camera);

        Assert.Equal(0, forward.X, 5);
        Assert.Equal(0, forward.Y, 5);
        Assert.Equal(1, forward.Z, 5);
        Assert.Equal(1, right.X, 5);
        Assert.Equal(1, up.Y, 5);
    }

    [Fact]
    public void VerticalFovForHorizontal_WiderView_NarrowsVerticalFov()
    {
        const double vertical = 2 * 29.3577; // 90° across at 16:9

        var computed = PanoramaGeometry.VerticalFovForHorizontal(90, 16d / 9d);

        Assert.Equal(58.7155, computed, 2);
        Assert.True(computed < 90);
        Assert.True(vertical > 0);
    }

    [Fact]
    public void Clamp_OutOfRangeValues_StaysWithinLimits()
    {
        Assert.Equal(PanoramaGeometry.MinVerticalFov, PanoramaGeometry.ClampVerticalFov(1));
        Assert.Equal(PanoramaGeometry.MaxVerticalFov, PanoramaGeometry.ClampVerticalFov(170));
        Assert.Equal(PanoramaGeometry.MaxPitchDegrees, PanoramaGeometry.ClampPitch(120));
        Assert.Equal(-PanoramaGeometry.MaxPitchDegrees, PanoramaGeometry.ClampPitch(-120));
    }
}
