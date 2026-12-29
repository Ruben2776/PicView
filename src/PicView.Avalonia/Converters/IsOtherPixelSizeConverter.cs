using System.Globalization;
using Avalonia.Data.Converters;

namespace PicView.Avalonia.Converters;

/// <summary>
/// True when the text of a size box is anything other than the image's pixel size. Takes the text, then the pixel size.
/// </summary>
public sealed class IsOtherPixelSizeConverter : IMultiValueConverter
{
    public static readonly IsOtherPixelSizeConverter Instance = new();

    // Compared as numbers, since the box can hold the same size with a trailing space after a percentage is typed
    public object Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        values is [var text, uint pixelSize] &&
        !(uint.TryParse(text as string, NumberStyles.Integer, culture, out var size) && size == pixelSize);
}
