using PicView.Core.Panorama;

namespace PicView.Tests.Panorama;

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
    public void Render_ZeroYaw_DrawsImageCenter()
    {
        const int width = 8;
        const int height = 4;
        var source = Columns(width, height);
        var destination = new byte[32 * 32 * 4];
        var mapping = new PanoramaMapping(width, height, width, height, 0, 0);

        var rendered = PanoramaRenderer.Render(source, mapping,
            PanoramaCamera.FromDegrees(0, 0, 70), destination, 32, 32);

        Assert.True(rendered);
        var center = ((16 * 32) + 16) * 4;
        Assert.Equal(4 * 30, destination[center]);
        Assert.Equal(0xFF, destination[center + 3]);
    }

    [Fact]
    public void Render_FullSphereHalfTurn_JoinsEdges()
    {
        const int width = 8;
        const int height = 4;
        var source = Columns(width, height);
        var destination = new byte[32 * 32 * 4];
        var mapping = new PanoramaMapping(width, height, width, height, 0, 0);

        PanoramaRenderer.Render(source, mapping, PanoramaCamera.FromDegrees(180, 0, 70), destination, 32, 32);

        var center = ((16 * 32) + 16) * 4;
        // Half a turn lands on the seam, where the first and last column meet: column 0, not a black gap
        Assert.Equal(0, destination[center]);
        Assert.Equal(0xFF, destination[center + 3]);
    }

    [Fact]
    public void Render_FullSphere_FillsEveryPixel()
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
    public void Render_BuffersTooSmall_ReturnsFalse()
    {
        var mapping = new PanoramaMapping(8, 4, 8, 4, 0, 0);

        Assert.False(PanoramaRenderer.Render(new byte[8], mapping,
            PanoramaCamera.FromDegrees(0, 0, 70), new byte[32 * 32 * 4], 32, 32));
        Assert.False(PanoramaRenderer.Render(new byte[8 * 4 * 4], mapping,
            PanoramaCamera.FromDegrees(0, 0, 70), new byte[8], 32, 32));
    }
}
