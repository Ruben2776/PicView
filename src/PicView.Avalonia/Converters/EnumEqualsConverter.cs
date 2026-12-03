using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace PicView.Avalonia.Converters;

/// <summary>
/// Checks a radio item when the bound enum is the member named by the parameter, and sets the enum to that member when
/// the item is checked. Unchecking sets nothing, since the item checked in its place sets the value.
/// </summary>
public sealed class EnumEqualsConverter : IValueConverter
{
    public static readonly EnumEqualsConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Enum member && parameter is string name &&
        string.Equals(member.ToString(), name, StringComparison.Ordinal);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && parameter is string name && targetType.IsEnum &&
        Enum.TryParse(targetType, name, ignoreCase: false, out var member)
            ? member
            : BindingOperations.DoNothing;
}
