using System.Collections;
using Avalonia;
using Avalonia.Layout;
using PicView.Avalonia.CustomControls;
using PicView.Core.Gallery;
using PicView.Core.ViewModels;

namespace PicView.Tests.Gallery;

public class GalleryLayoutTests
{
    private static readonly GalleryLayoutOptions Docked =
        new(Orientation.Horizontal, IsExpanded: false, ItemHeight: 100, ItemWidth: double.NaN, 0, 0);

    private static GalleryItemViewModel Item(uint width, uint height)
    {
        var item = new GalleryItemViewModel();
        item.SetDetails(new GalleryFileDetails(width, height));
        return item;
    }

    private static object?[] Squares(int count) => Enumerable.Range(0, count).Select(_ => (object?)Item(100, 100)).ToArray();

    /// <summary>
    /// DIPs as device pixels at <paramref name="scale"/>, to six decimals, which drops the rounding errors of DIPs that
    /// are not whole numbers.
    /// </summary>
    private static double DevicePixels(double dips, double scale) => Math.Round(dips * scale, 6);

    private static double[] DevicePixels(IEnumerable<double> dips, double scale) =>
        dips.Select(value => DevicePixels(value, scale)).ToArray();

    // Item size 75: a Masonry column is at least 100 wide (75 × 4/3) and the Rows target height is 150 (75 × 2)
    private static readonly GalleryLayoutOptions Masonry = new(Orientation.Vertical, IsExpanded: true, ItemHeight: 75,
        ItemWidth: double.NaN, ItemSpacing: 10, LineSpacing: 10, DisplayMode: GalleryDisplayMode.Masonry);

    private static readonly GalleryLayoutOptions Rows = Masonry with { DisplayMode = GalleryDisplayMode.Rows };

    private static object?[] SevenTiles() =>
    [
        Item(100, 100), Item(200, 100), Item(100, 200), Item(100, 100), Item(100, 100), new GalleryItemViewModel(),
        Item(100, 100)
    ];

    /// <summary>Sizes from 200 to 3990 a side, the same every run, with ratios past both ends of the tile clamp.</summary>
    private static object?[] Varied(int count) => Enumerable.Range(0, count)
        .Select(i => (object?)Item((uint)(200 + i * 37 % 380 * 10), (uint)(200 + i * 91 % 380 * 10))).ToArray();

    private static void AssertOnDevicePixels(IReadOnlyList<Rect> bounds, double scale)
    {
        foreach (var rect in bounds)
        {
            double[] edges = [rect.X, rect.Y, rect.Right, rect.Bottom];
            Assert.All(edges, edge => Assert.Equal(Math.Round(DevicePixels(edge, scale)), DevicePixels(edge, scale)));
        }
    }

    [Fact]
    public void Calculate_HorizontalDocked_PlacesItemsSideBySideAtTheirAspectRatio()
    {
        var layout = new GalleryLayout();
        layout.Calculate([Item(200, 100), Item(100, 100), new GalleryItemViewModel()], Docked, new Size(1000, 100));
        Assert.Equal([new Rect(0, 0, 200, 100), new Rect(200, 0, 100, 100), new Rect(300, 0, 100, 100)], layout.Bounds);
        Assert.Equal(new Size(400, 100), layout.Extent);
    }

