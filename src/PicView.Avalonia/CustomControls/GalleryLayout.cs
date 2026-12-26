using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Layout;
using PicView.Core.Gallery;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.CustomControls;

/// <summary>
///     What <see cref="GalleryLayout" /> reads from the panel it lays out for.
/// </summary>
/// <param name="LayoutScale">
///     Device pixels per DIP, as layout rounding uses it: <see cref="LayoutHelper.GetLayoutScale" /> of the panel.
/// </param>
/// <param name="DisplayMode">
///     How the Expanded Gallery lays out its items. The Docked Gallery ignores it.
/// </param>
/// <param name="WrapWidthOverride">
///     The width the Expanded Gallery wraps at instead of the available width. NaN, or not above 0, means not set.
/// </param>
[StructLayout(LayoutKind.Auto)]
public readonly record struct GalleryLayoutOptions(Orientation Orientation, bool IsExpanded, double ItemHeight,
    double ItemWidth, double ItemSpacing, double LineSpacing, double LayoutScale = 1,
    GalleryDisplayMode DisplayMode = GalleryDisplayMode.Grid, double WrapWidthOverride = double.NaN);

/// <summary>
///     Where each Gallery Item sits, and the offsets along the scroll axis that center or hold one.
///     The scroll axis is Y in the Expanded Gallery and in the vertical Docked Gallery, and X in the horizontal
///     Docked Gallery. In the Expanded Gallery every edge is on a whole device pixel, and an item's top never
///     decreases with its index.
///     <para>
///         The bounds are in the panel's coordinates. The offsets are the scroll viewer's, which scrolls over the
///         panel's margin too, as the Expanded Gallery has one: the items start that margin into what it scrolls.
///     </para>
///     <para>
///         Widths and spacings are whole device pixels, so along a row every item starts on a device pixel, where
///         layout rounding puts its container, and a width read later moves the items after it by whole device
///         pixels. The offsets that center an item there, and the moves of a view, are
///         whole device pixels too. A view that moves with the items then keeps each one it shows on its pixel: layout
///         rounds the strip's origin and each container on their own, and anything off the pixels would round them a
///         pixel apart. The side-docked strip stacks its items at their height, which is not rounded, so when the item
///         height is not a whole number of device pixels its items and centering offsets lie between them; sizes read
///         never move those items.
///     </para>
/// </summary>
public sealed class GalleryLayout
{
    /// <summary>
    ///     How far from a device pixel, in device pixels, an offset can be and still count as on it. Sums of widths
    ///     in DIPs carry rounding errors far below this.
    /// </summary>
    private const double OnPixelTolerance = 1e-6;

    private readonly List<Rect> _bounds = [];

    /// <summary>
    ///     The last <see cref="Calculate" />'s <see cref="GalleryLayoutOptions.LayoutScale" />.
    /// </summary>
    private double _scale = 1;

    /// <summary>
    ///     The Masonry placer's buffer for its columns' heights, kept so a layout calculated again allocates nothing.
    /// </summary>
    private double[] _columnHeights = [];

    /// <summary>
    ///     Whether the last <see cref="Calculate" /> placed the Expanded Gallery, whose items are searched by their top.
    /// </summary>
    private bool _searchesByTop;

    /// <summary>
    ///     Whether the bounds are a Masonry, Rows or spanning Grid placement that the next <see cref="Calculate" /> can keep. Scrolling
    ///     measures the panel at every step and moves no tile, so such a placement is kept for as long as what it was
    ///     made from stays the same: <see cref="_placedItems" />, <see cref="_placedOptions" />,
    ///     <see cref="_placedMode" /> and <see cref="_placedDetailsVersion" />.
    /// </summary>
    private bool _hasPlacement;

    private IReadOnlyList<object?>? _placedItems;
    private GalleryPlacementOptions _placedOptions;
    private GalleryDisplayMode _placedMode;

    /// <summary>
    ///     <see cref="GalleryItemViewModel.DetailsVersion" /> as it was just before the placement read the items.
    /// </summary>
    private long _placedDetailsVersion;

