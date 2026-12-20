using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using PicView.Avalonia.Views.UC.Buttons;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// Compresses the toolbar's buttons from their preferred widths to their minimums,
/// then reserves room for a menu containing the overflowed buttons.
/// </summary>
public sealed class ResponsiveToolbarPanel : Panel
{
    private const double NavigationMinimum = 38;
    private const double NavigationCompact = 50;
    private const int MinimumOverflowActions = 2;
    private const double StandardMinimum = 26;
    private const double StandardCompact = 30;

    // Hidden controls lose their DesiredSize. Retain the natural size until they fit again.
    private readonly Dictionary<Control, Size> _overflow = [];
    private readonly HashSet<Control> _nextOverflow = [];

    public ResponsiveToolbarPanel()
    {
        Children.CollectionChanged += (_, _) =>
        {
            foreach (var child in _overflow.Keys)
            {
                child.IsVisible = true;
            }

            _overflow.Clear();
            _nextOverflow.Clear();
        };
    }

    internal Button? OverflowButton { get; set; }
    internal bool IsOverflowed(Control child) => _overflow.ContainsKey(child);

    private static bool IsNavigation(Control child) =>
        ContentOf(child) is PreviousToolbarButton or NextToolbarButton or SmallPreviousToolbarButton or SmallNextToolbarButton;

    // Only the toolbar adapts these widths. The picker and drag ghost keep the original sizes.
    internal static void PrepareButton(Button button)
    {
        if (double.IsNaN(button.Width) || button is TextIconButton)
        {
            // Keep the zoom editor and numbered arrows wide enough for their content.
            return;
        }

        button.MaxWidth = button.Width;
        button.MinWidth = button.Width > 38 ? NavigationMinimum : StandardMinimum;
        button.Width = double.NaN;
    }

    private static Control ContentOf(Control child) =>
        child is Border { Child: Button preview } ? preview : child;

    private Size NaturalSize(Control child) =>
        _overflow.TryGetValue(child, out var size) ? size : child.DesiredSize;

    private double Preferred(Control child)
    {
        var content = ContentOf(child);
        return double.IsFinite(content.MaxWidth) ? content.MaxWidth : NaturalSize(child).Width;
    }

    private double Minimum(Control child)
    {
        var content = ContentOf(child);
        return double.IsFinite(content.MaxWidth) ? content.MinWidth : NaturalSize(child).Width;
    }

    private double Compact(Control child) =>
        ContentOf(child).MinWidth switch
        {
            StandardMinimum => StandardCompact,
            NavigationMinimum => NavigationCompact,
            _ => Minimum(child)
        };

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0;
        double height = 0;
        foreach (var child in Children)
        {
            if (child.IsVisible)
            {
                child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            }
            else if (!_overflow.ContainsKey(child))
            {
                continue;
            }

            width += Preferred(child);
            height = Math.Max(height, NaturalSize(child).Height);
        }

        return new Size(Math.Min(width, availableSize.Width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double preferred = 0;
        double compact = 0;
        double minimum = 0;
        var actionCount = 0;
        foreach (var child in Children)
        {
            if (child.IsVisible || _overflow.ContainsKey(child))
            {
                if (child is Button)
                {
                    actionCount++;
                }

                preferred += Preferred(child);
                compact += Compact(child);
                minimum += Minimum(child);
            }
        }

        var available = finalSize.Width;
        _nextOverflow.Clear();
        if (minimum > available && actionCount >= MinimumOverflowActions && OverflowButton is { } menu)
        {
            available = Math.Max(0, available - menu.Width);
            // Take trailing actions first within each group, leaving Previous and Next until last.
            var overflowActions = 0;
            SelectOverflow(navigation: false);
            SelectOverflow(navigation: true);

            void SelectOverflow(bool navigation)
            {
                for (var i = Children.Count - 1; i >= 0; i--)
                {
                    if (minimum <= available && overflowActions >= MinimumOverflowActions)
                    {
                        break;
                    }

                    var child = Children[i];
                    if ((!child.IsVisible && !IsOverflowed(child)) || IsNavigation(child) != navigation)
                    {
                        continue;
                    }

                    _nextOverflow.Add(child);
                    // A drag preview takes space but cannot supply a menu action.
                    if (child is Button)
                    {
                        overflowActions++;
                    }

                    preferred -= Preferred(child);
                    compact -= Compact(child);
                    minimum -= Minimum(child);
                }
            }
        }

        if (OverflowButton is { } button)
        {
            var showMenu = _nextOverflow.Count > 0;
            if (button.Flyout is { IsOpen: true } flyout && (!showMenu || !_nextOverflow.SetEquals(_overflow.Keys)))
            {
                flyout.Hide();
            }

            if (button.IsVisible != showMenu)
            {
                button.IsVisible = showMenu;
            }
        }

        var narrow = available < compact;
        var lower = narrow ? minimum : compact;
        var upper = narrow ? compact : preferred;
        var scale = upper > lower ? Math.Clamp((available - lower) / (upper - lower), 0, 1) : 1;
        var layoutScale = LayoutHelper.GetLayoutScale(this);
        double x = 0;
        double left = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            if (_nextOverflow.Contains(child))
            {
                if (child.IsVisible)
                {
                    _overflow[child] = child.DesiredSize;
                    child.IsVisible = false;
                }

                continue;
            }

            if (_overflow.Remove(child))
            {
                child.IsVisible = true;
                child.Measure(new Size(double.PositiveInfinity, finalSize.Height));
            }
            else if (!child.IsVisible)
            {
                // The original button is hidden while its drag preview takes its place.
                continue;
            }

            var min = narrow ? Minimum(child) : Compact(child);
            var max = narrow ? Compact(child) : Preferred(child);
            var width = min + (max - min) * scale;
            // Round shared edges together so fractional widths cannot overlap the menu.
            x += width;
            var right = UseLayoutRounding ? LayoutHelper.RoundLayoutValue(x, layoutScale) : x;
            child.Arrange(new Rect(left, 0, right - left, finalSize.Height));
            left = right;
        }

        return finalSize;
    }
}
