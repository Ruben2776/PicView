using PicView.Core.ImageTransformations;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;

namespace PicView.Tests.Crop;

/// <summary>
/// Moving or resizing the selection keeps it in the part of the image the view shows, which is the whole image
/// until the crop is zoomed in (ADR-0027).
/// </summary>
public class CropSelectionBoundsTests
{
    [Theory]
    [InlineData(500, 500, 300, 200)]
    [InlineData(-500, -500, 100, 50)]
    public void DragSelection_MovingStopsAtTheVisibleEdges(int dx, int dy, int x, int y)
    {
        using var zoom = new TabZoom();
        using var crop = new CropViewModel(zoom, 1000, 750);
        crop.SetSelection(150, 100, 100, 50);

        crop.DragSelection(crop.ShownSelection, CropHandle.None, dx, dy, (100, 50, 300, 200));

        Assert.Equal(new PixelArea(x, y, 100, 50), crop.SourceSelection);
    }

    [Theory]
    [InlineData(600, 0, 100, 50, 300, 50, 100, 50)] // Fits after moving
    [InlineData(0, 0, 1000, 750, 100, 50, 300, 200)] // Surrounds the view
    [InlineData(0, 60, 350, 100, 100, 60, 250, 100)] // Right edge in view
    [InlineData(500, 60, 400, 100, 100, 60, 300, 100)] // Entirely outside
    public void KeepSelectionInView_AfterZoom_MovesOrCutsEachAxis(int x, int y, int width, int height,
        int expectedX, int expectedY, int expectedWidth, int expectedHeight)
    {
        using var zoom = new TabZoom();
        using var crop = new CropViewModel(zoom, 1000, 750);
        crop.SetSelection(x, y, width, height);

        Assert.True(crop.KeepSelectionInView((100, 50, 300, 200)));

        Assert.Equal(new PixelArea(expectedX, expectedY, (uint)expectedWidth, (uint)expectedHeight), crop.SourceSelection);
    }

    [Theory]
    [InlineData(1, 301, 213, 99, 74)]
    [InlineData(0.25, 1202, 850, 399, 300)]
    public void KeepSelectionInView_FractionalView_SelectsOnlyWholePixels(double fitScale, int x, int y, int w, int h)
    {
        using var zoom = new TabZoom();
        zoom.SetFitScale(fitScale);
        using var crop = new CropViewModel(zoom, 2000, 1500);

        crop.KeepSelectionInView((300.3, 212.5, 100, 75));

        Assert.Equal(new PixelArea(x, y, (uint)w, (uint)h), crop.SourceSelection);
    }

    [Fact]
    public void KeepSelectionInView_ExactFitAtFractionalScale_LeavesTheSelectionAlone()
    {
        using var zoom = new TabZoom();
        zoom.SetFitScale(0.3);
        using var crop = new CropViewModel(zoom, 400, 300);
        crop.SetSelection(0.6, 0, 15, 15);

        Assert.False(crop.KeepSelectionInView((0.6, 0, 15, 15)));

        Assert.Equal(new PixelArea(2, 0, 50, 50), crop.SourceSelection);
    }

    [Fact]
    public void KeepSelectionInView_LessThanOnePixelVisible_KeepsOnePixel()
    {
        using var zoom = new TabZoom();
        using var crop = new CropViewModel(zoom, 1000, 750);

        crop.KeepSelectionInView((0.2, 0.2, 0.5, 0.5));

        Assert.Equal(new PixelArea(0, 0, 1, 1), crop.SourceSelection);
    }

    [Theory]
    [InlineData(50, 0, 50, 60)]
    [InlineData(-50, -60, 0, 50)]
    [InlineData(900, 840, 400, 150)]
    public void DragSelection_WiderThanTheView_MovesWithinTheImageOnThatAxis(int dx, int dy, int x, int y)
    {
        using var zoom = new TabZoom();
        using var crop = new CropViewModel(zoom, 1000, 750);
        crop.SetSelection(0, 60, 600, 100);

        crop.DragSelection(crop.ShownSelection, CropHandle.None, dx, dy, (100, 50, 300, 200));

        Assert.Equal(new PixelArea(x, y, 600, 100), crop.SourceSelection);
    }