    /// <summary>
    ///     Whether <see cref="InvalidateItems" /> was called since the placement.
    /// </summary>
    private bool _itemsInvalidated;

    /// <summary>
    ///     How many Masonry or spanning Grid items from the start keep their bounds whatever details they are given: the
    ///     items the panel has shown, and every one before them, since an item's place depends on the items before it. Set by
    ///     <see cref="KeepPlacedThrough" />, cut back to an edit by <see cref="InvalidateItems" />, and back to 0
    ///     whenever the placement is made from scratch: other options, another display mode or list, or none kept.
    /// </summary>
    private int _lockedCount;

    /// <summary>
    ///     The bounds of every item, in item order. <see cref="Calculate" /> and <see cref="Clear" /> change the list
    ///     in place, so read it again after either.
    /// </summary>
    public IReadOnlyList<Rect> Bounds => _bounds;

    /// <summary>
    ///     The size the panel measures to. Its scroll viewer scrolls over this and the panel's margin.
    /// </summary>
    public Size Extent { get; private set; }

    /// <summary>
    ///     Whether the last <see cref="Calculate" /> scrolls along Y: it stacked the items in a single column, or placed
    ///     the Expanded Gallery.
    /// </summary>
    public bool ScrollsVertically { get; private set; }

    /// <summary>
    ///     Whether a panel with these properties scrolls along Y. That is the Expanded Gallery, whatever the
    ///     orientation and display mode, and the vertical Docked Gallery, which stacks its items in a single column;
    ///     the horizontal Docked Gallery scrolls along X.
    /// </summary>
    public static bool ScrollsVerticallyFor(Orientation orientation, bool isExpanded)
        => isExpanded || orientation == Orientation.Vertical;

    /// <summary>
    ///     Places every item, replacing the earlier bounds and extent. Masonry and Rows keep the earlier placement when
    ///     nothing it was made from changed: the same list with as many items, the same options and wrap width, no
    ///     <see cref="InvalidateItems" /> and no item given details since. The Grid keeps its placement the same way
    ///     when it spans items across columns. Masonry places again only from the first item whose height changed, and
    ///     neither it nor the spanning Grid ever before the items <see cref="KeepPlacedThrough" /> locked.
    /// </summary>
    /// <param name="items">
    ///     The items in order. Each is <see cref="GalleryLayoutOptions.ItemWidth" /> wide when that is set. Otherwise a
    ///     <see cref="GalleryItemViewModel" /> that has its details takes its width from their aspect ratio, and any
    ///     other item is a square. Each width is rounded to whole device pixels. The Expanded Gallery's Masonry and Rows
    ///     ignore <see cref="GalleryLayoutOptions.ItemWidth" /> and clamp the aspect ratio from 1/3 to 4. Its Grid
    ///     gives every item a cell of the same size, whatever its details, when the item width is set; otherwise each
    ///     item spans whole columns by its clamped aspect ratio (see <see cref="GridSpanPlacement" />).
    /// </param>
    /// <param name="options">The panel's layout properties.</param>
    /// <param name="availableSize">The size the panel was given.</param>
    public void Calculate(IReadOnlyList<object?> items, GalleryLayoutOptions options, Size availableSize)
    {
        ScrollsVertically = ScrollsVerticallyFor(options.Orientation, options.IsExpanded);
        _scale = options.LayoutScale > 0 && double.IsFinite(options.LayoutScale) ? options.LayoutScale : 1;
        _searchesByTop = options.IsExpanded;
        var wrapWidth = double.IsNaN(options.WrapWidthOverride) || options.WrapWidthOverride <= 0
            ? availableSize.Width
            : options.WrapWidthOverride;
        if (options.IsExpanded && (GalleryDisplayModes.ShowsTiles(options.DisplayMode) || SpansColumns(options)))
        {
            var placement = new GalleryPlacementOptions(wrapWidth, options.ItemHeight, options.ItemSpacing,
                options.LineSpacing, _scale);
            // Read before the items are, so details that arrive while they are read count as arriving after
            var detailsVersion = GalleryItemViewModel.DetailsVersion;
            var sameOptions = _hasPlacement && _placedMode == options.DisplayMode && _placedOptions == placement;
            if (sameOptions && !_itemsInvalidated && ReferenceEquals(_placedItems, items) &&
                _bounds.Count == items.Count && _placedDetailsVersion == detailsVersion)
            {
                return;
            }

            if (!sameOptions || !ReferenceEquals(_placedItems, items))
            {
                _lockedCount = 0;
            }

            if (options.DisplayMode is GalleryDisplayMode.Rows)
            {
                _bounds.Clear();
                Extent = RowsPlacement.Place(items, placement, _bounds);
            }
            else if (options.DisplayMode is GalleryDisplayMode.Grid)
            {
                Extent = GridSpanPlacement.Place(items, placement, _bounds, _lockedCount);
            }
            else
            {
                Extent = MasonryPlacement.Place(items, placement, _bounds, ref _columnHeights, sameOptions,
                    _lockedCount);
            }

            _hasPlacement = true;
            _placedItems = items;
            _placedOptions = placement;
            _placedMode = options.DisplayMode;
            _placedDetailsVersion = detailsVersion;
            _itemsInvalidated = false;
            return;
        }

        _bounds.Clear();
        ForgetPlacement();
        if (options.IsExpanded)
        {
            Extent = PlaceGrid(items, options, wrapWidth);
            return;
        }

        double position = 0;
        if (options.Orientation == Orientation.Vertical)
        {
            // Docked at a side: a single column, the items as wide as the strip
            for (var i = 0; i < items.Count; i++)
            {
                _bounds.Add(new Rect(0, position, availableSize.Width, options.ItemHeight));
                position += options.ItemHeight;
            }

            Extent = new Size(availableSize.Width, position);
            return;
        }

        // Docked at the top or the bottom: a single row, with no spacing
        foreach (var item in items)
        {
            var itemWidth = ItemWidthOf(item, options);
            _bounds.Add(new Rect(position, 0, itemWidth, options.ItemHeight));
            position += itemWidth;
        }

        Extent = new Size(position, options.ItemHeight);
    }

