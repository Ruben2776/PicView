using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// A view with a wide layout and a compact one (<see cref="CompactPseudoClass"/>), for a Tool Window whose width
/// changes, as at a side of a Main Window that is resized. It is compact when its wide layout does not fit the width
/// it is given. The fit is measured from the content, so there is no breakpoint to keep in step with it: a longer
/// label, a translation or a section that is shown moves the point where it changes.
/// </summary>
/// <remarks>
/// Its styles lay out the compact layout under <c>:compact</c>. Both layouts are measured with no limit on their width,
/// so the width they ask for there must be the width they need: give a field that stretches a <c>MinWidth</c>, and lay
/// out equal columns in a <see cref="ProportionalGrid"/>, which also tells it when a <c>MaxWidth</c> keeps the columns
/// too narrow. A change that the view's own measure does not hear of, such as a section shown inside a scroller that
/// already fills its height, calls <see cref="InvalidateNeeds"/>.
/// </remarks>
public class AdaptiveView : UserControl
{
    /// <summary>
    /// The pseudo class of the view while it shows its compact layout.
    /// </summary>
    public const string CompactPseudoClass = ":compact";

    /// <summary>
    /// The width the view asks for in its wide layout where the room allows, as in a window that follows its content
    /// or at a side of the Main Window. It asks for more when its content needs it.
    /// </summary>
    public double PreferredWidth { get; set; }

    /// <summary>
    /// The width its compact layout needs, which is the least it fits in. Known once it has been measured with no
    /// limit on its width, as a Docked Tool Window at a side is to learn what it asks for.
    /// </summary>
    public double CompactWidth { get; private set; }

    /// <summary>
    /// Whether the view shows its compact layout.
    /// </summary>
    public bool IsCompact => PseudoClasses.Contains(CompactPseudoClass);

    protected override Size MeasureOverride(Size availableSize)
    {
        var unlimited = availableSize.WithWidth(double.PositiveInfinity);
        if (!double.IsFinite(availableSize.Width))
        {
            // Free, as a dock measures a tool to learn its size: what the compact layout needs, then wide, at the
            // width it needs or prefers
            SetCompact(true);
            CompactWidth = base.MeasureOverride(unlimited).Width;
            SetCompact(false);
            var width = Math.Max(base.MeasureOverride(unlimited).Width, PreferredWidth);
            var free = base.MeasureOverride(availableSize.WithWidth(width));
            return free.WithWidth(Math.Max(free.Width, width));
        }

        // The wide layout is tried on every measure, since what it needs changes with the content. It fits when the
        // view's width holds it, and every column grid in it got the width it needs: a MaxWidth above a grid keeps it
        // narrower than the view, and hides what it needs from the measure with no limit
        SetCompact(false);
        if (base.MeasureOverride(unlimited).Width <= availableSize.Width)
        {
            var wide = base.MeasureOverride(availableSize);
            if (EveryGridFits())
            {
                // Fills the room up to its preferred width, as a window sized to the screen would give it all of it
                return wide.WithWidth(Math.Max(wide.Width, Math.Min(PreferredWidth, availableSize.Width)));
            }
        }

        SetCompact(true);
        return base.MeasureOverride(availableSize);
    }

    /// <summary>
    /// Measures the view again along with what holds it, such as a dock that sizes it from its content. Call when the
    /// view shows or hides a part that changes what it needs, which a scroller that fills its height does not pass on.
    /// </summary>
    public void InvalidateNeeds()
    {
        foreach (var layoutable in this.GetSelfAndVisualAncestors().OfType<Layoutable>())
        {
            layoutable.InvalidateMeasure();
        }
    }

    // Whether each column grid that shows got the width it needs at this measure
    private bool EveryGridFits()
    {
        foreach (var grid in this.GetVisualDescendants().OfType<ProportionalGrid>())
        {
            if (grid.IsEffectivelyVisible && !grid.FitsItsContent)
            {
                return false;
            }
        }

        return true;
    }

    // Set before the children are measured, so they are measured in the layout they show
    private void SetCompact(bool compact)
    {
        if (IsCompact == compact)
        {
            return;
        }

        PseudoClasses.Set(CompactPseudoClass, compact);
        InvalidatePathsToRestyled();
    }

    // A layout's styles invalidate the controls they move, but not the panels above them. A panel measured again at the
    // width it had in the other layout keeps what it measured then, so the moved controls would keep their old size, as
    // a footer whose buttons stack would keep the height of one row
    private void InvalidatePathsToRestyled()
    {
        foreach (var layoutable in this.GetVisualDescendants().OfType<Layoutable>())
        {
            if (layoutable.IsMeasureValid)
            {
                continue;
            }

            for (var parent = layoutable.GetVisualParent<Layoutable>();
                 parent is not null && !ReferenceEquals(parent, this);
                 parent = parent.GetVisualParent<Layoutable>())
            {
                parent.InvalidateMeasure();
            }
        }
    }
}
