using PicView.Core.Localization;

namespace PicView.Core.Titles;

public static class AspectRatioFormatter
{
        
    /// <summary>
    /// Generates a string representing the aspect ratio of an image based on its width and height.
    /// If the aspect ratio exceeds a certain limit, no aspect ratio is returned.
    /// </summary>
    /// <param name="width">The width of the image in pixels.</param>
    /// <param name="height">The height of the image in pixels.</param>
    /// <returns>A string representing the aspect ratio in the format "x:y", or an empty string if the ratio is too large.</returns>
    public static string FormatAspectRatio(uint width, uint height)
    {
        Span<char> buffer = stackalloc char[MaxAspectRatioLength];
        return TryFormatAspectRatio(width, height, buffer, out var charsWritten) && charsWritten > 0
            ? new string(buffer[..charsWritten])
            : string.Empty;
    }

    /// <summary>
    /// The most characters <see cref="TryFormatAspectRatio"/> writes: ", 48:18".
    /// </summary>
    public const int MaxAspectRatioLength = 7;

    /// <summary>
    /// Writes what <see cref="FormatAspectRatio"/> returns into <paramref name="destination"/>, without allocating
    /// a string for it. Nothing is written when the image has no size or its ratio is too large.
    /// </summary>
    /// <param name="width">The width of the image in pixels.</param>
    /// <param name="height">The height of the image in pixels.</param>
    /// <param name="destination">Where to write; <see cref="MaxAspectRatioLength"/> characters always fit.</param>
    /// <param name="charsWritten">The number of characters written, 0 when there is no ratio to show.</param>
    /// <returns>False when <paramref name="destination"/> is too small.</returns>
    public static bool TryFormatAspectRatio(uint width, uint height, Span<char> destination, out int charsWritten)
    {
        charsWritten = 0;
        if (width <= 0 || height <= 0)
        {
            return true;
        }

        var gcd = GCD(width, height);
        var aspectX = width / gcd;
        var aspectY = height / gcd;

        if (!IsAspectRatioWithinLimits(aspectX, aspectY))
        {
            return true;
        }

        if (destination.Length < MaxAspectRatioLength)
        {
            return false;
        }

        var written = 0;
        destination[written++] = ',';
        destination[written++] = ' ';

        aspectX.TryFormat(destination[written..], out var digits);
        written += digits;

        destination[written++] = ':';

        aspectY.TryFormat(destination[written..], out digits);
        written += digits;

        charsWritten = written;
        return true;
    }
    
    private const uint MaxAspectRatioX = 48;
    private const uint MaxAspectRatioY = 18;
    private static bool IsAspectRatioWithinLimits(uint x, uint y) => x <= MaxAspectRatioX && y <= MaxAspectRatioY;

    /// <summary>
    /// Calculates the Greatest Common Divisor (GCD) of two integers.
    /// </summary>
    /// <param name="x">The first integer.</param>
    /// <param name="y">The second integer.</param>
    /// <returns>The GCD of the two integers.</returns>
    // ReSharper disable once InconsistentNaming
    public static uint GCD(uint x, uint y)
    {
        while (true)
        {
            if (y == 0)
            {
                return x;
            }

            var x1 = x;
            x = y;
            y = x1 % y;
        }
    }
    
    

    /// <summary>
    /// Generates a formatted aspect ratio string based on the given width, height, and their greatest common divisor (GCD).
    /// The result includes the aspect ratio and a description of the orientation (landscape, portrait, or square).
    /// </summary>
    /// <param name="gcd">The greatest common divisor of the width and height.</param>
    /// <param name="width">The width dimension of the image or element.</param>
    /// <param name="height">The height dimension of the image or element.</param>
    /// <returns>A formatted string representing the aspect ratio and orientation.</returns>
    public static string GetFormattedAspectRatio(uint gcd, uint width, uint height)
    {
        var firstRatio = width / gcd;
        var secondRatio = height / gcd;

        var orientation = firstRatio == secondRatio 
            ? TranslationManager.Translation.Square 
            : firstRatio > secondRatio 
                ? TranslationManager.Translation.Landscape 
                : TranslationManager.Translation.Portrait;

        Span<char> buffer = stackalloc char[64];
        var charsWritten = 0;

        // Format the first ratio
        firstRatio.TryFormat(buffer, out var written);
        charsWritten += written;

        buffer[charsWritten++] = ':';

        secondRatio.TryFormat(buffer[charsWritten..], out written);
        charsWritten += written;

        buffer[charsWritten++] = ' ';
        buffer[charsWritten++] = '(';

        var orientationSpan = orientation.AsSpan();
        orientationSpan.CopyTo(buffer[charsWritten..]);
        charsWritten += orientationSpan.Length;

        buffer[charsWritten++] = ')';

        return new string(buffer[..charsWritten]);
    }
}