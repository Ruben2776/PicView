using Avalonia;
using PicView.Core.Gallery;

namespace PicView.Avalonia.CustomControls;

/// <summary>
///     Places the Expanded Gallery's Grid when its items have no set width (Uniform and Uniform to fill): columns of one
///     width, as many as fit at <see cref="GalleryDefaults.GridCellWidthFactor" /> times the item size share the wrap
///     width, and rows of the item size. Each item spans as many whole columns as its clamped aspect ratio asks for,
///     at least one and at most a row. An item that does not fit in what is left of its row starts the next one, and
///     the item before it widens to the row's end, so every row but the last is filled. All maths is in whole device
///     pixels and divided by the scale only when a <see cref="Rect" /> is made, so every edge is on a device pixel and
///     an item's top never decreases with its index.
/// </summary>
internal static class GridSpanPlacement
{
    /// <summary>
    ///     Leaves every item's bounds in <paramref name="bounds" />.
    /// </summary>
    /// <param name="items">The items in order.</param>
    /// <param name="options">
    ///     The wrap width, item size and scale. <see cref="GalleryPlacementOptions.ItemSpacing" /> is between the
    ///     columns and <see cref="GalleryPlacementOptions.LineSpacing" /> between the rows.
    /// </param>
    /// <param name="bounds">Receives the bounds in item order. It is empty on entry.</param>
    /// <returns>The extent: the wrap width, or the one row without a usable one, by the bottom of the last row.</returns>
    internal static Size Place(IReadOnlyList<object?> items, GalleryPlacementOptions options, List<Rect> bounds)
    {
        if (items.Count is 0)
        {
            return default;
        }

        var scale = options.Scale;
        var columnGap = options.InDevicePixels(options.ItemSpacing);
        var rowGap = options.InDevicePixels(options.LineSpacing);
        var rowHeight = Math.Max(1, options.InDevicePixels(options.ItemSize));
        var columnWidth = Math.Max(1, options.InDevicePixels(options.ItemSize * GalleryDefaults.GridCellWidthFactor));

        // Without a usable width nothing is ever wider than it: one row, every item at its own span
        var columns = int.MaxValue;
        if (options.HasUsableWidth)
        {
            var width = options.WidthInDevicePixels;
            columns = Math.Max(1, (int)Math.Floor((width + columnGap) / (columnWidth + columnGap)));
            // The columns share the width; a part of a pixel a column is left over at the right
            columnWidth = Math.Max(1, Math.Floor((width - (columns - 1) * columnGap) / columns));
        }

        var pitch = columnWidth + columnGap;
        var rowRight = options.HasUsableWidth ? columns * pitch - columnGap : 0;
        double top = 0;
        var column = 0;
        double right = 0;

        for (var i = 0; i < items.Count; i++)
        {
            var span = SpanOf(items[i], rowHeight, columnWidth, columns);
            if (column > 0 && column + span > columns)
            {
                // The item before ends the row at its last column
                var last = bounds[^1];
                var lastLeft = Math.Round(last.X * scale);
                bounds[^1] = last.WithWidth((rowRight - lastLeft) / scale);
                column = 0;
                top += rowHeight + rowGap;
            }

            var left = column * pitch;
            var itemWidth = span * pitch - columnGap;
            bounds.Add(new Rect(left / scale, top / scale, itemWidth / scale, rowHeight / scale));
            right = Math.Max(right, left + itemWidth);
            column += span;
            if (column >= columns)
            {
                column = 0;
                if (i < items.Count - 1)
                {
                    top += rowHeight + rowGap;
                }
            }
        }

        return new Size(options.HasUsableWidth ? options.Width : right / scale, (top + rowHeight) / scale);
    }

    /// <summary>
    ///     How many columns the item spans: its width at the row height over a column's width, rounded half away from
    ///     zero, from 1 to <paramref name="columns" />. An item without details is a square.
    /// </summary>
    private static int SpanOf(object? item, double rowHeight, double columnWidth, int columns)
    {
        var span = Math.Round(rowHeight * GalleryPlacementOptions.AspectRatioOf(item) / columnWidth,
            MidpointRounding.AwayFromZero);
        return (int)Math.Clamp(span, 1, columns);
    }
}