    [Theory]
    [InlineData(CropHandle.Left, 100, 100, 150, 50)]
    [InlineData(CropHandle.Right, 150, 100, 250, 50)]
    [InlineData(CropHandle.Top, 150, 50, 100, 100)]
    [InlineData(CropHandle.Bottom, 150, 100, 100, 150)]
    [InlineData(CropHandle.Left | CropHandle.Top, 100, 50, 150, 100)]
    [InlineData(CropHandle.Right | CropHandle.Top, 150, 50, 250, 100)]
    [InlineData(CropHandle.Left | CropHandle.Bottom, 100, 100, 150, 150)]
    [InlineData(CropHandle.Right | CropHandle.Bottom, 150, 100, 250, 150)]
    public void DragSelection_PastViewEdges_StopsAtTheView(CropHandle handle, int x, int y, int width, int height)
    {
        using var zoom = new TabZoom();
        using var crop = new CropViewModel(zoom, 1000, 750);
        crop.SetSelection(150, 100, 100, 50);
        var dx = (handle & CropHandle.Left) != CropHandle.None ? -500 : 500;
        var dy = (handle & CropHandle.Top) != CropHandle.None ? -500 : 500;

        crop.DragSelection(crop.ShownSelection, handle, dx, dy, (100, 50, 300, 200));

        Assert.Equal(new PixelArea(x, y, (uint)width, (uint)height), crop.SourceSelection);
    }

    [Fact]
    public void DragSelection_FractionalView_StopsAtTheLastWholePixel()
    {
        using var zoom = new TabZoom();
        zoom.SetFitScale(0.25);
        using var crop = new CropViewModel(zoom, 2000, 1500);
        crop.SetSelection(320, 230, 40, 30);

        crop.DragSelection(crop.ShownSelection, CropHandle.Left, -100, 0, (300.3, 212.5, 100, 75));

        Assert.Equal(new PixelArea(1202, 920, 238, 120), crop.SourceSelection);
    }

    [Fact]
    public void DragSelection_CrossingBothOppositeEdges_StopsOnePixelShort()
    {
        using var zoom = new TabZoom();
        zoom.SetFitScale(0.25);
        using var crop = new CropViewModel(zoom, 400, 300);
        crop.SetSelection(10, 10, 20, 20);
        var origin = crop.ShownSelection;

        crop.DragSelection(origin, CropHandle.Top | CropHandle.Left, 30, 30, (0, 0, 100, 75));
        Assert.Equal(new PixelArea(119, 119, 1, 1), crop.SourceSelection);

        // Moving the pointer back during the same drag uses the original corner.
        crop.DragSelection(origin, CropHandle.Top | CropHandle.Left, 10, 10, (0, 0, 100, 75));
        Assert.Equal(new PixelArea(80, 80, 40, 40), crop.SourceSelection);
    }

    [Fact]
    public void DragSelection_AfterTurnAndFlip_OnePixelWideSelectsOneSourceRow()
    {
        using var zoom = new TabZoom();
        zoom.SetFitScale(0.25);
        using var orientation = new TabOrientation(null);
        using var crop = new CropViewModel(zoom, 400, 300, orientation);
        orientation.TurnRight();
        orientation.Flip();
        crop.SetSelection(10, 20, 50, 60);

        crop.DragSelection(crop.ShownSelection, CropHandle.Right, -49.75, 0, (0, 0, 75, 100));

        Assert.Equal(new PixelArea(80, 40, 240, 1), crop.SourceSelection);
    }

    [Fact]
    public void DragSelection_ShiftKeepsTheLongerSide_UntilReleased()
    {
        using var zoom = new TabZoom();
        using var crop = new CropViewModel(zoom, 400, 300);
        crop.SetSelection(50, 50, 200, 200);
        var origin = crop.ShownSelection;
        const CropHandle corner = CropHandle.Bottom | CropHandle.Right;

        crop.DragSelection(origin, corner, -50, 0, (0, 0, 400, 300), shift: true);
        Assert.Equal(new PixelArea(50, 50, 200, 200), crop.SourceSelection);

        crop.DragSelection(origin, corner, -50, 0, (0, 0, 400, 300), shift: false);
        Assert.Equal(new PixelArea(50, 50, 150, 200), crop.SourceSelection);
    }

    [Fact]
    public void DragSelection_ShiftAtTopEdge_KeepsBottomRightFixed()
    {
        using var zoom = new TabZoom();
        using var crop = new CropViewModel(zoom, 400, 300);
        crop.SetSelection(100, 20, 80, 80);

        crop.DragSelection(crop.ShownSelection, CropHandle.Left | CropHandle.Top, -60, 0,
            (0, 0, 400, 300), shift: true);

        Assert.Equal(new PixelArea(80, 0, 100, 100), crop.SourceSelection);
    }

    [Fact]
    public void DragSelection_OffscreenOppositeEdge_StaysPut()
    {
        using var zoom = new TabZoom();
        using var crop = new CropViewModel(zoom, 1000, 750);
        crop.SetSelection(0, 60, 250, 100);

        crop.DragSelection(crop.ShownSelection, CropHandle.Right, 500, 0, (100, 50, 300, 200));

        Assert.Equal(new PixelArea(0, 60, 400, 100), crop.SourceSelection);
    }
}
