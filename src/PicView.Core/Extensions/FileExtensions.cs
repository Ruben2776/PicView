using System.Globalization;
using System.Numerics;

namespace PicView.Core.Extensions;

public static class FileExtensions
{
     private static ReadOnlySpan<char> Suffixes => ['B', 'K', 'M', 'G', 'T', 'P', 'E'];

     /// <summary>
     /// Returns the human-readable file size for an arbitrary, 64-bit file size
     /// The default format is "0.## XB", e.g. "4.2 KB" or "1.43 GB"
     /// </summary>
     /// <param name="fileSize">FileInfo.Length</param>
     /// <returns>A formatted string representing the file size with a suffix (e.g., "4.2 KB").</returns>
    public static string GetReadableFileSize(this long fileSize)
    {
        if (fileSize <= 0)
        {
            return "0 B";
        }

        var magnitude = BitOperations.Log2((ulong)fileSize) / 10;

        return magnitude is 0 ? FormatBytes(fileSize) : FormatWithSuffix(fileSize, magnitude);
    }

    /// <summary>
    /// The most characters <see cref="TryFormatReadableFileSize"/> writes: "1023.99 KB".
    /// </summary>
    public const int MaxReadableFileSizeLength = 10;

    /// <summary>
    /// Writes what <see cref="GetReadableFileSize"/> returns into <paramref name="destination"/>, without allocating
    /// a string for it. For text that is built into a longer string, such as the window title.
    /// </summary>
    /// <param name="fileSize">FileInfo.Length</param>
    /// <param name="destination">Where to write; <see cref="MaxReadableFileSizeLength"/> characters always fit.</param>
    /// <param name="charsWritten">The number of characters written.</param>
    /// <returns>False when <paramref name="destination"/> is too small.</returns>
    public static bool TryFormatReadableFileSize(this long fileSize, Span<char> destination, out int charsWritten)
    {
        if (destination.Length < MaxReadableFileSizeLength)
        {
            charsWritten = 0;
            return false;
        }

        if (fileSize <= 0)
        {
            "0 B".CopyTo(destination);
            charsWritten = 3;
            return true;
        }

        var magnitude = BitOperations.Log2((ulong)fileSize) / 10;
        if (magnitude is 0)
        {
            fileSize.TryFormat(destination, out var written);
            destination[written++] = ' ';
            destination[written++] = 'B';
            charsWritten = written;
            return true;
        }

        charsWritten = WriteWithSuffix(destination, GetSuffixLayout(fileSize, magnitude, out _));
        return true;
    }

    /// <summary>
    /// Formats a file size in bytes using string. String.Create for zero-allocation construction.
    /// </summary>
    private static string FormatBytes(long bytes)
    {
        // Calculate the length of the number string: floor(log10(n)) + 1
        // (bytes is > 0 here due to the check in GetReadableFileSize)
        var numLength = (int)Math.Floor(Math.Log10(bytes) + 1);
        
        // Total Length: Number + " B" (2 chars)
        var totalLength = numLength + 2;

        return string.Create(totalLength, bytes, (span, value) =>
        {
            // Write number
            value.TryFormat(span, out var written);
            
            // Write suffix
            span[written] = ' ';
            span[written + 1] = 'B';
        });
    }

    /// <summary>
    /// Formats with suffix using string.Create.
    /// Pre-calculates the layout to write directly into the final string memory.
    /// </summary>
    private static string FormatWithSuffix(long fileSize, int magnitude)
    {
        var state = GetSuffixLayout(fileSize, magnitude, out var totalLen);

        return string.Create(totalLen, state, static (span, s) => WriteWithSuffix(span, s));
    }

    /// <summary>
    /// Works out what <see cref="WriteWithSuffix"/> writes for a size of at least 1 KB, and how long it is.
    /// </summary>
    private static (long whole, int magnitude, bool hasDecimal, int firstDigit, bool showSecond, int secondDigit)
        GetSuffixLayout(long fileSize, int magnitude, out int totalLen)
    {
        var divisor = 1L << (magnitude * 10);
        var whole = fileSize / divisor;
        var fraction = fileSize % divisor;

        // 1. Calculate Decimal Part
        // We use double here to prevent overflow on 'fraction * 100' for Exabyte sizes
        // and to handle the percentage calculation simply.
        var decimalValue = 0;
        if (fraction > 0)
        {
            // At Exabyte sizes a fraction one byte below the divisor can round up to 100 in double,
            // which would write a non-digit as the first decimal. Truncation stays within two digits.
            decimalValue = Math.Min(99, (int)((double)fraction / divisor * 100));
        }

        // 2. Analyze formatting requirements
        var hasDecimal = decimalValue > 0;
        var firstDigit = decimalValue / 10;
        var secondDigit = decimalValue % 10;
        var showSecond = secondDigit > 0;

        // 3. Calculate Exact String Length
        // Since 'whole' is scaled by magnitude, it is always < 1024 (1-4 digits).
        var wholeLen = whole < 10 ? 1 : (whole < 100 ? 2 : whole < 1000 ? 3 : 4);
        
        // Base length: Whole + " X" + "B" (3 chars for suffix part)
        totalLen = wholeLen + 3;

        if (hasDecimal)
        {
            totalLen += 2; // + Separator + FirstDigit
            if (showSecond) totalLen += 1; // + SecondDigit
        }

        return (whole, magnitude, hasDecimal, firstDigit, showSecond, secondDigit);
    }

    /// <summary>
    /// Writes a size laid out by <see cref="GetSuffixLayout"/> and returns the number of characters written.
    /// </summary>
    private static int WriteWithSuffix(Span<char> span,
        (long whole, int magnitude, bool hasDecimal, int firstDigit, bool showSecond, int secondDigit) s)
    {
        var (num, mag, decimalPart, d1, showD2, d2) = s;

        // Write Whole Number
        num.TryFormat(span, out var written);

        // Write Decimals
        if (decimalPart)
        {
            // Write Separator
            span[written++] = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator[0];

            // Write First Digit
            span[written++] = (char)('0' + d1);

            // Write Second Digit
            if (showD2)
            {
                span[written++] = (char)('0' + d2);
            }
        }

        // Write Suffix
        span[written++] = ' ';
        span[written++] = Suffixes[mag];
        span[written++] = 'B';
        return written;
    }
}