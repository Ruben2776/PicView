using System.Text;
using ImageMagick;
using PicView.Core.ImageTransformations;
using PicView.Core.Svg;
using Orientation = PicView.Core.ImageTransformations.Orientation;

namespace PicView.Tests.Svg;

/// <summary>
/// Renders what <see cref="SvgRewriter"/> writes with ImageMagick and checks it against the original's pixels, turned,
/// mirrored and resized the way the save module does for any other image.
/// </summary>
public class SvgRewriterRenderTests
{
    // Four corners of different colors on a white background, so every orientation differs
    private const string Corners = "<rect width='20' height='20' fill='#f00'/>" +
                                   "<rect x='80' width='20' height='20' fill='#0f0'/>" +
                                   "<rect y='30' width='20' height='20' fill='#00f'/>" +
                                   "<rect x='80' y='30' width='20' height='20' fill='#000'/>";

    private const string Plain = $"<rect width='100' height='50' fill='#fff'/>{Corners}";
    private const string Percent = $"<rect width='100%' height='100%' fill='#fff'/>{Corners}";

    // Shares of the width and height to compare at, away from every edge of the cases: enlarged pixels blur there
    private static readonly double[] Samples = [0.06, 0.35, 0.65, 0.94];

    private static string Svg(string root, string body) =>
        $"<svg xmlns='http://www.w3.org/2000/svg' {root}>{body}</svg>";

    public static TheoryData<string, string, int, bool> Cases()
    {
        var cases = new TheoryData<string, string, int, bool>();
        foreach (var (root, body) in new[]
                 {
                     ("width='100' height='50'", Plain),
                     ("viewBox='0 0 100 50'", Plain),
                     ("width='200' height='100' viewBox='0 0 100 50'", Plain),
                     ("width='100' height='50' viewBox='0 0 100 50'", Percent),
                     // An origin of its own
                     ("width='100' height='50' viewBox='10 10 90 45'", Plain),
                     // Margins above and below, at the top, and a drawing stretched to its size
                     ("width='100' height='100' viewBox='0 0 100 50'", Plain),
                     ("width='100' height='100' viewBox='0 0 100 50' preserveAspectRatio='xMinYMin'", Plain),
                     ("width='100' height='100' viewBox='0 0 100 50' preserveAspectRatio='none'", Plain)
                 })
        {
            for (var quarterTurns = 0; quarterTurns < 4; quarterTurns++)
            {
                cases.Add(root, body, quarterTurns, false);
                cases.Add(root, body, quarterTurns, true);
            }
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TryRewrite_Oriented_RendersAsTheTurnedPixels(string root, string body, int quarterTurns, bool isFlipped)
    {
        AssertRendersAsRaster(Svg(root, body), new Orientation(quarterTurns, isFlipped), 0, 0, false);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TryRewrite_OrientedAndResized_RendersAsTheResizedPixels(string root, string body, int quarterTurns,
        bool isFlipped)
    {
        var orientation = new Orientation(quarterTurns, isFlipped);

        AssertRendersAsRaster(Svg(root, body), orientation, 300, 0, false);
        AssertRendersAsRaster(Svg(root, body), orientation, 0, 300, false);
        AssertRendersAsRaster(Svg(root, body), orientation, 260, 260, true);
    }

    private static void AssertRendersAsRaster(string svg, Orientation orientation, uint width, uint height,
        bool ignoreAspectRatio)
    {
        Assert.True(SvgRewriter.TryRewrite(Encoding.UTF8.GetBytes(svg), orientation, width, height, ignoreAspectRatio,
            gzip: false, out var written));
        using var actual = Render(written);

        using var expected = Render(Encoding.UTF8.GetBytes(svg));
        expected.Rotate(orientation.Degrees);
        if (orientation.IsFlipped)
        {
            expected.Flop();
        }

        if (width > 0 || height > 0)
        {
            expected.Resize(new MagickGeometry(width, height)
            {
                IgnoreAspectRatio = ignoreAspectRatio && width > 0 && height > 0
            });
        }

        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
        using var expectedPixels = expected.GetPixels();
        using var actualPixels = actual.GetPixels();
        foreach (var x in Samples)
        {
            foreach (var y in Samples)
            {
                var px = (int)(expected.Width * x);
                var py = (int)(expected.Height * y);
                Assert.True(IsClose(expectedPixels, actualPixels, px, py),
                    $"{px},{py} of {expected.Width}x{expected.Height} is {actualPixels.GetPixel(px, py).ToColor()}, " +
                    $"not {expectedPixels.GetPixel(px, py).ToColor()}, in {Encoding.UTF8.GetString(written)}");
            }
        }
    }

    private static bool IsClose(IPixelCollection<byte> expected, IPixelCollection<byte> actual, int x, int y)
    {
        var a = expected.GetPixel(x, y).ToColor()!;
        var b = actual.GetPixel(x, y).ToColor()!;
        return Math.Abs(a.R - b.R) < 40 && Math.Abs(a.G - b.G) < 40 && Math.Abs(a.B - b.B) < 40;
    }

    // Gray where the SVG draws nothing, so a missing background shows
    private static MagickImage Render(byte[] svg)
    {
        var image = new MagickImage(svg, new MagickReadSettings
        {
            Format = MagickFormat.Svg, BackgroundColor = MagickColors.Gray
        });
        image.Alpha(AlphaAction.Remove);
        return image;
    }
}
