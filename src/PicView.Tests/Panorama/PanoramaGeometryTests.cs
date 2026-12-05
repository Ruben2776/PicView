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
    public void ScreenToSphere_RightOfView_ReadsPositiveLongitude()
    {
        // The right edge of the view shows a larger longitude than its middle, which the image lays to the right
        var camera = PanoramaCamera.FromDegrees(0, 0, 70);
        var center = PanoramaGeometry.ScreenToSphere(100, 100, 200, 200, camera);
        var right = PanoramaGeometry.ScreenToSphere(190, 100, 200, 200, camera);

        Assert.Equal(0, center.Longitude, 5);
        Assert.True(right.Longitude > 0, "The right of the view reads a positive longitude");
        Assert.Equal(0, right.Latitude, 5);
    }

    [Fact]
    public void ScreenToSphere_TopOfView_ReadsPositiveLatitude()
    {
        var camera = PanoramaCamera.FromDegrees(0, 0, 70);
        var up = PanoramaGeometry.ScreenToSphere(100, 10, 200, 200, camera);

        Assert.True(up.Latitude > 0, "The top of the view looks above the horizon");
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