    /// <summary>
    ///     Places the Expanded Gallery's Grid when the item width is set (Square and Fill square): cells of
    ///     <see cref="GalleryLayoutOptions.ItemWidth" /> by the item height in even columns, filled row by row, whatever
    ///     the items' details; what is left of the width stays free at the right.
    ///     <see cref="GalleryLayoutOptions.ItemSpacing" /> is between the columns and
    ///     <see cref="GalleryLayoutOptions.LineSpacing" /> between the rows. All maths is in whole device pixels and
    ///     divided by the scale only when a <see cref="Rect" /> is made, so every edge is on a device pixel.
    /// </summary>
    /// <returns>The extent: the wrap width, or the one row without a usable one, by the bottom of the last row.</returns>
    private Size PlaceGrid(IReadOnlyList<object?> items, GalleryLayoutOptions options, double wrapWidth)
    {
        if (items.Count is 0)
        {
            return default;
        }

        var columnGap = Math.Round(options.ItemSpacing * _scale);
        var rowGap = Math.Round(options.LineSpacing * _scale);
        var rowHeight = Math.Max(1, Math.Round(options.ItemHeight * _scale));
        var cellWidth = Math.Max(1, Math.Round(options.ItemWidth * _scale));

        // Without a usable width nothing is ever wider than it: one row
        var wraps = double.IsFinite(wrapWidth) && wrapWidth > 0;
        var columns = items.Count;
        if (wraps)
        {
            var width = Math.Floor(wrapWidth * _scale + GalleryPlacementOptions.PixelTolerance);
            columns = Math.Max(1, (int)Math.Floor((width + columnGap) / (cellWidth + columnGap)));
        }

        for (var i = 0; i < items.Count; i++)
        {
            var column = i % columns;
            var row = i / columns;
            _bounds.Add(new Rect(column * (cellWidth + columnGap) / _scale, row * (rowHeight + rowGap) / _scale,
                cellWidth / _scale, rowHeight / _scale));
        }

        var rows = (items.Count + columns - 1) / columns;
        return new Size(wraps ? wrapWidth : (columns * cellWidth + (columns - 1) * columnGap) / _scale,
            (rows * rowHeight + (rows - 1) * rowGap) / _scale);
    }

