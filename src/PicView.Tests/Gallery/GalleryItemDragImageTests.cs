using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using PicView.Avalonia.DragAndDrop;

namespace PicView.Tests.Gallery;

/// <summary>The image that follows the pointer during a Gallery Item Drag.</summary>
[Collection("Sequential")]
public class GalleryItemDragImageTests
{
    // The longest side is 200 at most, a smaller image is never enlarged, and a scaled screen gets as many more pixels
    [AvaloniaTheory]
    [InlineData(400, 200, 1, 200, 100)]
    [InlineData(200, 400, 1, 100, 200)]
    [InlineData(80, 60, 1, 80, 60)]
    [InlineData(400, 200, 1.5, 300, 150)]
    [InlineData(4000, 3, 1, 200, 1)]
    public void Make_KeepsTheProportionsWithin200(int width, int height, double scaling, int expectedWidth,
        int expectedHeight)
    {
        var image = GalleryItemDrag.MakeImage(Filled(width, height, Colors.Red), new Point(0.5, 0.5), scaling);

        Assert.NotNull(image);
        Assert.Equal((expectedWidth, expectedHeight), (image.Width, image.Height));
        Assert.Equal(expectedWidth * expectedHeight * 4, image.Pixels.Length);
        Assert.Equal(scaling, image.Scaling);
    }

    // Wayland only takes a whole number of pixels for each unit
    [AvaloniaFact]
    public void Make_AtTwiceTheScaling_IsAMultipleOfTwo()
    {
        var image = GalleryItemDrag.MakeImage(Filled(333, 217, Colors.Red), default, 2)!;

        Assert.Equal((0, 0), (image.Width % 2, image.Height % 2));
    }

    [AvaloniaFact]
    public void Make_IsHeldWhereItWasGrabbed()
    {
        var image = GalleryItemDrag.MakeImage(Filled(400, 200, Colors.Red), new Point(0.25, 0.75), 1)!;

        Assert.Equal((50, 75), (image.HotSpotX, image.HotSpotY));
    }

    // Blue, green, red, alpha, with the colors multiplied by the alpha
    [AvaloniaFact]
    public void Make_IsSeeThrough()
    {
        var pixels = GalleryItemDrag.MakeImage(Filled(40, 20, Colors.Red), default, 1)!.Pixels;

        var middle = (10 * 40 + 20) * 4;
        Assert.Equal(0, pixels[middle]);
        Assert.Equal(0, pixels[middle + 1]);
        Assert.InRange(pixels[middle + 2], 177, 180);
        Assert.InRange(pixels[middle + 3], 177, 180);
    }

    private static RenderTargetBitmap Filled(int width, int height, Color color)
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        using var context = bitmap.CreateDrawingContext();
        context.FillRectangle(new SolidColorBrush(color), new Rect(0, 0, width, height));
        return bitmap;
    }
}
