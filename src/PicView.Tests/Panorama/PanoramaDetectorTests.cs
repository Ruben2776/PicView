using PicView.Core.Panorama;

namespace PicView.Tests.Panorama;

public class PanoramaDetectorTests
{
    private const string GpanoCrop = """
        <rdf:Description rdf:about="" xmlns:GPano="http://ns.google.com/photos/1.0/panorama/">
          <GPano:UsePanoramaViewer>True</GPano:UsePanoramaViewer>
          <GPano:ProjectionType>equirectangular</GPano:ProjectionType>
          <GPano:FullPanoWidthPixels>4000</GPano:FullPanoWidthPixels>
          <GPano:FullPanoHeightPixels>2000</GPano:FullPanoHeightPixels>
          <GPano:CroppedAreaLeftPixels>500</GPano:CroppedAreaLeftPixels>
          <GPano:CroppedAreaTopPixels>0</GPano:CroppedAreaTopPixels>
          <GPano:PoseHeadingDegrees>90</GPano:PoseHeadingDegrees>
          <GPano:PosePitchDegrees>5</GPano:PosePitchDegrees>
          <GPano:InitialHorizontalFovDegrees>110</GPano:InitialHorizontalFovDegrees>
        </rdf:Description>
        """;

    [Fact]
    public void TryDetect_WideTwoToOneNoXmp_IsAspectRatio()
    {
        var info = PanoramaDetector.TryDetect(4096, 2048);

        Assert.NotNull(info);
        Assert.Equal(PanoramaSource.AspectRatio, info.Source);
        Assert.Equal(4096u, info.FullWidth);
        Assert.True(info.WrapsHorizontally);
        Assert.True(info.WrapsVertically);
    }

    [Theory]
    [InlineData(4000, 3000)]
    [InlineData(1920, 2560)]
    [InlineData(300, 150)]
    [InlineData(1000, 500)]
    public void TryDetect_NotWideTwoToOne_ReturnsNull(uint width, uint height) =>
        Assert.Null(PanoramaDetector.TryDetect(width, height));

    [Fact]
    public void TryDetect_CroppedGPanoPacket_ReadsGeometry()
    {
        var info = PanoramaDetector.TryDetect(2000, 1000, GpanoCrop);

        Assert.NotNull(info);
        Assert.Equal(PanoramaSource.XmpMetadata, info.Source);
        Assert.Equal(4000u, info.FullWidth);
        Assert.Equal(2000u, info.FullHeight);
        Assert.Equal(500u, info.CropLeft);
        Assert.Equal(0u, info.CropTop);
        Assert.Equal(90, info.PoseHeading);
        Assert.Equal(5, info.PosePitch);
        Assert.Equal(110, info.InitialHorizontalFov);

        // Half of the sphere both ways, so its edges stop instead of joining up
        Assert.False(info.WrapsHorizontally);
        Assert.False(info.WrapsVertically);
    }

    [Fact]
    public void TryDetect_CylindricalProjection_ReturnsNull()
    {
        const string cylindrical = """
            <GPano:UsePanoramaViewer>True</GPano:UsePanoramaViewer>
            <GPano:ProjectionType>cylindrical</GPano:ProjectionType>
            """;

        Assert.Null(PanoramaDetector.TryDetect(2048, 1024, cylindrical));
    }

    [Fact]
    public void TryDetect_ProjectionTypeEquirectangularOnly_IsXmpMetadata()
    {
        const string packet = "<GPano:ProjectionType>equirectangular</GPano:ProjectionType>";

        var info = PanoramaDetector.TryDetect(2000, 1000, packet);

        Assert.Equal(PanoramaSource.XmpMetadata, info?.Source);
    }

    [Fact]
    public void TryDetect_UsePanoramaViewerWithoutProjection_IsXmpMetadata()
    {
        const string packet = "<GPano:UsePanoramaViewer>True</GPano:UsePanoramaViewer>";

        var info = PanoramaDetector.TryDetect(3000, 1000, packet);

        Assert.Equal(PanoramaSource.XmpMetadata, info?.Source);
    }

    [Fact]
    public void TryDetect_CylindricalWithoutUsePanoramaViewer_ReturnsNull()
    {
        const string packet = "<GPano:ProjectionType>cylindrical</GPano:ProjectionType>";

        Assert.Null(PanoramaDetector.TryDetect(2000, 1000, packet));
    }

    [Fact]
    public void TryDetect_MetadataNotAPanorama_ReturnsNull()
    {
        const string notAPanorama = "<GPano:UsePanoramaViewer>False</GPano:UsePanoramaViewer>";

        // The shape still gives it away
        var info = PanoramaDetector.TryDetect(2048, 1024, notAPanorama);
        Assert.Equal(PanoramaSource.AspectRatio, info?.Source);
    }

    [Fact]
    public void TryDetect_SphereSmallerThanImage_UsesImageSize()
    {
        const string small = """
            <GPano:UsePanoramaViewer>True</GPano:UsePanoramaViewer>
            <GPano:FullPanoWidthPixels>1000</GPano:FullPanoWidthPixels>
            <GPano:FullPanoHeightPixels>500</GPano:FullPanoHeightPixels>
            <GPano:CroppedAreaLeftPixels>40</GPano:CroppedAreaLeftPixels>
            """;

        var info = PanoramaDetector.TryDetect(2048, 1024, small);

        Assert.NotNull(info);
        Assert.Equal(2048u, info.FullWidth);
        Assert.Equal(0u, info.CropLeft);
        Assert.True(info.WrapsHorizontally);
    }
}