    /// <summary>
    ///     Whether the Expanded Grid spans items across columns: its item width is not set, as for Uniform and
    ///     Uniform to fill.
    /// </summary>
    private static bool SpansColumns(GalleryLayoutOptions options) =>
        options.DisplayMode is GalleryDisplayMode.Grid && double.IsNaN(options.ItemWidth);

    /// <summary>
    ///     The item's width in whole device pixels: <see cref="GalleryLayoutOptions.ItemWidth" /> when that is set,
    ///     else from the aspect ratio of its details, else a square.
    /// </summary>
    private double ItemWidthOf(object? item, GalleryLayoutOptions options)
    {
        if (!double.IsNaN(options.ItemWidth))
        {
            return Snap(options.ItemWidth);
        }

        // Another thread replaces Details whole, so read it once and take width and height from that one read
        return item is GalleryItemViewModel { Details: { PixelHeight: > 0 } details }
            ? Snap(options.ItemHeight * ((double)details.PixelWidth / details.PixelHeight))
            : Snap(options.ItemHeight);
    }

    /// <summary>
    ///     Tells the layout that the items list changed in place: items were added, removed, replaced or moved. The
    ///     next <see cref="Calculate" /> then reads the items again, where it would otherwise keep a Masonry or Rows
    ///     placement of the same list with as many items. Details given to an item need no call.
    /// </summary>
    /// <param name="firstChangedIndex">
    ///     The first index the change touched. The Masonry or spanning Grid items before it stay locked; the lock ends there.
    /// </param>
    public void InvalidateItems(int firstChangedIndex = 0)
    {
        _itemsInvalidated = true;
        _lockedCount = Math.Min(_lockedCount, Math.Max(0, firstChangedIndex));
    }

    /// <summary>
    ///     Keeps the Masonry items, or the spanning Grid's rows, up to and including <paramref name="lastIndex" /> where
    ///     they are now, whatever details they are given later, as the panel does for the items it shows. The lock only
    ///     grows, until the placement is made again from scratch. Does nothing in other layouts.
    /// </summary>
    public void KeepPlacedThrough(int lastIndex)
    {
        if (_hasPlacement && _placedMode is (GalleryDisplayMode.Masonry or GalleryDisplayMode.Grid) && lastIndex >= 0)
        {
            var locked = Math.Min(lastIndex + 1, _bounds.Count);
            if (_placedMode is GalleryDisplayMode.Grid && locked > 0)
            {
                // The rest of a shown row is shown too: widening or moving a tile beside a shown one would move it
                var rowTop = _bounds[locked - 1].Y;
                while (locked < _bounds.Count && _bounds[locked].Y == rowTop)
                {
                    locked++;
                }
            }

            _lockedCount = Math.Max(_lockedCount, locked);
        }
    }

    /// <summary>
    ///     Forgets what the bounds were placed from, so the next <see cref="Calculate" /> places every item.
    /// </summary>
    private void ForgetPlacement()
    {
        _hasPlacement = false;
        _placedItems = null;
        _itemsInvalidated = false;
        _lockedCount = 0;
    }

    /// <summary>
    ///     Forgets the bounds and the extent, so the layout is as new.
    /// </summary>
    public void Clear()
    {
        _bounds.Clear();
        ForgetPlacement();
        Extent = default;
        ScrollsVertically = false;
        _scale = 1;
        _searchesByTop = false;
    }

    /// <summary>
    ///     The item's center along the scroll axis.
    /// </summary>
    /// <param name="index">An index into <see cref="Bounds" />.</param>
    public double Middle(int index)
    {
        var bounds = _bounds[index];
        return ScrollsVertically ? bounds.Center.Y : bounds.Center.X;
    }

