using ImageMagick;
using PicView.Avalonia.Input;
using PicView.Avalonia.Panorama;
using PicView.Core.Availability;
using PicView.Core.ImageDecoding;
using PicView.Core.Keybindings;
using PicView.Core.Panorama;
using PicView.Core.ViewModels;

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
    public void TakesTheShapeOfAStitchedPanoramaForOne()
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
    public void LeavesAnythingButAWideTwoToOneAlone(uint width, uint height) =>
        Assert.Null(PanoramaDetector.TryDetect(width, height));

    [Fact]
    public void ReadsTheGeometryTheMetadataRecords()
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
    public void LeavesACylindricalPanoramaToTheFlatViewer()
    {
        const string cylindrical = """
            <GPano:UsePanoramaViewer>True</GPano:UsePanoramaViewer>
            <GPano:ProjectionType>cylindrical</GPano:ProjectionType>
            """;

        Assert.Null(PanoramaDetector.TryDetect(2048, 1024, cylindrical));
    }

    [Fact]
    public void LeavesAnImageTheMetadataDoesNotCallAPanoramaAlone()
    {
        const string notAPanorama = "<GPano:UsePanoramaViewer>False</GPano:UsePanoramaViewer>";

        // The shape still gives it away
        var info = PanoramaDetector.TryDetect(2048, 1024, notAPanorama);
        Assert.Equal(PanoramaSource.AspectRatio, info?.Source);
    }

    [Fact]
    public void IgnoresASphereSmallerThanTheImageItHolds()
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

public class PanoramaGeometryTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(360, 0)]
    [InlineData(-90, 270)]
    [InlineData(450, 90)]
    public void WrapsAHeadingIntoOneTurn(double degrees, double expected) =>
        Assert.Equal(expected, PanoramaGeometry.WrapDegrees(degrees), 6);

    [Fact]
    public void LooksIntoTheMiddleOfTheImageStraightAhead()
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
    public void TurningToTheRightReadsALongitudeToTheRight()
    {
        // The right edge of the view shows a larger longitude than its middle, which the image lays to the right
        var camera = PanoramaCamera.FromDegrees(0, 0, 70);
        var centre = PanoramaGeometry.ScreenToSphere(100, 100, 200, 200, camera);
        var right = PanoramaGeometry.ScreenToSphere(190, 100, 200, 200, camera);

        Assert.Equal(0, centre.Longitude, 5);
        Assert.True(right.Longitude > 0, "The right of the view reads a positive longitude");
        Assert.Equal(0, right.Latitude, 5);
    }

    [Fact]
    public void TurningUpRaisesTheLatitude()
    {
        var camera = PanoramaCamera.FromDegrees(0, 0, 70);
        var up = PanoramaGeometry.ScreenToSphere(100, 10, 200, 200, camera);

        Assert.True(up.Latitude > 0, "The top of the view looks above the horizon");
    }

    [Fact]
    public void KeepsTheHorizontalFieldOfViewOnAWiderView()
    {
        const double vertical = 2 * 29.3577; // 90° across at 16:9

        var computed = PanoramaGeometry.VerticalFovForHorizontal(90, 16d / 9d);

        Assert.Equal(58.7155, computed, 2);
        Assert.True(computed < 90);
        Assert.True(vertical > 0);
    }

    [Fact]
    public void ClampsWhatTheViewerAllows()
    {
        Assert.Equal(PanoramaGeometry.MinVerticalFov, PanoramaGeometry.ClampVerticalFov(1));
        Assert.Equal(PanoramaGeometry.MaxVerticalFov, PanoramaGeometry.ClampVerticalFov(170));
        Assert.Equal(PanoramaGeometry.MaxPitchDegrees, PanoramaGeometry.ClampPitch(120));
        Assert.Equal(-PanoramaGeometry.MaxPitchDegrees, PanoramaGeometry.ClampPitch(-120));
    }
}

