using PicView.Core.DragAndDrop;
using PicView.Core.MacOS.DragAndDrop;

namespace PicView.Tests.PlatformTests;

/// <summary>
/// Where macOS shows the image of a Gallery Item Drag. The drag itself needs a Mac and a mouse button held down.
/// </summary>
public class AppKitDragTests
{
    // In points, which a Retina screen has two pixels for, and counted from the top as Avalonia's view does
    [Fact]
    public void FrameOf_OnARetinaScreen_HasThePointerWhereTheImageIsHeld()
    {
        var image = new DragImage([], 200, 100, 40, 20, 2);

        var frame = AppKitDrag.FrameOf(300, 200, image);

        Assert.Equal((280, 190, 100, 50), (frame.X, frame.Y, frame.Width, frame.Height));
    }

    // The file's icon, held in its middle
    [Fact]
    public void FrameOf_WithoutAnImage_IsAnIconAroundThePointer()
    {
        var frame = AppKitDrag.FrameOf(300, 200, null);

        Assert.Equal((268, 168, 64, 64), (frame.X, frame.Y, frame.Width, frame.Height));
    }
}