    /// <summary>
    ///     The scroll offset that puts the item in the middle of a view, clamped to what the view can scroll over: the
    ///     extent and the panel's margin around it. It moves by exactly as much as the item when sizes read before it
    ///     move it. It is on whole device pixels, a fraction of a pixel off the exact middle at most, wherever the item
    ///     starts on one: everywhere but a side-docked strip whose item height is not a whole number of them.
    /// </summary>
    /// <param name="index">An index into <see cref="Bounds" />.</param>
    /// <param name="viewportLength">The length of the view along the scroll axis.</param>
    /// <param name="marginBefore">The panel's margin before its items along the scroll axis.</param>
    /// <param name="marginAfter">The panel's margin after its items along the scroll axis.</param>
    public double CenterOffset(int index, double viewportLength, double marginBefore = 0, double marginAfter = 0)
        => HoldOffsetOnDevicePixels(index, 0, viewportLength, marginBefore, marginAfter);

    /// <summary>
    ///     The scroll offset that puts the item at a distance from the middle of a view, clamped to what the view can
    ///     scroll over: the extent and the panel's margin around it. It is exact, not rounded to device pixels: a held
    ///     view is where the user scrolled, often between pixels, and the panel tells from the exact offset whether the
    ///     view has to move at all. When it does, a view on pixels moves to <see cref="HoldOffsetOnDevicePixels" />, and
    ///     a view between pixels moves to <see cref="OnDevicePixels" /> of this offset and holds from where it lands.
    /// </summary>
    /// <param name="index">An index into <see cref="Bounds" />.</param>
    /// <param name="distanceFromMiddle">How far the item's middle is past the middle of the view. Negative when before it.</param>
    /// <param name="viewportLength">The length of the view along the scroll axis.</param>
    /// <param name="marginBefore">The panel's margin before its items along the scroll axis.</param>
    /// <param name="marginAfter">The panel's margin after its items along the scroll axis.</param>
    public double HoldOffset(int index, double distanceFromMiddle, double viewportLength, double marginBefore = 0,
        double marginAfter = 0)
        => Clamp(marginBefore + Middle(index) - distanceFromMiddle - viewportLength / 2, viewportLength, marginBefore,
            marginAfter);

    /// <summary>
    ///     <see cref="HoldOffset" /> on whole device pixels, a fraction of a pixel off it at most. It moves by exactly as
    ///     much as the item when sizes read before it move it, and its rounding never adds up over many changes of the
    ///     view's length, as a window resized a pixel at a time makes, since the item's distance stays exact.
    /// </summary>
    /// <inheritdoc cref="HoldOffset" />
    public double HoldOffsetOnDevicePixels(int index, double distanceFromMiddle, double viewportLength,
        double marginBefore = 0, double marginAfter = 0)
    {
        // The item starts on a device pixel, unless it is in a side-docked strip whose item height is not a whole
        // number of them, so only what holding adds to its start is rounded. Rounding the sum would round a half pixel
        // up or down by the start's parity
        var bounds = _bounds[index];
        var (start, length) = ScrollsVertically ? (bounds.Y, bounds.Height) : (bounds.X, bounds.Width);
        return Clamp(start + Snap(marginBefore + length / 2 - distanceFromMiddle - viewportLength / 2),
            viewportLength, marginBefore, marginAfter);
    }

    /// <summary>
    ///     The index of the item whose <see cref="Middle" /> is nearest the position in the Docked Gallery, or whose
    ///     top is nearest in the Expanded Gallery. When two are equally near, or several share a top as a row does,
    ///     the lowest index wins.
    /// </summary>
    /// <returns>The index, or -1 when there are no bounds.</returns>
    public int IndexNearest(double position)
    {
        if (_bounds.Count is 0)
        {
            return -1;
        }

        // The search position never decreases with the index, so the nearest is next to where the position would go
        var after = FirstIndexAtOrAfter(position);
        if (after == 0)
        {
            return 0;
        }

        if (after == _bounds.Count)
        {
            return FirstIndexAtOrAfter(SearchPosition(_bounds.Count - 1));
        }

        var before = SearchPosition(after - 1);
        return position - before <= SearchPosition(after) - position ? FirstIndexAtOrAfter(before) : after;
    }

