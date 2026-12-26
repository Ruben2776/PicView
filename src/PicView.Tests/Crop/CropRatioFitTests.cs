using PicView.Core.ImageTransformations;

namespace PicView.Tests.Crop;

/// <summary>
/// A locked crop resized by a handle keeps its ratio in whole image pixels: the edge the handle does not move stays
/// put, or the middle on an axis the handle does not touch, and it stops where the bounds leave no more room.
/// </summary>
public class CropRatioFitTests
{
    private static readonly PixelArea Origin = new(100, 100, 160, 90);
    private static readonly PixelArea Bounds = new(0, 0, 1000, 1000);

    [Fact]
    public void Fit_CornerGrown_KeepsTheOppositeCorner()
        => Assert.Equal(new PixelArea(100, 100, 320, 180),
            CropRatioFit.Fit(Origin, 320, 100, Bounds, 16, 9, CropHandle.Right | CropHandle.Bottom));

    [Fact]
    public void Fit_TopLeftShrunk_KeepsTheBottomRightCorner()
        => Assert.Equal(new PixelArea(228, 172, 32, 18),
            CropRatioFit.Fit(Origin, 32, 18, Bounds, 16, 9, CropHandle.Left | CropHandle.Top));

    [Fact]
    public void Fit_CornerMovedInwardSideways_ShrinksByTheAxisThatMoved()
        // 320×180 dragged 100 px left: width is the side that changed, 220 / 16 → 14 units
        => Assert.Equal(new PixelArea(100, 100, 224, 126),
            CropRatioFit.Fit(new PixelArea(100, 100, 320, 180), 220, 185, Bounds, 16, 9,
                CropHandle.Right | CropHandle.Bottom));

    [Fact]
    public void Fit_RightEdge_GrowsAroundTheVerticalMiddle()
        => Assert.Equal(new PixelArea(100, 55, 320, 180),
            CropRatioFit.Fit(Origin, 320, 90, Bounds, 16, 9, CropHandle.Right));

    [Fact]
    public void Fit_PastTheBounds_StopsAtTheSmallerRoom()
        => Assert.Equal(new PixelArea(100, 100, 400, 225),
            CropRatioFit.Fit(Origin, 2000, 2000, new PixelArea(0, 0, 500, 400), 16, 9,
                CropHandle.Right | CropHandle.Bottom));

    [Fact]
    public void Fit_EdgeHandleNearAnEdge_StopsWhereTheCenteredSideFits()
        => Assert.Equal(new PixelArea(100, 2, 224, 126),
            CropRatioFit.Fit(new PixelArea(100, 20, 160, 90), 800, 90, new PixelArea(0, 0, 1000, 200), 16, 9,
                CropHandle.Right));

    [Fact]
    public void Fit_DraggedPastTheOppositeEdge_KeepsOneUnit()
        => Assert.Equal(new PixelArea(100, 100, 16, 9),
            CropRatioFit.Fit(Origin, -50, -50, Bounds, 16, 9, CropHandle.Right | CropHandle.Bottom));

    [Fact]
    public void Fit_NoRoomForOneUnit_KeepsTheOrigin()
        => Assert.Equal(new PixelArea(0, 0, 16, 9),
            CropRatioFit.Fit(new PixelArea(0, 0, 16, 9), 20, 20, new PixelArea(0, 0, 10, 10), 16, 9,
                CropHandle.Right | CropHandle.Bottom));
}
