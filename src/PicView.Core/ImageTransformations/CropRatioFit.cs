namespace PicView.Core.ImageTransformations;

/// <summary>
/// Fits a locked aspect ratio to a resize in whole image pixels, as exact multiples of the ratio.
/// </summary>
public static class CropRatioFit
{
    /// <summary>
    /// The selection a handle drag gives at the ratio <paramref name="across"/>:<paramref name="down"/>. On each axis
    /// the edge the handle does not move stays put, or the middle when the handle moves neither edge on that axis.
    /// A corner follows the side the pointer changed most, relative to the origin. The result stays inside <paramref name="bounds"/> and is at
    /// least one ratio unit; with no room for one, <paramref name="origin"/> is kept.
    /// </summary>
    /// <param name="origin">The selection as the drag began, in pixels.</param>
    /// <param name="wantedWidth">The width the pointer asks for, in pixels; less than one when dragged past the other edge.</param>
    /// <param name="wantedHeight">The height the pointer asks for, in pixels.</param>
    /// <param name="bounds">Where the selection may lie, in pixels.</param>
    public static PixelArea Fit(PixelArea origin, double wantedWidth, double wantedHeight, PixelArea bounds,
        uint across, uint down, CropHandle handle)
    {
        ArgumentOutOfRangeException.ThrowIfZero(across);
        ArgumentOutOfRangeException.ThrowIfZero(down);

        var movesLeft = (handle & CropHandle.Left) != 0;
        var movesRight = (handle & CropHandle.Right) != 0;
        var movesTop = (handle & CropHandle.Top) != 0;
        var movesBottom = (handle & CropHandle.Bottom) != 0;

        var roomAcross = Room(origin.X, origin.Width, bounds.X, bounds.Width, movesLeft, movesRight);
        var roomDown = Room(origin.Y, origin.Height, bounds.Y, bounds.Height, movesTop, movesBottom);
        var maxUnits = Math.Min(roomAcross / across, roomDown / down);
        if (maxUnits == 0)
        {
            return origin;
        }

        var movesAcross = movesLeft || movesRight;
        var movesDown = movesTop || movesBottom;
        // A corner follows the side the pointer changed most, so dragging it sideways inward shrinks it
        var desired = movesAcross && movesDown
            ? Math.Abs(wantedWidth / origin.Width - 1) >= Math.Abs(wantedHeight / origin.Height - 1)
                ? wantedWidth / across
                : wantedHeight / down
            : movesAcross
                ? wantedWidth / across
                : wantedHeight / down;
        var units = (uint)Math.Clamp(Math.Round(desired, MidpointRounding.AwayFromZero), 1, maxUnits);
        var width = units * across;
        var height = units * down;

        return new PixelArea(
            Place(origin.X, origin.Width, width, bounds.X, bounds.Width, movesLeft, movesRight),
            Place(origin.Y, origin.Height, height, bounds.Y, bounds.Height, movesTop, movesBottom),
            width, height);
    }

    // The room on one axis from the edge that stays, or around the middle that stays, to the bounds
    private static uint Room(int start, uint length, int boundsStart, uint boundsLength, bool movesNear,
        bool movesFar)
    {
        long end = start + length;
        long boundsEnd = boundsStart + boundsLength;
        long room;
        if (movesNear && !movesFar)
        {
            room = end - boundsStart;
        }
        else if (movesFar && !movesNear)
        {
            room = boundsEnd - start;
        }
        else
        {
            var center = start + length / 2.0;
            room = (long)Math.Floor(2 * Math.Min(center - boundsStart, boundsEnd - center));
        }

        return (uint)Math.Clamp(room, 0, uint.MaxValue);
    }

    private static int Place(int start, uint length, uint size, int boundsStart, uint boundsLength, bool movesNear,
        bool movesFar)
    {
        if (movesNear && !movesFar)
        {
            return (int)(start + length - size);
        }

        if (movesFar && !movesNear)
        {
            return start;
        }

        var placed = (long)Math.Round(start + length / 2.0 - size / 2.0, MidpointRounding.AwayFromZero);
        return (int)Math.Clamp(placed, boundsStart, boundsStart + boundsLength - size);
    }
}
