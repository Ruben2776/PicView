using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace PicView.Avalonia.Linux.WindowImpl;

/// <summary>
/// Turns a largest size that is not a number, which means that the window has no limit, into infinity. X11 and Wayland
/// are given the limits as numbers, and one that is not a number keeps the window from getting any larger.
/// </summary>
public sealed class NoLimitConverter : IValueConverter
{
    public static readonly NoLimitConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is double size && !double.IsNaN(size) ? size : double.PositiveInfinity;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        BindingOperations.DoNothing;
}