public class PanoramaRendererTests
{
    /// <summary>A panorama whose every column has its own grey, so the column shown can be read back.</summary>
    private static byte[] Columns(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = ((y * width) + x) * 4;
                var grey = (byte)(x * 30);
                pixels[offset] = grey;
                pixels[offset + 1] = grey;
                pixels[offset + 2] = grey;
                pixels[offset + 3] = 0xFF;
            }
        }

        return pixels;
    }

    [Fact]
    public void DrawsTheMiddleOfTheImageStraightAhead()
    {
        const int width = 8;
        const int height = 4;
        var source = Columns(width, height);
        var destination = new byte[32 * 32 * 4];
        var mapping = new PanoramaMapping(width, height, width, height, 0, 0);

        var rendered = PanoramaRenderer.Render(source, mapping,
            PanoramaCamera.FromDegrees(0, 0, 70), destination, 32, 32);

        Assert.True(rendered);
        var centre = ((16 * 32) + 16) * 4;
        Assert.Equal(4 * 30, destination[centre]);
        Assert.Equal(0xFF, destination[centre + 3]);
    }

    [Fact]
    public void JoinsTheEdgesWhenTheImageCoversTheWholeSphere()
    {
        const int width = 8;
        const int height = 4;
        var source = Columns(width, height);
        var destination = new byte[32 * 32 * 4];
        var mapping = new PanoramaMapping(width, height, width, height, 0, 0);

        PanoramaRenderer.Render(source, mapping, PanoramaCamera.FromDegrees(180, 0, 70), destination, 32, 32);

        var centre = ((16 * 32) + 16) * 4;
        // Half a turn lands on the seam, where the first and last column meet: column 0, not a black gap
        Assert.Equal(0, destination[centre]);
        Assert.Equal(0xFF, destination[centre + 3]);
    }

    [Fact]
    public void FillsEveryPixelOfAFullSphere()
    {
        const int width = 8;
        const int height = 4;
        var source = Columns(width, height);
        var destination = new byte[32 * 32 * 4];
        var mapping = new PanoramaMapping(width, height, width, height, 0, 0);

        PanoramaRenderer.Render(source, mapping, PanoramaCamera.FromDegrees(33, 10, 70), destination, 32, 32);

        for (var i = 3; i < destination.Length; i += 4)
        {
            Assert.Equal(0xFF, destination[i]);
        }
    }

    [Fact]
    public void RefusesBuffersThatDoNotFit()
    {
        var mapping = new PanoramaMapping(8, 4, 8, 4, 0, 0);

        Assert.False(PanoramaRenderer.Render(new byte[8], mapping,
            PanoramaCamera.FromDegrees(0, 0, 70), new byte[32 * 32 * 4], 32, 32));
        Assert.False(PanoramaRenderer.Render(new byte[8 * 4 * 4], mapping,
            PanoramaCamera.FromDegrees(0, 0, 70), new byte[8], 32, 32));
    }
}

public class PanoramaImageSourceTests
{
    private static string WritePhoto(uint width, uint height, MagickColor color)
    {
        var path = Path.Combine(Path.GetTempPath(), $"picview-panorama-{Guid.NewGuid():N}.jpg");
        using var image = new MagickImage(color, width, height);
        image.Format = MagickFormat.Jpeg;
        image.Quality = 85;
        image.Write(path);
        return path;
    }