    /// <summary>
    ///     The first and last index of the items that intersect the area, as the panel needs to realize them. Items
    ///     between the two can miss the area, as the items of a masonry's other columns do.
    /// </summary>
    /// <returns>(-1, -1) when none intersect.</returns>
    public (int First, int Last) IndicesIn(Rect area)
    {
        var first = -1;
        var last = -1;

        for (var i = 0; i < _bounds.Count; i++)
        {
            var bounds = _bounds[i];
            if (area.Intersects(bounds))
            {
                if (first is -1)
                {
                    first = i;
                }

                last = i;
            }
            else if (first is not -1)
            {
                // Early exit: We've completely passed the area
                var pastArea = ScrollsVertically ? bounds.Y > area.Bottom : bounds.X > area.Right;
                if (pastArea)
                {
                    break;
                }
            }
        }

        return (first, last);
    }

    /// <summary>
    ///     The first index whose search position, the <see cref="Middle" /> in the Docked Gallery and the top in the
    ///     Expanded Gallery, is not before the position, or the count when all are.
    ///     The search position never decreases with the index, so this is a binary search.
    /// </summary>
    private int FirstIndexAtOrAfter(double position)
    {
        var low = 0;
        var high = _bounds.Count;
        while (low < high)
        {
            var mid = low + (high - low) / 2;
            if (SearchPosition(mid) < position)
            {
                low = mid + 1;
            }
            else
            {
                high = mid;
            }
        }

        return low;
    }

    /// <summary>
    ///     What <see cref="IndexNearest" /> compares: the item's top in the Expanded Gallery, its
    ///     <see cref="Middle" /> in the Docked Gallery.
    /// </summary>
    private double SearchPosition(int index) => _searchesByTop ? _bounds[index].Y : Middle(index);

    /// <summary>
    ///     Where a view at <paramref name="offset" /> moves to on its way to <paramref name="target" />, on whole device
    ///     pixels: the target itself when it is on them, or else the pixel the view shows now moved by the whole device
    ///     pixels nearest the way there. A held view that the user left between pixels then moves by exactly as much
    ///     as the items do, when they move by whole device pixels.
    /// </summary>
    /// <param name="offset">The view's offset along the scroll axis now.</param>
    /// <param name="target">The offset the view should be at.</param>
    public double OnDevicePixels(double offset, double target)
    {
        if (IsOnDevicePixel(target))
        {
            return Snap(target);
        }

        // Layout shows an offset between pixels at its rounded pixel
        return Snap(offset) + Snap(target - offset);
    }

    /// <summary>
    ///     Whether an offset or position is on a whole device pixel, where layout rounding leaves it as it is.
    /// </summary>
    public bool IsOnDevicePixel(double value) => Math.Abs(Snap(value) - value) * _scale <= OnPixelTolerance;

    /// <summary>
    ///     Whether a view at <paramref name="other" /> shows another device pixel than a view at
    ///     <paramref name="offset" />. Layout shows each at its offset rounded to whole device pixels.
    /// </summary>
    public bool ShowsAnotherPixel(double offset, double other) => Math.Abs(Snap(other) - Snap(offset)) * _scale >= 0.5;

    /// <summary>
    ///     The value rounded to whole device pixels, as layout rounding rounds a position.
    /// </summary>
    private double Snap(double value) => LayoutHelper.RoundLayoutValue(value, _scale);

    /// <summary>
    ///     Keeps an offset within what the view can scroll to: from the start of the margin before the items to the end
    ///     of the margin after them. The end moves by as much as the extent does, and is on whole device pixels wherever
    ///     the extent is. It can be a pixel past the scroll viewer's own end, as at 150% with margins of 15, which layout
    ///     rounds one by one where this rounds their sum; the scroll viewer then stops the view at its end.
    /// </summary>
    private double Clamp(double offset, double viewportLength, double marginBefore, double marginAfter)
    {
        var extentLength = ScrollsVertically ? Extent.Height : Extent.Width;
        return Math.Clamp(offset, 0,
            Math.Max(0, extentLength + Snap(marginBefore + marginAfter - viewportLength)));
    }
}