    [Fact]
    public void Calculate_VerticalDocked_StacksItemsAtTheFullWidth()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(2), Docked with { Orientation = Orientation.Vertical }, new Size(150, 1000));
        Assert.Equal([new Rect(0, 0, 150, 100), new Rect(0, 100, 150, 100)], layout.Bounds);
        Assert.True(layout.ScrollsVertically);
    }

    [Fact]
    public void Calculate_GridItemWidthSet_FillsEvenColumnsWhateverTheDetails()
    {
        var layout = new GalleryLayout();
        // Two cells of 120 fit in 250 with 10 between
        layout.Calculate([Item(200, 100), Item(100, 400), new GalleryItemViewModel()],
            Docked with { IsExpanded = true, ItemWidth = 120, ItemSpacing = 10, LineSpacing = 5 }, new Size(250, 1000));
        Assert.Equal([new Rect(0, 0, 120, 100), new Rect(130, 0, 120, 100), new Rect(0, 105, 120, 100)], layout.Bounds);
        Assert.Equal(new Size(250, 205), layout.Extent);
        Assert.True(layout.ScrollsVertically);
    }

    [Fact]
    public void Calculate_GridItemWidthSet_DetailsReadMovesNoItem()
    {
        var items = Squares(8);
        var layout = new GalleryLayout();
        var options = Docked with { IsExpanded = true, ItemWidth = 100, ItemSpacing = 10, LineSpacing = 5 };
        layout.Calculate(items, options, new Size(500, 1000));
        var before = layout.Bounds.ToArray();

        ((GalleryItemViewModel)items[0]!).SetDetails(new GalleryFileDetails(400, 100));
        ((GalleryItemViewModel)items[3]!).SetDetails(new GalleryFileDetails(100, 400));
        layout.Calculate(items, options, new Size(500, 1000));

        Assert.Equal(before, layout.Bounds);
    }

    // Uniform and Uniform to fill leave the item width unset: at 320 that is three columns of 100, 10 apart
    private static readonly GalleryLayoutOptions SpanGrid =
        Docked with { IsExpanded = true, ItemSpacing = 10, LineSpacing = 5 };

    [Fact]
    public void Calculate_SpanGrid_SpansColumnsByAspectAndStretchesTheTileBeforeAWrap()
    {
        var layout = new GalleryLayout();
        layout.Calculate([Item(200, 100), Item(100, 100), Item(100, 100), Item(100, 100), Item(200, 100)],
            SpanGrid, new Size(320, 1000));
        Assert.Equal([
            new Rect(0, 0, 210, 100), new Rect(220, 0, 100, 100),
            new Rect(0, 105, 100, 100), new Rect(110, 105, 210, 100), // widened: the next one does not fit
            new Rect(0, 210, 210, 100) // the last row is not stretched
        ], layout.Bounds);
        Assert.Equal(new Size(320, 310), layout.Extent);
    }

    [Fact]
    public void Calculate_SpanGrid_UnknownAndPortraitSpanOneWideSpansTheRow()
    {
        var layout = new GalleryLayout();
        layout.Calculate([new GalleryItemViewModel(), Item(100, 400), Item(4000, 100)], SpanGrid,
            new Size(320, 1000));
        // The wide one asks for four columns, gets all three, and does not fit after the two single ones
        Assert.Equal([new Rect(0, 0, 100, 100), new Rect(110, 0, 210, 100), new Rect(0, 105, 320, 100)],
            layout.Bounds);
    }

    [Fact]
    public void Calculate_SpanGridNarrowerThanACell_OneColumnAsWideAsTheWidth()
    {
        var layout = new GalleryLayout();
        layout.Calculate([Item(300, 100), Item(100, 100)], SpanGrid, new Size(50, 1000));
        Assert.Equal([new Rect(0, 0, 50, 100), new Rect(0, 105, 50, 100)], layout.Bounds);
    }

    [Fact]
    public void Calculate_SpanGridWithoutAUsableWidth_PlacesOneRowAtNaturalSpans()
    {
        var layout = new GalleryLayout();
        layout.Calculate([Item(200, 100), Item(100, 100)], SpanGrid, new Size(double.PositiveInfinity, 1000));
        // Columns of 90 with no width to share: 200 / 90 rounds to two columns, 190 wide
        Assert.Equal([new Rect(0, 0, 190, 100), new Rect(200, 0, 90, 100)], layout.Bounds);
        Assert.Equal(new Size(290, 100), layout.Extent);
    }

    [Fact]
    public void Calculate_SpanGridAtAFractionalScale_EveryEdgeOnADevicePixel()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Varied(40), SpanGrid with { LayoutScale = 1.5 }, new Size(733, 5000));
        AssertOnDevicePixels(layout.Bounds, 1.5);
        Assert.Contains(layout.Bounds, bounds => bounds.Width > 200); // some span more than one column
    }

    [Fact]
    public void Calculate_SpanGridDetailsRead_PlacesAgain()
    {
        var items = Squares(4);
        var layout = new GalleryLayout();
        layout.Calculate(items, SpanGrid, new Size(320, 1000));
        ((GalleryItemViewModel)items[0]!).SetDetails(new GalleryFileDetails(200, 100));
        layout.Calculate(items, SpanGrid, new Size(320, 1000));
        Assert.Equal(new Rect(0, 0, 210, 100), layout.Bounds[0]);
        Assert.Equal(new Rect(0, 105, 100, 100), layout.Bounds[2]);
    }

    [Fact]
    public void Calculate_SpanGridLockedRow_DetailsArrivingMoveNothingInIt()
    {
        var items = Squares(6); // two rows of three at 320
        var layout = new GalleryLayout();
        layout.Calculate(items, SpanGrid, new Size(320, 1000));
        layout.KeepPlacedThrough(1); // mid-row: the whole first row is kept
        var firstRow = layout.Bounds.Take(3).ToArray();

        ((GalleryItemViewModel)items[2]!).SetDetails(new GalleryFileDetails(200, 100));
        ((GalleryItemViewModel)items[3]!).SetDetails(new GalleryFileDetails(200, 100));
        layout.Calculate(items, SpanGrid, new Size(320, 1000));

        Assert.Equal(firstRow, layout.Bounds.Take(3));
        Assert.Equal(new Rect(0, 105, 210, 100), layout.Bounds[3]); // the unlocked row is placed again
        Assert.Equal(6, layout.Bounds.Count);
    }

    [Fact]
    public void Calculate_SpanGridInvalidateItems_CutsTheLockBackToTheEdit()
    {
        var items = Squares(6);
        var layout = new GalleryLayout();
        layout.Calculate(items, SpanGrid, new Size(320, 1000));
        layout.KeepPlacedThrough(5);
        ((GalleryItemViewModel)items[0]!).SetDetails(new GalleryFileDetails(200, 100));
        layout.InvalidateItems(0);
        layout.Calculate(items, SpanGrid, new Size(320, 1000));
        Assert.Equal(new Rect(0, 0, 210, 100), layout.Bounds[0]);
    }

    [Fact]
    public void Calculate_SpanGridWithoutAUsableWidthItemAddedAfterALock_GoesOnFromTheLastItem()
    {
        var items = new List<object?>(Squares(3));
        var layout = new GalleryLayout();
        layout.Calculate(items, SpanGrid, new Size(double.PositiveInfinity, 1000));
        layout.KeepPlacedThrough(2);
        items.Add(Item(200, 100));
        layout.InvalidateItems(3);
        layout.Calculate(items, SpanGrid, new Size(double.PositiveInfinity, 1000));
        // Three columns of 90, 10 apart, then two more
        Assert.Equal(new Rect(300, 0, 190, 100), layout.Bounds[3]);
        Assert.Equal(new Size(490, 100), layout.Extent);
    }

    [Fact]
    public void Calculate_SpanGridItemAppendedAfterAShownLastRow_GoesOnInThatRow()
    {
        var items = new List<object?>(Squares(4)); // three, then one on the last row
        var layout = new GalleryLayout();
        layout.Calculate(items, SpanGrid, new Size(320, 1000));
        layout.KeepPlacedThrough(3);
        items.Add(Item(100, 100));
        layout.InvalidateItems(4);
        layout.Calculate(items, SpanGrid, new Size(320, 1000));
        Assert.Equal(new Rect(110, 105, 100, 100), layout.Bounds[4]);
    }

    [Fact]
    public void Calculate_SpanGridItemRemovedInAShownRow_PlacesTheItemsAfterItByTheirOwnAspect()
    {
        var items = new List<object?>(Squares(3)) { Item(300, 100) }; // three squares, then a 3:1 across the row
        var layout = new GalleryLayout();
        layout.Calculate(items, SpanGrid, new Size(320, 1000));
        layout.KeepPlacedThrough(3);
        items.RemoveAt(1);
        layout.InvalidateItems(1);
        layout.Calculate(items, SpanGrid, new Size(320, 1000));
        // The square that moved up does not leave room for the 3:1, so it ends the row
        Assert.Equal([new Rect(0, 0, 100, 100), new Rect(110, 0, 210, 100), new Rect(0, 105, 320, 100)],
            layout.Bounds);
    }

    [Fact]
    public void Calculate_SpanGridItemInsertedInAShownRow_SpansByItsOwnAspect()
    {
        var items = new List<object?>(Squares(3));
        var layout = new GalleryLayout();
        layout.Calculate(items, SpanGrid, new Size(320, 1000));
        layout.KeepPlacedThrough(2);
        items.Insert(1, Item(300, 100));
        layout.InvalidateItems(1);
        layout.Calculate(items, SpanGrid, new Size(320, 1000));
        Assert.Equal(new Rect(0, 105, 320, 100), layout.Bounds[1]);
        Assert.Equal(new Rect(0, 210, 100, 100), layout.Bounds[2]);
    }

    [Fact]
    public void Calculate_SpanGridOtherWidth_PlacesEveryItemAgainWhateverWasLocked()
    {
        var items = Squares(6);
        var layout = new GalleryLayout();
        layout.Calculate(items, SpanGrid, new Size(320, 1000));
        layout.KeepPlacedThrough(5);
        ((GalleryItemViewModel)items[0]!).SetDetails(new GalleryFileDetails(200, 100));
        layout.Calculate(items, SpanGrid, new Size(430, 1000)); // four columns of 100
        Assert.Equal(new Rect(0, 0, 210, 100), layout.Bounds[0]);
    }

    [Fact]
    public void Calculate_GridCellsEndingExactlyAtTheWidth_AllFitInTheRow()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(4),
            Docked with { IsExpanded = true, ItemWidth = 100, ItemSpacing = 10, LineSpacing = 10 },
            new Size(320, 1000)); // 100 + 10 + 100 + 10 + 100
        Assert.Equal<double>([0, 0, 0, 110], layout.Bounds.Select(bounds => bounds.Y));
    }

    [Fact]
    public void Calculate_GridNarrowerThanACell_HasOneColumnAsWideAsTheWidth()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(3), Docked with { IsExpanded = true }, new Size(120, 1000));
        Assert.Equal([new Rect(0, 0, 120, 100), new Rect(0, 100, 120, 100), new Rect(0, 200, 120, 100)], layout.Bounds);
    }

    // A square stretch sets the item width: the cells keep it, and what is left of the width stays free at the right
    [Fact]
    public void Calculate_GridItemWidthSet_KeepsEveryCellThatWide()
    {
        var layout = new GalleryLayout();
        layout.Calculate([Item(400, 100), Item(100, 400), Item(100, 100), Item(100, 100), Item(100, 100)],
            Docked with { IsExpanded = true, ItemWidth = 100 }, new Size(250, 1000));
        Assert.Equal<double>([0, 100, 0, 100, 0], layout.Bounds.Select(bounds => bounds.X));
        Assert.Equal<double>([0, 0, 100, 100, 200], layout.Bounds.Select(bounds => bounds.Y));
        Assert.All(layout.Bounds, bounds => Assert.Equal(new Size(100, 100), bounds.Size));
    }

    [Theory]
    [InlineData(double.NaN, 3)] // not set: the available width, 320, holds three
    [InlineData(0, 3)]
    [InlineData(210, 2)]
    public void Calculate_GridWrapWidthOverride_WrapsAtItWhenSet(double wrapWidth, int perRow)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(6),
            Docked with
            {
                IsExpanded = true, ItemWidth = 100, ItemSpacing = 10, LineSpacing = 10, WrapWidthOverride = wrapWidth
            },
            new Size(320, 1000));
        Assert.Equal(perRow, layout.Bounds.Count(bounds => bounds.Y == 0));
    }

    [Fact]
    public void Calculate_GridWithoutAUsableWidth_PlacesOneRow()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(5), Docked with { IsExpanded = true, ItemSpacing = 10 },
            new Size(double.PositiveInfinity, 1000));
        Assert.All(layout.Bounds, bounds => Assert.Equal(0, bounds.Y));
        Assert.Equal(new Size(490, 100), layout.Extent); // five cells of 90, 10 apart
    }

    [Theory]
    [InlineData(5, 400)] // middle 550
    [InlineData(0, 0)]   // clamped at the start
    [InlineData(9, 700)] // clamped at the end: 1000 − 300
    public void CenterOffset_TenSquaresInA300View_CentersOrClamps(int index, double expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(10), Docked, new Size(300, 100));
        Assert.Equal(expected, layout.CenterOffset(index, 300));
    }

    [Fact]
    public void CenterOffset_StripShorterThanTheView_IsZero()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(2), Docked, new Size(300, 100));
        Assert.Equal(0, layout.CenterOffset(1, 300));
    }

    [Fact]
    public void HoldOffset_WidthsChangeToTheLeft_MovesByTheSameAmount()
    {
        var items = Squares(10);
        var layout = new GalleryLayout();
        layout.Calculate(items, Docked, new Size(300, 100));
        foreach (var item in items[..5])
        {
            ((GalleryItemViewModel)item!).SetDetails(new GalleryFileDetails(200, 100));
        }
        layout.Calculate(items, Docked, new Size(300, 100));
        Assert.Equal(900, layout.HoldOffset(5, 0, 300)); // was 400, plus five items 100 wider
    }

    [Fact]
    public void HoldOffset_WidthsChangeToTheRight_KeepsTheOffset()
    {
        var items = Squares(10);
        var layout = new GalleryLayout();
        foreach (var item in items[6..])
        {
            ((GalleryItemViewModel)item!).SetDetails(new GalleryFileDetails(200, 100));
        }
        layout.Calculate(items, Docked, new Size(300, 100));
        Assert.Equal(400, layout.HoldOffset(5, 0, 300));
    }

    [Theory]
    [InlineData(550, 5)]
    [InlineData(-50, 0)]
    [InlineData(5000, 9)]
    public void IndexNearest_TenSquares_PicksTheItemWhoseMiddleIsNearest(double position, int expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(10), Docked, new Size(300, 100));
        Assert.Equal(expected, layout.IndexNearest(position));
    }

    [Fact]
    public void Calculate_ItemWidthSet_GivesEveryItemThatWidthWhateverItsDetails()
    {
        var layout = new GalleryLayout();
        layout.Calculate([Item(200, 100), new GalleryItemViewModel()], Docked with { ItemWidth = 80 }, new Size(1000, 100));
        Assert.Equal([new Rect(0, 0, 80, 100), new Rect(80, 0, 80, 100)], layout.Bounds);
    }

    [Fact]
    public void Calculate_UnreadableDetails_PlacesASquare()
    {
        var unreadable = new GalleryItemViewModel();
        unreadable.SetDetails(GalleryFileDetails.Unreadable);
        var layout = new GalleryLayout();
        layout.Calculate([unreadable], Docked, new Size(1000, 100));
        Assert.Equal([new Rect(0, 0, 100, 100)], layout.Bounds);
    }

    [Theory]
    [InlineData(Orientation.Horizontal, false, false)]
    [InlineData(Orientation.Vertical, false, true)]
    [InlineData(Orientation.Horizontal, true, true)] // the Expanded Gallery scrolls down whatever the orientation
    [InlineData(Orientation.Vertical, true, true)]
    public void ScrollsVertically_ByOrientationAndMode_IsFalseOnlyInTheHorizontalDockedGallery(
        Orientation orientation, bool isExpanded, bool expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(2), Docked with { Orientation = orientation, IsExpanded = isExpanded }, new Size(300, 300));
        Assert.Equal(expected, layout.ScrollsVertically);
    }

    [Theory]
    [InlineData(Orientation.Horizontal, false, GalleryDisplayMode.Grid, false)]
    [InlineData(Orientation.Vertical, false, GalleryDisplayMode.Grid, true)]
    [InlineData(Orientation.Horizontal, true, GalleryDisplayMode.Grid, true)]
    [InlineData(Orientation.Vertical, true, GalleryDisplayMode.Grid, true)]
    [InlineData(Orientation.Vertical, true, GalleryDisplayMode.Masonry, true)]
    [InlineData(Orientation.Horizontal, true, GalleryDisplayMode.Masonry, true)]
    [InlineData(Orientation.Vertical, true, GalleryDisplayMode.Rows, true)]
    [InlineData(Orientation.Horizontal, false, GalleryDisplayMode.Masonry, false)] // the Docked Gallery has no display mode
    [InlineData(Orientation.Vertical, false, GalleryDisplayMode.Rows, true)]
    public void ScrollsVertically_ByOrientationModeAndDisplayMode_IsTrueInTheVerticalDockedGalleryAndWhenExpanded(
        Orientation orientation, bool isExpanded, GalleryDisplayMode displayMode, bool expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(2),
            Docked with { Orientation = orientation, IsExpanded = isExpanded, DisplayMode = displayMode },
            new Size(300, 300));
        Assert.Equal(expected, layout.ScrollsVertically);
        Assert.Equal(expected, GalleryLayout.ScrollsVerticallyFor(orientation, isExpanded));
    }

    [Theory]
    [InlineData(5, 400)] // middle 550
    [InlineData(0, 0)]   // clamped at the start
    [InlineData(9, 700)] // clamped at the end: 1000 − 300
    public void CenterOffset_VerticalDockedTenSquaresInA300View_CentersOrClampsAlongTheHeight(int index, double expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(10), Docked with { Orientation = Orientation.Vertical }, new Size(150, 300));
        Assert.Equal(expected, layout.CenterOffset(index, 300));
    }

    [Theory]
    [InlineData(40, 360)]    // item 5's middle, 550, is 40 past the middle of the view at 360, which is 510
    [InlineData(-40, 440)]   // and 40 before the middle of the view at 440, which is 590
    [InlineData(1000, 0)]    // clamped at the start
    [InlineData(-1000, 700)] // clamped at the end: 1000 − 300
    public void HoldOffset_ItemAwayFromTheMiddle_PutsItBackAtThatDistance(double distanceFromMiddle, double expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(10), Docked, new Size(300, 100));
        Assert.Equal(expected, layout.HoldOffset(5, distanceFromMiddle, 300));
    }

    // The scroll viewer scrolls over the panel's margin too, so the items start the margin before into it
    [Theory]
    [InlineData(5, 440)] // middle 550, after the margin before, 40
    [InlineData(0, 0)]   // clamped at the start of the margin before
    [InlineData(9, 745)] // clamped at the end of the margin after: 40 + 1000 + 5 − 300
    public void CenterOffset_TenSquaresWithMarginsInA300View_CentersOrClampsToTheMargins(int index, double expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(10), Docked, new Size(300, 100));
        Assert.Equal(expected, layout.CenterOffset(index, 300, marginBefore: 40, marginAfter: 5));
    }

    [Fact]
    public void CenterOffset_StripAndMarginsShorterThanTheView_IsZero()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(2), Docked, new Size(300, 100));
        Assert.Equal(0, layout.CenterOffset(1, 300, marginBefore: 40, marginAfter: 5)); // 40 + 200 + 5 is under 300
    }

    [Theory]
    [InlineData(40, 400)]    // item 5's middle, 40 + 550, is 40 past the middle of the view at 400, which is 550
    [InlineData(1000, 0)]    // clamped at the start of the margin before
    [InlineData(-1000, 745)] // clamped at the end of the margin after: 40 + 1000 + 5 − 300
    public void HoldOffset_WithMargins_PutsTheItemBackAtThatDistanceWithinTheMargins(double distanceFromMiddle,
        double expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(10), Docked, new Size(300, 100));
        Assert.Equal(expected, layout.HoldOffset(5, distanceFromMiddle, 300, marginBefore: 40, marginAfter: 5));
    }

    [Theory]
    [InlineData(599, 5)]
    [InlineData(600, 5)] // as near the middle of item 5, 550, as of item 6, 650: the lower index wins
    [InlineData(601, 6)]
    public void IndexNearest_PositionBetweenTwoMiddles_PicksTheNearerAndTheLowerOnATie(double position, int expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(10), Docked, new Size(300, 100));
        Assert.Equal(expected, layout.IndexNearest(position));
    }

    [Theory]
    [InlineData(10, 0)]
    [InlineData(50, 0)]   // as near the first row's top, 0, as the second's, 100: the lower index wins
    [InlineData(51, 3)]
    [InlineData(150, 3)]  // as near the second row's top as the third's, 200
    [InlineData(5000, 6)]
    public void IndexNearest_Grid_PicksTheFirstItemOfTheRowWhoseTopIsNearest(double position, int expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(9), Docked with { IsExpanded = true, ItemWidth = 100 }, new Size(300, 1000)); // three rows of three
        Assert.Equal(expected, layout.IndexNearest(position));
    }

    [Theory]
    [InlineData(4, 50)]  // the second row's middle, 150, less half the view of 200
    [InlineData(7, 100)] // the third row's middle, 250, less half the view; the extent, 300, ends there too
    public void CenterOffset_Grid_CentersTheItemsRowAlongTheHeight(int index, double expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(9), Docked with { IsExpanded = true, ItemWidth = 100 }, new Size(300, 1000));
        Assert.Equal(expected, layout.CenterOffset(index, 200));
    }

    [Fact]
    public void IndicesIn_AreaOverTheMiddleOfAStrip_ReturnsTheFirstAndLastItemsItReaches()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(10), Docked, new Size(300, 100));
        Assert.Equal((2, 5), layout.IndicesIn(new Rect(250, 0, 300, 100)));
    }

    [Fact]
    public void IndicesIn_AreaMeetingItemsAtTheirEdges_LeavesThoseItemsOut()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(10), Docked, new Size(300, 100));
        Assert.Equal((3, 4), layout.IndicesIn(new Rect(300, 0, 200, 100))); // item 2 ends at 300, and item 5 starts at 500
    }

    [Fact]
    public void IndicesIn_NothingIntersects_ReturnsMinusOneMinusOne()
    {
        var layout = new GalleryLayout();
        Assert.Equal((-1, -1), layout.IndicesIn(new Rect(0, 0, 100, 100))); // no bounds yet
        layout.Calculate(Squares(10), Docked, new Size(300, 100));
        Assert.Equal((-1, -1), layout.IndicesIn(new Rect(1000, 0, 100, 100))); // starts where item 9 ends
    }

    [Fact]
    public void IndicesIn_Grid_ReturnsTheRowsTheAreaReaches()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(9), Docked with { IsExpanded = true, ItemWidth = 100 }, new Size(300, 1000)); // three rows of three
        // From the middle of the second row into the third
        Assert.Equal((3, 8), layout.IndicesIn(new Rect(0, 150, 300, 100)));
        Assert.Equal((0, 2), layout.IndicesIn(new Rect(0, 0, 300, 100))); // the second row starts where it ends
    }

    // At 125% a device pixel is 0.8 DIP: 133.33 and 66.67 DIPs are 166.67 and 83.33 device pixels
    [Fact]
    public void Calculate_AtAFractionalScale_RoundsEveryWidthToWholeDevicePixels()
    {
        var layout = new GalleryLayout();
        layout.Calculate([Item(4000, 3000), Item(2000, 3000), new GalleryItemViewModel()],
            Docked with { LayoutScale = 1.25 }, new Size(1000, 100));
        Assert.Equal<double>([0, 167, 250], DevicePixels(layout.Bounds.Select(bounds => bounds.X), 1.25));
        Assert.Equal<double>([167, 83, 125], DevicePixels(layout.Bounds.Select(bounds => bounds.Width), 1.25));
        Assert.Equal(375, DevicePixels(layout.Extent.Width, 1.25));
    }

    // Spacings of 5 DIPs are 6.25 device pixels at 125%, which layout rounds to 6
    [Fact]
    public void Calculate_GridAtAFractionalScale_RoundsWidthsHeightsAndSpacingsToWholeDevicePixels()
    {
        var layout = new GalleryLayout();
        // 200 DIPs are 250 device pixels: two cells of at least 112 fit, and share the 244 beside their gap
        layout.Calculate(Squares(3),
            Docked with { IsExpanded = true, ItemSpacing = 5, LineSpacing = 5, LayoutScale = 1.25 },
            new Size(200, 1000));
        Assert.Equal<double>([0, 128, 0], DevicePixels(layout.Bounds.Select(bounds => bounds.X), 1.25)); // 122 + 6
        Assert.Equal<double>([0, 0, 131], DevicePixels(layout.Bounds.Select(bounds => bounds.Y), 1.25)); // 125 + 6
        Assert.Equal<double>([122, 122, 122], DevicePixels(layout.Bounds.Select(bounds => bounds.Width), 1.25));
        AssertOnDevicePixels(layout.Bounds, 1.25);
    }

    // An item height of 101 DIPs is 126.25 device pixels at 125%, which a row rounds to 126
    [Fact]
    public void Calculate_GridItemHeightBetweenDevicePixels_PutsEveryRowOnWholeDevicePixels()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(6),
            Docked with { IsExpanded = true, ItemHeight = 101, ItemWidth = 101, LineSpacing = 5, LayoutScale = 1.25 },
            new Size(250, 1000));
        Assert.Equal<double>([0, 0, 132, 132, 264, 264], DevicePixels(layout.Bounds.Select(bounds => bounds.Y), 1.25));
        AssertOnDevicePixels(layout.Bounds, 1.25);
    }

    // At 125%, item 5 is 250 device pixels wide and the view 375, so the exact centered offset is half a pixel off the
    // device pixels. Rounding it whole would go up or down with the item's start
    [Fact]
    public void CenterOffset_AtAFractionalScaleWhenAnItemBeforeWidensByADevicePixel_MovesByExactlyThatPixel()
    {
        object?[] items = [new GalleryItemViewModel(), .. Enumerable.Range(0, 9).Select(_ => Item(2000, 1000))];
        var layout = new GalleryLayout();
        var options = Docked with { LayoutScale = 1.25 };
        layout.Calculate(items, options, new Size(300, 100));
        var centered = DevicePixels(layout.CenterOffset(5, 300), 1.25);

        ((GalleryItemViewModel)items[0]!).SetDetails(new GalleryFileDetails(1008, 1000)); // 126 device pixels, not 125
        layout.Calculate(items, options, new Size(300, 100));

        Assert.Equal(1063, centered); // the item's start, 1125, plus 125 − 187.5 rounded to even, −62
        Assert.Equal(1064, DevicePixels(layout.CenterOffset(5, 300), 1.25));
    }

    // Margins of 15 are 18.75 device pixels each at 125%, which would end what the view can scroll over between pixels
    [Fact]
    public void CenterOffset_ClampedAtTheEndWithMarginsAtAFractionalScale_IsOnAWholeDevicePixel()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(10), Docked with { LayoutScale = 1.25 }, new Size(300, 100));
        // 1250 + 37.5 − 375 device pixels, with the margins and the view rounded to even
        Assert.Equal(912, DevicePixels(layout.CenterOffset(9, 300, marginBefore: 15, marginAfter: 15), 1.25));
    }

    // At 200%, a view at 62.75 is 125.5 device pixels in, which layout shows at the even pixel, 126
    [Theory]
    [InlineData(62.75, 70, 70)]      // a target on a device pixel is where the view goes
    [InlineData(62.75, 70.5, 70.5)]  // 141 is a pixel too; 15.5 pixels on from the 126 shown would round to 142
    [InlineData(62.75, 63.25, 63.5)] // 126.5 would show at 126 too; one pixel on from the 126 shown is 127
    [InlineData(62.75, 61.25, 61.5)] // 122.5 would show at 122; three pixels back from the 126 shown is 123
    public void OnDevicePixels_AtTwoHundredPercent_MovesWhatTheViewShowsByWholeDevicePixels(double offset,
        double target, double expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(100), Docked with { LayoutScale = 2 }, new Size(300, 100));
        Assert.Equal(expected, layout.OnDevicePixels(offset, target));
    }

    [Theory]
    [InlineData(100, 100.2, false)] // 200 and 200.4 device pixels show at 200
    [InlineData(100, 99.75, false)] // 199.5 shows at the even pixel, 200
    [InlineData(100, 100.5, true)]  // 201
    public void ShowsAnotherPixel_AtTwoHundredPercent_IsTrueOnlyWhenLayoutRoundsToAnotherDevicePixel(double offset,
        double other, bool expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(10), Docked with { LayoutScale = 2 }, new Size(300, 100));
        Assert.Equal(expected, layout.ShowsAnotherPixel(offset, other));
    }

    [Fact]
    public void Clear_AfterCalculate_LeavesAnEmptyLayout()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(3), Docked with { Orientation = Orientation.Vertical }, new Size(150, 1000));

        layout.Clear();

        Assert.Empty(layout.Bounds);
        Assert.Equal(new Size(), layout.Extent);
        Assert.False(layout.ScrollsVertically);
        Assert.Equal(-1, layout.IndexNearest(0));
    }

    [Theory]
    [InlineData(GalleryDisplayMode.Masonry)]
    [InlineData(GalleryDisplayMode.Rows)]
    public void Calculate_DockedWithATileDisplayMode_PlacesTheStripAsBefore(GalleryDisplayMode displayMode)
    {
        var layout = new GalleryLayout();
        layout.Calculate([Item(200, 100), Item(100, 100)], Docked with { DisplayMode = displayMode }, new Size(1000, 100));
        Assert.Equal([new Rect(0, 0, 200, 100), new Rect(200, 0, 100, 100)], layout.Bounds);
        Assert.Equal(new Size(300, 100), layout.Extent);
    }

    [Fact]
    public void Calculate_Masonry_PlacesEachItemInTheShortestColumnAndTheLeftmostOnATie()
    {
        var layout = new GalleryLayout();
        layout.Calculate(SevenTiles(), Masonry, new Size(320, 500)); // three columns of 100 at 0, 110 and 220
        Assert.Equal(
        [
            new Rect(0, 0, 100, 100),     // every column is empty: the leftmost
            new Rect(110, 0, 100, 50),    // the second and third are empty: the left one. 2:1 is half as tall
            new Rect(220, 0, 100, 200),   // 1:2 is twice as tall
            new Rect(110, 60, 100, 100),  // the columns end at 110, 60 and 210
            new Rect(0, 110, 100, 100),   // 110, 170, 210
            new Rect(110, 170, 100, 100), // 220, 170, 210. An item not read yet is a square
            new Rect(220, 210, 100, 100)  // 220, 280, 210
        ], layout.Bounds);
        Assert.Equal(new Size(320, 310), layout.Extent); // the third column ends at 320, less the spacing under it
        Assert.True(layout.ScrollsVertically);
    }

    [Theory]
    [InlineData(99, 1, 99)]     // narrower than one column: still one
    [InlineData(209, 1, 209)]
    [InlineData(210, 2, 100)]   // 100 + 10 + 100
    [InlineData(317, 2, 153)]   // 153.5 each, down to the whole pixel
    [InlineData(320, 3, 100)]
    [InlineData(320.9, 3, 100)] // the part of a pixel is left over
    [InlineData(322, 3, 100)]   // 100.67 each: rounding up would end past the width
    [InlineData(430, 4, 100)]
    public void Calculate_MasonryByWidth_FitsColumnsOfAtLeastTheMinimumWidth(double width, int columns, double columnWidth)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(8), Masonry, new Size(width, 500));
        Assert.Equal(columns, layout.Bounds.Select(bounds => bounds.X).Distinct().Count());
        Assert.All(layout.Bounds, bounds => Assert.Equal(columnWidth, bounds.Width));
        Assert.Equal(width, layout.Extent.Width);
    }

    [Fact]
    public void Calculate_MasonryExtremeRatiosAndItemsWithoutASize_ClampsToOneThirdAndFourAndPlacesSquares()
    {
        var unreadable = new GalleryItemViewModel();
        unreadable.SetDetails(GalleryFileDetails.Unreadable);
        var layout = new GalleryLayout();
        layout.Calculate([Item(100, 2000), Item(4000, 100), new GalleryItemViewModel(), unreadable], Masonry,
            new Size(100, 500));
        Assert.Equal([new Rect(0, 0, 100, 300), new Rect(0, 310, 100, 25), new Rect(0, 345, 100, 100),
            new Rect(0, 455, 100, 100)], layout.Bounds);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(double.PositiveInfinity)]
    public void Calculate_MasonryWithoutAUsableWidth_PlacesOneColumnOfTheMinimumWidth(double width)
    {
        var layout = new GalleryLayout();
        layout.Calculate([Item(200, 100), Item(100, 100)], Masonry, new Size(width, 500));
        Assert.Equal([new Rect(0, 0, 100, 50), new Rect(0, 60, 100, 100)], layout.Bounds);
        Assert.Equal(new Size(100, 160), layout.Extent);
    }

    [Theory]
    [InlineData(320, 3)]        // wraps at the override, not at the 1000 available
    [InlineData(double.NaN, 9)] // not set: (1000 + 10) / 110 columns
    [InlineData(0, 9)]
    public void Calculate_MasonryWrapWidthOverride_WrapsAtItWhenSet(double wrapWidth, int columns)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(12), Masonry with { WrapWidthOverride = wrapWidth }, new Size(1000, 500));
        Assert.Equal(columns, layout.Bounds.Select(bounds => bounds.X).Distinct().Count());
        Assert.Equal(wrapWidth > 0 ? wrapWidth : 1000, layout.Extent.Width);
    }

    // At 125%, 320 is 400 device pixels, a spacing of 10 is 12.5, which rounds to 12, and a column is at least 125:
    // three columns of (400 − 24) / 3, down to 125
    [Fact]
    public void Calculate_MasonryAtAFractionalScale_PutsColumnsGapsAndHeightsOnWholeDevicePixels()
    {
        var layout = new GalleryLayout();
        layout.Calculate([Item(4000, 3000), Item(2000, 3000), Item(100, 100), Item(100, 100)],
            Masonry with { LayoutScale = 1.25 }, new Size(320, 500));
        Assert.Equal<double>([0, 137, 274, 0], DevicePixels(layout.Bounds.Select(bounds => bounds.X), 1.25));
        Assert.Equal<double>([0, 0, 0, 106], DevicePixels(layout.Bounds.Select(bounds => bounds.Y), 1.25)); // 94 + 12
        Assert.Equal<double>([125, 125, 125, 125], DevicePixels(layout.Bounds.Select(bounds => bounds.Width), 1.25));
        // 125 / (4/3) = 93.75 and 125 / (2/3) = 187.5
        Assert.Equal<double>([94, 188, 125, 125], DevicePixels(layout.Bounds.Select(bounds => bounds.Height), 1.25));
        Assert.Equal(231, DevicePixels(layout.Extent.Height, 1.25)); // 106 + 125
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    [InlineData(2.5)]
    public void Calculate_MasonryVariedItemsAtAnyScale_KeepsTopsFromDecreasingAndEveryEdgeOnADevicePixel(double scale)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Varied(300), Masonry with { LayoutScale = scale }, new Size(1000, 500));
        var bounds = layout.Bounds;

        Assert.Equal(9, bounds.Select(rect => rect.X).Distinct().Count());
        AssertOnDevicePixels(bounds, scale);
        Assert.All(bounds, rect => Assert.True(DevicePixels(rect.Right, scale) <= DevicePixels(1000, scale)));
        Assert.Equal(bounds.Max(rect => rect.Bottom), layout.Extent.Height, 6);
        for (var i = 1; i < bounds.Count; i++)
        {
            Assert.True(bounds[i].Y >= bounds[i - 1].Y, $"Item {i} starts above item {i - 1}");
        }

        for (var i = 0; i < bounds.Count; i++)
        {
            var found = layout.IndexNearest(bounds[i].Y); // the first item at that top
            Assert.True(found <= i && bounds[found].Y.Equals(bounds[i].Y), $"Item {i}'s top finds item {found}");
        }
    }

    // At 250% half a DIP is more than a device pixel. "Shorter" is compared in whole device pixels (the design's call,
    // departing from the fork's 0.5 DIP tolerance), so a column one device pixel shorter takes the next item
    [Fact]
    public void Calculate_MasonryColumnOneDevicePixelShorterAt250Percent_IsShorterNotATie()
    {
        var layout = new GalleryLayout();
        // 210 is 525 device pixels: two columns of 250, 25 apart. The first item is 251 high there, the second 250
        layout.Calculate([Item(250, 251), Item(100, 100), Item(100, 100), Item(100, 100)],
            Masonry with { LayoutScale = 2.5 }, new Size(210, 500));
        Assert.Equal<double>([0, 275, 275, 0], DevicePixels(layout.Bounds.Select(bounds => bounds.X), 2.5));
        // The columns end at 276 and 275. With the fork's tolerance the third item would go left, to 276, and the
        // fourth right, to 275: a top that decreases
        Assert.Equal<double>([0, 0, 275, 276], DevicePixels(layout.Bounds.Select(bounds => bounds.Y), 2.5));
    }

    // The design: LineSpacing is the gap between columns, ItemSpacing the gap between the items of a column
    [Fact]
    public void Calculate_MasonryWithDifferentSpacings_PutsLineSpacingBetweenColumnsAndItemSpacingBetweenItems()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(4), Masonry with { ItemSpacing = 6, LineSpacing = 20 }, new Size(220, 500));
        Assert.Equal([new Rect(0, 0, 100, 100), new Rect(120, 0, 100, 100), new Rect(0, 106, 100, 100),
            new Rect(120, 106, 100, 100)], layout.Bounds);
        Assert.Equal(new Size(220, 206), layout.Extent);
    }

    // The seven's tops are 0, 0, 0, 60, 110, 170, 210. Their middles, 50, 25, 100, 110, 160, 220, 260, are not in order
    [Theory]
    [InlineData(-50, 0)]
    [InlineData(30, 0)]   // as near the tops at 0 as the one at 60: the lowest index
    [InlineData(31, 3)]
    [InlineData(100, 4)]
    [InlineData(140, 4)]  // as near 110 as 170
    [InlineData(141, 5)]
    [InlineData(5000, 6)]
    public void IndexNearest_Masonry_PicksTheItemWhoseTopIsNearest(double position, int expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(SevenTiles(), Masonry, new Size(320, 500));
        Assert.Equal(expected, layout.IndexNearest(position));
    }

    [Fact]
    public void IndexNearest_DockedAfterMasonry_SearchesByTheMiddleAgain()
    {
        var layout = new GalleryLayout();
        layout.Calculate(SevenTiles(), Masonry, new Size(320, 500));
        layout.Calculate(Squares(10), Docked, new Size(300, 100));
        Assert.Equal(5, layout.IndexNearest(550)); // every top in the strip is 0
    }

    [Theory]
    [InlineData(105, 50, 2, 4)] // 105 to 155: item 5 starts at 170, past it, and the search stops there
    [InlineData(165, 30, 2, 5)] // 165 to 195: item 3 ends at 160 and misses it, between items 2 and 4 that reach it
    public void IndicesIn_Masonry_ReturnsTheFirstAndLastItemsTheAreaReaches(double top, double height, int first, int last)
    {
        var layout = new GalleryLayout();
        layout.Calculate(SevenTiles(), Masonry, new Size(320, 500));
        Assert.Equal((first, last), layout.IndicesIn(new Rect(0, top, 320, height)));
    }

    [Theory]
    [InlineData(2, 50)]  // 200 tall from 0: its middle, 100, less half the view
    [InlineData(5, 170)] // 100 tall from 170, as tall as the view
    [InlineData(6, 210)] // clamped at the end: 310 − 100
    [InlineData(1, 0)]   // clamped at the start
    public void CenterOffset_MasonryInA100View_CentersOrClampsAlongTheHeight(int index, double expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(SevenTiles(), Masonry, new Size(320, 500));
        Assert.Equal(expected, layout.CenterOffset(index, 100));
    }

    [Fact]
    public void Calculate_MasonryCalculatedAgain_AllocatesNothing()
    {
        var items = Squares(500);
        var layout = new GalleryLayout();
        layout.Calculate(items, Masonry, new Size(1000, 500));

        // Another width, so every item is placed again rather than kept
        var before = GC.GetAllocatedBytesForCurrentThread();
        layout.Calculate(items, Masonry, new Size(990, 500));

        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static object?[] SevenInRows() =>
    [
        Item(300, 200), Item(300, 200), Item(300, 200), Item(100, 100), Item(200, 100), Item(100, 100),
        new GalleryItemViewModel()
    ];

    // At the target height, 150, a 3:2 item is 225 wide, a square 150 and a 2:1 item 300
    [Fact]
    public void Calculate_Rows_ScalesEachFullRowToEndAtTheWidthAndKeepsTheLastRowAtTheTargetHeight()
    {
        var layout = new GalleryLayout();
        layout.Calculate(SevenInRows(), Rows, new Size(430, 500));
        Assert.Equal(
        [
            // 225 + 10 + 225 is past 430, so both are (430 − 10) / 3 = 140 high
            new Rect(0, 0, 210, 140), new Rect(220, 0, 210, 140),
            // 225 + 10 + 150 fits and the 2:1 item goes past: (430 − 20) / 4.5 = 91.11 high, so 136.67 and 91.11 wide,
            // and the last item takes what is left of its 182.22
            new Rect(0, 150, 137, 91), new Rect(147, 150, 91, 91), new Rect(248, 150, 182, 91),
            // not filled: the target height, from the left. An item not read yet is a square
            new Rect(0, 251, 150, 150), new Rect(160, 251, 150, 150)
        ], layout.Bounds);
        Assert.Equal(new Size(430, 401), layout.Extent);
        Assert.True(layout.ScrollsVertically);
    }

    [Theory]
    [InlineData(310)]
    [InlineData(310.9)] // the part of a pixel is left over
    public void Calculate_RowsThatEndExactlyAtTheWidth_StayOpenUntilAnItemGoesPastIt(double width)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(2), Rows, new Size(width, 500)); // 150 + 10 + 150 is not wider than 310
        Assert.Equal([new Rect(0, 0, 150, 150), new Rect(160, 0, 150, 150)], layout.Bounds);
        Assert.Equal(new Size(width, 150), layout.Extent);

        layout.Calculate(Squares(3), Rows, new Size(width, 500)); // the third stays in the row: (310 − 20) / 3 = 96.67
        Assert.Equal([new Rect(0, 0, 97, 97), new Rect(107, 0, 97, 97), new Rect(214, 0, 96, 97)], layout.Bounds);
        Assert.Equal(new Size(width, 97), layout.Extent); // no row follows, so no spacing under it
    }

    [Fact]
    public void Calculate_RowsExtremeAspectRatios_ClampsThemToFourAndOneThird()
    {
        var layout = new GalleryLayout();
        layout.Calculate([Item(4000, 100), Item(100, 2000)], Rows, new Size(430, 500));
        // 4:1 is 600 wide at 150: a row of its own, 430 / 4 = 107.5 high, which rounds to the even 108. 1:3 is 50 wide
        Assert.Equal([new Rect(0, 0, 430, 108), new Rect(0, 118, 50, 150)], layout.Bounds);
        Assert.Equal(new Size(430, 268), layout.Extent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(double.PositiveInfinity)]
    public void Calculate_RowsWithoutAUsableWidth_PlacesOneRowAtTheTargetHeight(double width)
    {
        var layout = new GalleryLayout();
        layout.Calculate([Item(200, 100), Item(100, 100)], Rows, new Size(width, 500));
        Assert.Equal([new Rect(0, 0, 300, 150), new Rect(310, 0, 150, 150)], layout.Bounds);
        Assert.Equal(new Size(460, 150), layout.Extent);
    }

    [Fact]
    public void Calculate_RowsWrapWidthOverride_WrapsAtItNotAtTheAvailableWidth()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(3), Rows with { WrapWidthOverride = 310 }, new Size(1000, 500));
        Assert.Equal<double>([0, 107, 214], layout.Bounds.Select(bounds => bounds.X).ToArray());
        Assert.Equal(new Size(310, 97), layout.Extent);
    }

    // At 125%, 344 is 430 device pixels, a spacing of 10 is 12.5, which rounds to 12, and the target height, 187.5,
    // rounds to the even 188. Two 3:2 items are 282 + 12 + 282 there: (430 − 12) / 3 = 139.33 high, 209 wide each
    [Fact]
    public void Calculate_RowsAtAFractionalScale_PutsWidthsHeightsAndGapsOnWholeDevicePixels()
    {
        var layout = new GalleryLayout();
        layout.Calculate([Item(300, 200), Item(300, 200), Item(100, 100)], Rows with { LayoutScale = 1.25 },
            new Size(344, 500));
        Assert.Equal<double>([0, 221, 0], DevicePixels(layout.Bounds.Select(bounds => bounds.X), 1.25));
        Assert.Equal<double>([0, 0, 151], DevicePixels(layout.Bounds.Select(bounds => bounds.Y), 1.25)); // 139 + 12
        Assert.Equal<double>([209, 209, 188], DevicePixels(layout.Bounds.Select(bounds => bounds.Width), 1.25));
        Assert.Equal<double>([139, 139, 188], DevicePixels(layout.Bounds.Select(bounds => bounds.Height), 1.25));
        Assert.Equal(339, DevicePixels(layout.Extent.Height, 1.25)); // 151 + 188
        Assert.Equal(344, layout.Extent.Width);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2)]
    [InlineData(2.5)]
    public void Calculate_RowsVariedItemsAtAnyScale_EndsEveryFullRowAtTheWidthOnDevicePixels(double scale)
    {
        var layout = new GalleryLayout();
        layout.Calculate(Varied(300), Rows with { LayoutScale = scale }, new Size(1000, 500));
        var bounds = layout.Bounds;

        AssertOnDevicePixels(bounds, scale);
        for (var i = 1; i < bounds.Count; i++)
        {
            Assert.True(bounds[i].Y >= bounds[i - 1].Y, $"Item {i} starts above item {i - 1}");
        }

        var rows = bounds.GroupBy(rect => rect.Y).Select(row => row.ToArray()).ToArray();
        Assert.Equal(57, rows.Length);
        foreach (var row in rows[..^1])
        {
            Assert.Equal(0, row[0].X);
            Assert.Equal(DevicePixels(1000, scale), DevicePixels(row[^1].Right, scale));
            Assert.All(row, rect => Assert.Equal(row[0].Height, rect.Height));
            Assert.True(DevicePixels(row[0].Height, scale) <= Math.Round(150 * scale));
            for (var i = 1; i < row.Length; i++)
            {
                Assert.Equal(Math.Round(10 * scale), DevicePixels(row[i].X - row[i - 1].Right, scale));
            }
        }

        var last = rows[^1]; // the last two items are both 1:3 after the clamp and do not fill a row
        Assert.Equal(2, last.Length);
        Assert.All(last, rect => Assert.Equal(Math.Round(150 * scale), DevicePixels(rect.Height, scale)));
        Assert.Equal(last[0].Bottom, layout.Extent.Height, 6);
    }

    // The design: ItemSpacing is the gap between the items of a row, LineSpacing the gap between rows
    [Fact]
    public void Calculate_RowsWithDifferentSpacings_PutsItemSpacingBetweenItemsAndLineSpacingBetweenRows()
    {
        var layout = new GalleryLayout();
        layout.Calculate(Squares(4), Rows with { ItemSpacing = 6, LineSpacing = 20 }, new Size(306, 500));
        // 150 + 6 + 150 is not wider than 306, and the third stays in the row: (306 - 12) / 3 = 98 high
        Assert.Equal([new Rect(0, 0, 98, 98), new Rect(104, 0, 98, 98), new Rect(208, 0, 98, 98),
            new Rect(0, 118, 150, 150)], layout.Bounds);
        Assert.Equal(new Size(306, 268), layout.Extent);
    }

    // The seven's tops in 430 are 0, 0, 150, 150, 150, 251, 251
    [Theory]
    [InlineData(75, 0)]   // as near 0 as 150: the lowest index
    [InlineData(76, 2)]   // the first item of the second row
    [InlineData(200, 2)]
    [InlineData(201, 5)]
    [InlineData(5000, 5)]
    public void IndexNearest_Rows_PicksTheFirstItemOfTheRowWhoseTopIsNearest(double position, int expected)
    {
        var layout = new GalleryLayout();
        layout.Calculate(SevenInRows(), Rows, new Size(430, 500));
        Assert.Equal(expected, layout.IndexNearest(position));
    }

    [Fact]
    public void IndicesIn_RowsAreaOverTheSecondRow_ReturnsThatRow()
    {
        var layout = new GalleryLayout();
        layout.Calculate(SevenInRows(), Rows, new Size(430, 500));
        Assert.Equal((2, 4), layout.IndicesIn(new Rect(0, 145, 430, 10))); // 145 to 155: the first row ends at 140
    }

    [Fact]
    public void Calculate_RowsCalculatedAgain_AllocatesNothing()
    {
        var items = Squares(500);
        var layout = new GalleryLayout();
        layout.Calculate(items, Rows, new Size(1000, 500));

        // Another width, so every item is placed again rather than kept
        var before = GC.GetAllocatedBytesForCurrentThread();
        layout.Calculate(items, Rows, new Size(990, 500));

        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>A list that counts how often its items are read.</summary>
    private sealed class CountingItems(object?[] items) : IReadOnlyList<object?>
    {
        public int Reads { get; private set; }

        public int Count => items.Length;

        public object? this[int index]
        {
            get
            {
                Reads++;
                return items[index];
            }
        }

        public IEnumerator<object?> GetEnumerator()
        {
            foreach (var item in items)
            {
                Reads++;
                yield return item;
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static void AssertSameAsAFreshLayout(GalleryLayout layout, IReadOnlyList<object?> items,
        GalleryLayoutOptions options, Size availableSize)
    {
        var fresh = new GalleryLayout();
        fresh.Calculate(items, options, availableSize);
        Assert.Equal(fresh.Bounds, layout.Bounds);
        Assert.Equal(fresh.Extent, layout.Extent);
    }

    [Theory]
    [InlineData(GalleryDisplayMode.Masonry)]
    [InlineData(GalleryDisplayMode.Rows)]
    public void Calculate_TilesCalculatedAgainWithNothingChanged_KeepsThePlacementWithoutReadingAnItem(
        GalleryDisplayMode displayMode)
    {
        var options = Masonry with { DisplayMode = displayMode, LayoutScale = 1.5 };
        var items = new CountingItems(Varied(200));
        var layout = new GalleryLayout();
        layout.Calculate(items, options, new Size(1000, 500));
        var bounds = layout.Bounds.ToArray();
        var extent = layout.Extent;

        // Other test classes run at the same time and give their items details, which makes this layout read its
        // items again. So measure a pair of calls during which no item anywhere was given details
        long version;
        int before;
        do
        {
            version = GalleryItemViewModel.DetailsVersion;
            layout.Calculate(items, options, new Size(1000, 500));
            before = items.Reads;
            layout.Calculate(items, options, new Size(1000, 500));
        } while (version != GalleryItemViewModel.DetailsVersion);

        Assert.Equal(before, items.Reads);
        Assert.Equal(bounds, layout.Bounds);
        Assert.Equal(extent, layout.Extent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(250)]
    [InlineData(499)]
    public void Calculate_MasonryAfterAnItemGetsDetails_PlacesAsAFreshLayoutDoes(int index)
    {
        var options = Masonry with { LayoutScale = 1.5 };
        var items = Varied(500);
        var late = new GalleryItemViewModel();
        items[index] = late;
        var layout = new GalleryLayout();
        layout.Calculate(items, options, new Size(1000, 500));

        late.SetDetails(new GalleryFileDetails(300, 2000));
        layout.Calculate(items, options, new Size(1000, 500));

        AssertSameAsAFreshLayout(layout, items, options, new Size(1000, 500));
        AssertOnDevicePixels(layout.Bounds, 1.5);
    }

    [Fact]
    public void Calculate_MasonryAfterDetailsThatLeaveTheHeightAsItWas_KeepsEveryBound()
    {
        var items = Varied(100);
        var late = new GalleryItemViewModel();
        items[40] = late;
        var layout = new GalleryLayout();
        layout.Calculate(items, Masonry, new Size(1000, 500));
        var bounds = layout.Bounds.ToArray();
        var extent = layout.Extent;

        late.SetDetails(new GalleryFileDetails(640, 640)); // a square, as an item without details is placed
        layout.Calculate(items, Masonry, new Size(1000, 500));

        Assert.Equal(bounds, layout.Bounds);
        Assert.Equal(extent, layout.Extent);
    }

    [Fact]
    public void Calculate_RowsAfterAnItemGetsDetails_PlacesAsAFreshLayoutDoes()
    {
        var items = Varied(200);
        var late = new GalleryItemViewModel();
        items[90] = late;
        var layout = new GalleryLayout();
        layout.Calculate(items, Rows, new Size(1000, 500));

        late.SetDetails(new GalleryFileDetails(4000, 1000));
        layout.Calculate(items, Rows, new Size(1000, 500));

        AssertSameAsAFreshLayout(layout, items, Rows, new Size(1000, 500));
    }

    [Theory]
    [InlineData(GalleryDisplayMode.Masonry)]
    [InlineData(GalleryDisplayMode.Rows)]
    public void Calculate_TilesAfterInvalidateItems_PlacesTheListAsItIsNow(GalleryDisplayMode displayMode)
    {
        var options = Masonry with { DisplayMode = displayMode };
        var items = Varied(200).ToList();
        var layout = new GalleryLayout();
        layout.Calculate(items, options, new Size(1000, 500));

        // As many items as before, and none given details since
        var moved = items[30];
        items.RemoveAt(30);
        items.Insert(120, moved);
        layout.InvalidateItems();
        layout.Calculate(items, options, new Size(1000, 500));

        AssertSameAsAFreshLayout(layout, items, options, new Size(1000, 500));
    }

    [Theory]
    [InlineData(GalleryDisplayMode.Masonry, 60)]
    [InlineData(GalleryDisplayMode.Masonry, 199)]
    [InlineData(GalleryDisplayMode.Rows, 60)]
    public void Calculate_TilesWithAnItemRemoved_PlacesTheItemsLeft(GalleryDisplayMode displayMode, int index)
    {
        var options = Masonry with { DisplayMode = displayMode };
        var items = Varied(200).ToList();
        var layout = new GalleryLayout();
        layout.Calculate(items, options, new Size(1000, 500));

        items.RemoveAt(index);
        layout.Calculate(items, options, new Size(1000, 500));

        Assert.Equal(199, layout.Bounds.Count);
        AssertSameAsAFreshLayout(layout, items, options, new Size(1000, 500));
    }

    [Theory]
    [InlineData(GalleryDisplayMode.Masonry)]
    [InlineData(GalleryDisplayMode.Rows)]
    public void Calculate_TilesAtAnotherWidthItemSizeOrScale_PlacesEveryItemAgain(GalleryDisplayMode displayMode)
    {
        var options = Masonry with { DisplayMode = displayMode };
        var items = Varied(200);
        var layout = new GalleryLayout();
        layout.Calculate(items, options, new Size(1000, 500));

        layout.Calculate(items, options, new Size(700, 500));
        AssertSameAsAFreshLayout(layout, items, options, new Size(700, 500));

        layout.Calculate(items, options with { ItemHeight = 120 }, new Size(700, 500));
        AssertSameAsAFreshLayout(layout, items, options with { ItemHeight = 120 }, new Size(700, 500));

        layout.Calculate(items, options with { LayoutScale = 1.25 }, new Size(700, 500));
        AssertSameAsAFreshLayout(layout, items, options with { LayoutScale = 1.25 }, new Size(700, 500));
    }

    [Fact]
    public void Calculate_MasonryAfterRowsAndAfterTheDockedStrip_PlacesMasonryAgain()
    {
        var items = Varied(100);
        var layout = new GalleryLayout();
        layout.Calculate(items, Masonry, new Size(1000, 500));

        layout.Calculate(items, Rows, new Size(1000, 500));
        layout.Calculate(items, Masonry, new Size(1000, 500));
        AssertSameAsAFreshLayout(layout, items, Masonry, new Size(1000, 500));

        layout.Calculate(items, Docked, new Size(1000, 100));
        layout.Calculate(items, Masonry, new Size(1000, 500));
        AssertSameAsAFreshLayout(layout, items, Masonry, new Size(1000, 500));
    }

    [Fact]
    public void Calculate_MasonryAfterClear_PlacesEveryItemAgain()
    {
        var items = Varied(50);
        var layout = new GalleryLayout();
        layout.Calculate(items, Masonry, new Size(1000, 500));

        layout.Clear();
        layout.Calculate(items, Masonry, new Size(1000, 500));

        AssertSameAsAFreshLayout(layout, items, Masonry, new Size(1000, 500));
    }

    private static readonly Size MasonrySize = new(1000, 500);

    /// <summary>
    /// <see cref="Varied"/> with item 10 not read yet, placed in Masonry and kept placed through item 60.
    /// </summary>
    private static (GalleryLayout Layout, object?[] Items, GalleryItemViewModel Unread) LockedMasonry(int count = 200)
    {
        var items = Varied(count);
        var unread = new GalleryItemViewModel();
        items[10] = unread;
        var layout = new GalleryLayout();
        layout.Calculate(items, Masonry, MasonrySize);
        layout.KeepPlacedThrough(60);
        return (layout, items, unread);
    }

    /// <summary>The items with item 10 a square, as it was placed before it was read.</summary>
    private static object?[] AsPlacedWhileUnread(IEnumerable<object?> items)
    {
        var copy = items.ToArray();
        copy[10] = Item(100, 100);
        return copy;
    }

    [Fact]
    public void Calculate_MasonryAfterDetailsForLockedItems_KeepsEveryBound()
    {
        var items = Varied(200);
        GalleryItemViewModel unread = new(), other = new();
        items[10] = unread;
        items[50] = other;
        var layout = new GalleryLayout();
        layout.Calculate(items, Masonry, MasonrySize);
        layout.KeepPlacedThrough(60);
        var bounds = layout.Bounds.ToArray();
        var extent = layout.Extent;

        unread.SetDetails(new GalleryFileDetails(300, 2000));
        other.SetDetails(new GalleryFileDetails(4000, 1000));
        layout.Calculate(items, Masonry, MasonrySize);

        Assert.Equal(bounds, layout.Bounds);
        Assert.Equal(extent, layout.Extent);
    }

    [Fact]
    public void Calculate_MasonryAfterDetailsPastTheLock_PlacesThemAsIfTheLockedItemsWereAsPlaced()
    {
        var (layout, items, unread) = LockedMasonry();
        var past = new GalleryItemViewModel();
        items[150] = past;
        layout.InvalidateItems(150);
        layout.Calculate(items, Masonry, MasonrySize);

        unread.SetDetails(new GalleryFileDetails(300, 2000));
        past.SetDetails(new GalleryFileDetails(300, 2000));
        layout.Calculate(items, Masonry, MasonrySize);

        AssertSameAsAFreshLayout(layout, AsPlacedWhileUnread(items), Masonry, MasonrySize);
    }

    [Fact]
    public void KeepPlacedThrough_ASmallerIndexLater_DoesNotShrinkTheLock()
    {
        var (layout, items, unread) = LockedMasonry();
        var bounds = layout.Bounds.ToArray();

        layout.KeepPlacedThrough(5);
        unread.SetDetails(new GalleryFileDetails(300, 2000));
        layout.Calculate(items, Masonry, MasonrySize);

        Assert.Equal(bounds, layout.Bounds);
    }

    [Theory]
    [InlineData("width")]
    [InlineData("itemSize")]
    [InlineData("scale")]
    [InlineData("rows")]
    [InlineData("docked")]
    [InlineData("clear")]
    [InlineData("list")]
    public void Calculate_MasonryAfterALift_PlacesEveryItemFromItsDetails(string lift)
    {
        var (layout, items, unread) = LockedMasonry();
        unread.SetDetails(new GalleryFileDetails(300, 2000));

        IReadOnlyList<object?> placed = items;
        switch (lift)
        {
            case "width":
                layout.Calculate(items, Masonry, new Size(700, 500));
                break;
            case "itemSize":
                layout.Calculate(items, Masonry with { ItemHeight = 120 }, MasonrySize);
                break;
            case "scale":
                layout.Calculate(items, Masonry with { LayoutScale = 1.25 }, MasonrySize);
                break;
            case "rows":
                layout.Calculate(items, Rows, MasonrySize);
                break;
            case "docked":
                layout.Calculate(items, Docked, new Size(1000, 100));
                break;
            case "clear":
                layout.Clear();
                break;
            case "list":
                placed = items.ToArray();
                break;
        }

        layout.Calculate(placed, Masonry, MasonrySize);

        AssertSameAsAFreshLayout(layout, placed, Masonry, MasonrySize);
    }

    [Fact]
    public void Calculate_MasonryAfterAnInsertInsideTheLock_KeepsTheItemsBeforeItAndPlacesTheRestFromDetails()
    {
        var (layout, array, unread) = LockedMasonry();
        var items = array.ToList(); // another list object, which lifts the lock: place it once, then lock it
        layout.Calculate(items, Masonry, MasonrySize);
        layout.KeepPlacedThrough(60);
        var before = layout.Bounds.Take(30).ToArray();

        unread.SetDetails(new GalleryFileDetails(300, 2000));
        items.Insert(30, Item(100, 300));
        layout.InvalidateItems(30);
        layout.Calculate(items, Masonry, MasonrySize);

        Assert.Equal(before, layout.Bounds.Take(30));
        AssertSameAsAFreshLayout(layout, AsPlacedWhileUnread(items), Masonry, MasonrySize);
    }

    [Fact]
    public void Calculate_MasonryAfterAnEditPastTheLock_KeepsTheWholeLock()
    {
        var (layout, array, unread) = LockedMasonry();
        var items = array.ToList();
        layout.Calculate(items, Masonry, MasonrySize);
        layout.KeepPlacedThrough(60);
        var before = layout.Bounds.Take(61).ToArray();

        items.RemoveAt(150);
        layout.InvalidateItems(150);
        unread.SetDetails(new GalleryFileDetails(300, 2000));
        layout.Calculate(items, Masonry, MasonrySize);

        Assert.Equal(before, layout.Bounds.Take(61));
    }

    [Fact]
    public void Calculate_MasonryListShorterThanTheLock_PlacesWithoutThrowing()
    {
        var items = Varied(200).ToList();
        var layout = new GalleryLayout();
        layout.Calculate(items, Masonry, MasonrySize);
        layout.KeepPlacedThrough(150);

        items.RemoveRange(20, 180);
        layout.InvalidateItems(20);
        layout.Calculate(items, Masonry, MasonrySize);

        Assert.Equal(20, layout.Bounds.Count);
        AssertSameAsAFreshLayout(layout, items, Masonry, MasonrySize);
    }

    [Fact]
    public void KeepPlacedThrough_InRows_ChangesNothing()
    {
        var items = Varied(200);
        var unread = new GalleryItemViewModel();
        items[10] = unread;
        var layout = new GalleryLayout();
        layout.Calculate(items, Rows, MasonrySize);

        layout.KeepPlacedThrough(60);
        unread.SetDetails(new GalleryFileDetails(300, 2000));
        layout.Calculate(items, Rows, MasonrySize);

        AssertSameAsAFreshLayout(layout, items, Rows, MasonrySize);
    }
}
