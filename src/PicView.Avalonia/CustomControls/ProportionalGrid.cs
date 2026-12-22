using Avalonia;
using Avalonia.Controls;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// A <see cref="Grid"/> that asks for the width at which each star column fits its content in its share. A
/// <see cref="Grid"/> asks only for the sum of its columns' content, so two equal columns holding 170 and 130 ask for
/// 300 and are given 150 each, which cuts the wider one. This one asks for 340, which is what an
/// <see cref="AdaptiveView"/> needs to tell whether a layout fits.
/// </summary>
/// <remarks>
/// It asks for that width however much room it is given, as a <c>MaxWidth</c> above it keeps it from ever being measured
/// with no limit; what it asks for is still held to the room it has. A child that spans star and auto columns
/// together is left to the <see cref="Grid"/>'s own measure.
/// </remarks>
public class ProportionalGrid : Grid
{
    protected override Type StyleKeyOverride => typeof(Grid);

    /// <summary>
    /// The pseudo class of a grid that <see cref="StacksWhenNarrow"/> while its columns do not fit its width.
    /// </summary>
    public const string StackedPseudoClass = ":stacked";

    /// <summary>
    /// Whether the grid stacks its columns on its own when they do not fit its width, so a section of an
    /// <see cref="AdaptiveView"/> that needs more width than the rest does not turn the whole view compact. Its styles
    /// lay out the stacked layout under <c>:stacked</c>, and it asks only for the width its stacked layout needs.
    /// </summary>
    public bool StacksWhenNarrow { get; set; }

    /// <summary>
    /// Whether the grid shows its stacked layout.
    /// </summary>
    public bool IsStacked => PseudoClasses.Contains(StackedPseudoClass);

    /// <summary>
    /// The width at which every child fits in its columns, as of the last measure.
    /// </summary>
    public double NeededWidth { get; private set; }

    /// <summary>
    /// The width the grid was given at the last measure, after any <c>MaxWidth</c> above it or on it.
    /// </summary>
    public double GivenWidth { get; private set; }

    /// <summary>
    /// Whether every child fitted in its columns at the last measure. False when a <c>MaxWidth</c> keeps the grid
    /// narrower than it needs, though it asks for more.
    /// </summary>
    public bool FitsItsContent => NeededWidth <= GivenWidth + 0.5;

    protected override Size MeasureOverride(Size constraint)
    {
        // Before the grid measures its children at the widths it gives them
        GivenWidth = constraint.Width;
        if (!StacksWhenNarrow)
        {
            NeededWidth = MeasureNeededWidth(out _);
            var desired = base.MeasureOverride(constraint);
            return desired.WithWidth(Math.Max(desired.Width, NeededWidth));
        }

        // Its columns when they fit, else stacked. With no limit on its width it is never stacked, and asks for no
        // more than its widest child, which is all the stacked layout needs
        SetStacked(false);
        NeededWidth = MeasureNeededWidth(out var widestChild);
        if (NeededWidth > constraint.Width + 0.5)
        {
            SetStacked(true);
            NeededWidth = MeasureNeededWidth(out widestChild);
        }

        var measured = base.MeasureOverride(constraint);
        return measured.WithWidth(Math.Min(measured.Width, widestChild));
    }

    private void SetStacked(bool stacked)
    {
        if (IsStacked != stacked)
        {
            PseudoClasses.Set(StackedPseudoClass, stacked);
        }
    }

    // The width at which every child fits its own width in the columns it takes
    private double MeasureNeededWidth(out double widestChild)
    {
        // No limit unless the children are measured below
        widestChild = double.PositiveInfinity;
        var count = ColumnDefinitions.Count;
        if (count < 2)
        {
            return 0;
        }

        Span<double> columnWidths = count <= 16 ? stackalloc double[count] : new double[count];
        var totalStars = 0d;
        for (var i = 0; i < count; i++)
        {
            var width = ColumnDefinitions[i].Width;
            if (width.IsStar)
            {
                totalStars += width.Value;
            }
            else if (width.IsAbsolute)
            {
                columnWidths[i] = width.Value;
            }
        }

        if (totalStars <= 0)
        {
            return 0;
        }

        // The width of one star: the most any star column's content asks of it
        var perStar = 0d;
        widestChild = 0;
        foreach (var child in Children)
        {
            if (!child.IsVisible)
            {
                continue;
            }

            var first = Math.Clamp(GetColumn(child), 0, count - 1);
            var last = Math.Min(count - 1, first + Math.Max(1, GetColumnSpan(child)) - 1);
            var stars = 0d;
            var allStar = true;
            for (var i = first; i <= last; i++)
            {
                var width = ColumnDefinitions[i].Width;
                stars += width.IsStar ? width.Value : 0;
                allStar &= width.IsStar;
            }

            child.Measure(Size.Infinity);
            var childWidth = child.DesiredSize.Width;
            widestChild = Math.Max(widestChild, childWidth);
            if (allStar)
            {
                perStar = Math.Max(perStar, (childWidth - ColumnSpacing * (last - first)) / stars);
            }
            else if (first == last && ColumnDefinitions[first].Width.IsAuto)
            {
                // An auto column takes its widest child
                columnWidths[first] = Math.Max(columnWidths[first], childWidth);
            }
        }

        var fixedTotal = 0d;
        foreach (var width in columnWidths)
        {
            fixedTotal += width;
        }

        return perStar * totalStars + fixedTotal + ColumnSpacing * (count - 1);
    }
}
