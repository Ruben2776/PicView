namespace PicView.Core.ImageTransformations;

/// <summary>Crop Selection geometry in whole pixels of the image as shown.</summary>
internal static class CropSelection
{
    internal static PixelArea IntoView(PixelArea selection, PixelArea visible)
    {
        var (x, width) = FitAxis(selection.X, selection.Width, visible.X, visible.Width);
        var (y, height) = FitAxis(selection.Y, selection.Height, visible.Y, visible.Height);
        return new PixelArea(x, y, width, height);
    }

    // A zoom or pan slides a selection that fits. For a longer selection, keep the visible portion,
    // or use the whole view on that axis when the selection lies entirely outside it.
    private static (int Start, uint Length) FitAxis(int start, uint length, int minimum, uint available)
    {
        var end = minimum + available;
        if (length <= available)
        {
            return ((int)Math.Clamp(start, minimum, end - length), length);
        }

        var from = Math.Max(minimum, start);
        var to = Math.Min(end, start + length);
        return to > from ? (from, (uint)(to - from)) : (minimum, available);
    }

    internal static PixelArea Move(PixelArea origin, double dx, double dy, PixelArea visible, uint width, uint height)
    {
        var x = MoveAxis(origin.X + dx, origin.Width, visible.X, visible.Width, width);
        var y = MoveAxis(origin.Y + dy, origin.Height, visible.Y, visible.Height, height);
        return origin with { X = x, Y = y };
    }

    // On an axis where the selection is larger than the view, it can still slide within the image.
    private static int MoveAxis(double wanted, uint length, int start, uint visible, uint image)
    {
        var position = Math.Round(wanted, MidpointRounding.AwayFromZero);
        return length <= visible
            ? (int)Math.Clamp(position, start, start + visible - length)
            : (int)Math.Clamp(position, 0, image - length);
    }

    /// <summary>
    /// The drag starts at <paramref name="origin"/>. An edge already outside the view may stay there
    /// while the user moves another edge, so include the original selection in the available room.
    /// </summary>
    internal static PixelArea Resize(PixelArea origin, CropHandle handle, double dx, double dy, PixelArea visible,
        (uint Across, uint Down)? ratio, bool shift)
    {
        var left = (handle & CropHandle.Left) != CropHandle.None;
        var right = (handle & CropHandle.Right) != CropHandle.None;
        var top = (handle & CropHandle.Top) != CropHandle.None;
        var bottom = (handle & CropHandle.Bottom) != CropHandle.None;
        var width = origin.Width + (left ? -dx : right ? dx : 0);
        var height = origin.Height + (top ? -dy : bottom ? dy : 0);
        var bounds = Include(visible, origin);

        if (ratio is { } locked)
        {
            return CropRatioFit.Fit(origin, width, height, bounds, locked.Across, locked.Down, handle);
        }

        if (shift && (left || right) && (top || bottom))
        {
            // Shift follows the longer requested side, even on a purely sideways drag. Limit both sides
            // together so a corner that reaches the edge of the view still makes a square.
            var anchorX = left ? origin.X + origin.Width : origin.X;
            var anchorY = top ? origin.Y + origin.Height : origin.Y;
            var roomX = left ? anchorX - bounds.X : bounds.X + bounds.Width - anchorX;
            var roomY = top ? anchorY - bounds.Y : bounds.Y + bounds.Height - anchorY;
            var wanted = Math.Round(Math.Max(width, height), MidpointRounding.AwayFromZero);
            var size = (uint)Math.Clamp(wanted, 1, Math.Min(roomX, roomY));
            return new PixelArea(left ? (int)(anchorX - size) : origin.X, top ? (int)(anchorY - size) : origin.Y,
                size, size);
        }

        var (x, w) = ResizeAxis(origin.X, origin.Width, left, width, bounds.X, bounds.Width);
        var (y, h) = ResizeAxis(origin.Y, origin.Height, top, height, bounds.Y, bounds.Height);
        return new PixelArea(x, y, w, h);
    }

    // Round the dragged edge and stop one image pixel short of the fixed edge, even if the pointer crosses it.
    private static (int Start, uint Length) ResizeAxis(int start, uint length, bool near, double wanted,
        int minimum, uint available)
    {
        if (near)
        {
            var end = start + (long)length;
            var edge = Math.Clamp(Math.Round(end - wanted, MidpointRounding.AwayFromZero), minimum, end - 1);
            return ((int)edge, (uint)(end - edge));
        }

        var far = Math.Clamp(Math.Round(start + wanted, MidpointRounding.AwayFromZero), start + 1L,
            minimum + (long)available);
        return (start, (uint)(far - start));
    }

    private static PixelArea Include(PixelArea visible, PixelArea origin)
    {
        var x = Math.Min(visible.X, origin.X);
        var y = Math.Min(visible.Y, origin.Y);
        var right = Math.Max(visible.X + visible.Width, origin.X + origin.Width);
        var bottom = Math.Max(visible.Y + visible.Height, origin.Y + origin.Height);
        return new PixelArea(x, y, (uint)(right - x), (uint)(bottom - y));
    }
}