    [Fact]
    public void ReadsAStitchedPhotoIntoAPanorama()
    {
        var path = WritePhoto(2048, 1024, MagickColors.MediumSeaGreen);
        try
        {
            var info = PanoramaDetector.TryDetect(2048, 1024);
            Assert.NotNull(info);

            using var source = PanoramaImageSource.Load(info, new FileInfo(path));

            Assert.NotNull(source);
            Assert.Equal(2048, source.Mapping.ImageWidth);
            Assert.Equal(1024, source.Mapping.ImageHeight);
            Assert.Equal(2048 * 1024 * 4, source.Pixels.Length);
            Assert.True(source.Mapping.WrapsHorizontally);

            // Every pixel is opaque BGRA of the flat colour the photo was written with
            Assert.Equal(0xFF, source.Pixels[3]);
            for (var i = 4; i < source.Pixels.Length; i += 4)
            {
                Assert.Equal(source.Pixels[0], source.Pixels[i]);
                Assert.Equal(0xFF, source.Pixels[i + 3]);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ScalesDownASphereWiderThanItKeeps()
    {
        var path = WritePhoto(5000, 2500, MagickColors.SlateBlue);
        try
        {
            var info = PanoramaDetector.TryDetect(5000, 2500);
            Assert.NotNull(info);

            using var source = PanoramaImageSource.Load(info, new FileInfo(path));

            Assert.NotNull(source);
            Assert.Equal(4096, source.Mapping.ImageWidth);
            Assert.Equal(2048, source.Mapping.ImageHeight);
            Assert.Equal(4096u, source.Info.FullWidth);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MissingFileIsLeftToTheFlatViewer() =>
        Assert.Null(PanoramaImageSource.Load(
            new PanoramaInfo
            {
                Source = PanoramaSource.AspectRatio,
                Width = 2048,
                Height = 1024,
                FullWidth = 2048,
                FullHeight = 1024
            },
            new FileInfo(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.jpg"))));

    [Fact]
    public void DisposingClearsThePixels()
    {
        var path = WritePhoto(2048, 1024, MagickColors.Black);
        try
        {
            var info = PanoramaDetector.TryDetect(2048, 1024);
            Assert.NotNull(info);

            var source = PanoramaImageSource.Load(info, new FileInfo(path));
            Assert.NotNull(source);
            source.Dispose();

            Assert.All(source.Pixels, value => Assert.Equal(0, value));
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class PanoramaAvailabilityTests
{
    private static AvailabilityInputs Shown(bool isPanorama, ImageType type = ImageType.Bitmap) =>
        new()
        {
            FilePath = "a.jpg",
            HasImage = true,
            ImageType = type,
            ViewKind = TabViewKind.ImageViewer,
            IsPanorama = isPanorama
        };

    [Fact]
    public void APanoramaCanBeOpened()
    {
        Assert.True(ActionRules.Answer(ActionRule.CanPanorama, Shown(isPanorama: true)));
        Assert.Equal(ActionRule.CanPanorama, ActionRules.RuleOf(Actions.Panorama));
    }

    [Fact]
    public void AnOrdinaryImageCannot()
    {
        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, Shown(isPanorama: false)));
        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, Shown(isPanorama: true, ImageType.AnimatedGif)));
    }

    [Fact]
    public void ComparingOrCroppingCannot()
    {
        var comparing = Shown(isPanorama: true) with { IsShowingPair = true };
        var cropping = Shown(isPanorama: true) with { ViewKind = TabViewKind.Crop };
        var gallery = Shown(isPanorama: true) with { IsGalleryExpanded = true };

        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, comparing));
        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, cropping));
        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, gallery));
    }

    [Fact]
    public void TheSphereIsAnInputModeOfItsOwn()
    {
        var state = new InputModeState(IsPanoramaActive: true);

        Assert.Equal(InputMode.Panorama, state.Resolve());
        Assert.True(InputMode.Panorama.IsBlocking());

        // The Action that closes it and the Window Actions still run; the picture's own do not
        Assert.True(InputMode.Panorama.Allows(Actions.Panorama));
        Assert.True(InputMode.Panorama.Allows(Actions.SettingsWindow));
        Assert.False(InputMode.Panorama.Allows(Actions.ZoomIn));
        Assert.False(InputMode.Panorama.Allows(Actions.Next));
    }

    [Fact]
    public void ADialogOrACropOutranksTheSphere()
    {
        Assert.Equal(InputMode.Dialog, new InputModeState(IsDialogOpen: true, IsPanoramaActive: true).Resolve());
        Assert.Equal(InputMode.Crop, new InputModeState(IsCropping: true, IsPanoramaActive: true).Resolve());
    }
}
public class PanoramaAutoOpenTests
{
    private static PanoramaInfo Shape(uint width, uint height) => new()
    {
        Source = PanoramaSource.AspectRatio,
        Width = width,
        Height = height,
        FullWidth = width,
        FullHeight = height
    };

    [Fact]
    public void OpensATwoToOnePictureWhenTheSettingIsOn()
    {
        Assert.True(PanoramaAutoOpen.ShouldOpen(Shape(4096, 2048), true));
    }

    [Fact]
    public void LeavesEveryPictureAloneWhenTheSettingIsOff()
    {
        Assert.False(PanoramaAutoOpen.ShouldOpen(Shape(4096, 2048), false));
    }

    [Fact]
    public void LeavesAPictureThatIsNotAPanoramaAlone()
    {
        Assert.False(PanoramaAutoOpen.ShouldOpen(null, true));
    }

    [Theory]
    [InlineData(2000u, 1000u, true)]
    [InlineData(4000u, 2000u, true)]
    [InlineData(10000u, 5000u, true)]
    [InlineData(4096u, 2048u, true)]
    [InlineData(3960u, 2000u, true)]
    [InlineData(4100u, 2000u, true)]
    [InlineData(3840u, 2160u, false)]
    [InlineData(3000u, 2000u, false)]
    [InlineData(5000u, 1000u, false)]
    [InlineData(2048u, 2048u, false)]
    public void OnlyTakesTheShapeOfAPanoramaForOne(uint width, uint height, bool expected)
    {
        Assert.Equal(expected, PanoramaAutoOpen.ShouldOpen(Shape(width, height), true));
    }

    [Fact]
    public void TrustsMetadataThatDeclaresAPanoramaWhateverItsShape()
    {
        var info = new PanoramaInfo
        {
            Source = PanoramaSource.XmpMetadata,
            Width = 3000,
            Height = 1500,
            FullWidth = 4000,
            FullHeight = 2000,
            CropLeft = 1000
        };

        Assert.True(PanoramaAutoOpen.ShouldOpen(info, true));
    }
}
