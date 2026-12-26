using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// Draws a bracket that joins two fields stacked one above the other to the link between them at their right, as the
/// link that keeps a width and a height in proportion. It runs from the middle of the right edge of each field's last
/// shown child, out to the middle of <see cref="Link"/>, and stops short of the link's icon.
/// </summary>
/// <remarks>
/// Lay it over the fields and the link, as across the rows they take in a grid. It is drawn again when it is arranged
/// anew or a field or the link moves, and draws nothing while one of them is not shown.
/// </remarks>
public class LinkBracket : Control
{
    public static readonly StyledProperty<Control?> UpperProperty =
        AvaloniaProperty.Register<LinkBracket, Control?>(nameof(Upper));

    public static readonly StyledProperty<Control?> LowerProperty =
        AvaloniaProperty.Register<LinkBracket, Control?>(nameof(Lower));

    public static readonly StyledProperty<Control?> LinkProperty =
        AvaloniaProperty.Register<LinkBracket, Control?>(nameof(Link));

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<LinkBracket, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<LinkBracket, double>(nameof(StrokeThickness), 1.5);

    /// <summary>
    /// The room left clear around the link's icon, and between a field and the bracket.
    /// </summary>
    public static readonly StyledProperty<double> GapProperty =
        AvaloniaProperty.Register<LinkBracket, double>(nameof(Gap), 4);

    /// <summary>
    /// The height of the link's icon, which the bracket stops short of.
    /// </summary>
    public static readonly StyledProperty<double> LinkIconHeightProperty =
        AvaloniaProperty.Register<LinkBracket, double>(nameof(LinkIconHeight), 21);

    private const double CornerRadius = 4;

    private IPen? _pen;

    static LinkBracket()
    {
        AffectsRender<LinkBracket>(StrokeProperty, StrokeThicknessProperty, GapProperty, LinkIconHeightProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<LinkBracket>(false);
    }

    /// <summary>
    /// The field above the link.
    /// </summary>
    public Control? Upper
    {
        get => GetValue(UpperProperty);
        set => SetValue(UpperProperty, value);
    }

    /// <summary>
    /// The field below the link.
    /// </summary>
    public Control? Lower
    {
        get => GetValue(LowerProperty);
        set => SetValue(LowerProperty, value);
    }

    /// <summary>
    /// The link between the fields, whose middle the bracket reaches to.
    /// </summary>
    public Control? Link
    {
        get => GetValue(LinkProperty);
        set => SetValue(LinkProperty, value);
    }

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public double Gap
    {
        get => GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    public double LinkIconHeight
    {
        get => GetValue(LinkIconHeightProperty);
        set => SetValue(LinkIconHeightProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == UpperProperty || change.Property == LowerProperty || change.Property == LinkProperty)
        {
            if (change.OldValue is Control oldTarget)
            {
                oldTarget.PropertyChanged -= OnTargetPropertyChanged;
            }

            if (change.NewValue is Control newTarget)
            {
                newTarget.PropertyChanged += OnTargetPropertyChanged;
            }

            InvalidateVisual();
        }
        else if (change.Property == StrokeProperty || change.Property == StrokeThicknessProperty)
        {
            _pen = null;
        }
    }

    // A field moves within the bracket's bounds when a row above it changes height, which need not arrange the bracket
    private void OnTargetPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == BoundsProperty || e.Property == IsVisibleProperty)
        {
            InvalidateVisual();
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        InvalidateVisual();
        return base.ArrangeOverride(finalSize);
    }

    public override void Render(DrawingContext context)
    {
        if (Stroke is null || Upper is not { IsEffectivelyVisible: true } upper ||
            Lower is not { IsEffectivelyVisible: true } lower || Link is not { IsEffectivelyVisible: true } link ||
            !TryGetFieldMiddleRight(upper, out var upperPoint) || !TryGetFieldMiddleRight(lower, out var lowerPoint) ||
            link.TranslatePoint(new Point(link.Bounds.Width / 2, link.Bounds.Height / 2), this) is not { } linkMiddle)
        {
            return;
        }

        var gap = Gap;
        var lineX = linkMiddle.X;
        var upperStartX = upperPoint.X + gap;
        var lowerStartX = lowerPoint.X + gap;
        var upperEndY = linkMiddle.Y - LinkIconHeight / 2 - gap;
        var lowerEndY = linkMiddle.Y + LinkIconHeight / 2 + gap;
        if (lineX - upperStartX < CornerRadius || lineX - lowerStartX < CornerRadius ||
            upperEndY - upperPoint.Y < CornerRadius || lowerPoint.Y - lowerEndY < CornerRadius)
        {
            return;
        }

        _pen ??= new Pen(Stroke, StrokeThickness, lineCap: PenLineCap.Round);
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            // From the upper field, along and down to the link
            ctx.BeginFigure(new Point(upperStartX, upperPoint.Y), false);
            ctx.LineTo(new Point(lineX - CornerRadius, upperPoint.Y));
            ctx.ArcTo(new Point(lineX, upperPoint.Y + CornerRadius), new Size(CornerRadius, CornerRadius), 0, false,
                SweepDirection.Clockwise);
            ctx.LineTo(new Point(lineX, upperEndY));
            ctx.EndFigure(false);

            // From the link, down and along to the lower field
            ctx.BeginFigure(new Point(lineX, lowerEndY), false);
            ctx.LineTo(new Point(lineX, lowerPoint.Y - CornerRadius));
            ctx.ArcTo(new Point(lineX - CornerRadius, lowerPoint.Y), new Size(CornerRadius, CornerRadius), 0, false,
                SweepDirection.Clockwise);
            ctx.LineTo(new Point(lowerStartX, lowerPoint.Y));
            ctx.EndFigure(false);
        }

        context.DrawGeometry(null, _pen, geometry);
    }

    // The middle of the right edge of the field's last shown child, as its text box under its label
    private bool TryGetFieldMiddleRight(Control field, out Point point)
    {
        Control target = field;
        if (field is Panel panel)
        {
            for (var i = panel.Children.Count - 1; i >= 0; i--)
            {
                if (panel.Children[i] is { IsVisible: true } child)
                {
                    target = child;
                    break;
                }
            }
        }

        var bounds = target.Bounds;
        if (target.TranslatePoint(new Point(bounds.Width, bounds.Height / 2), this) is { } translated)
        {
            point = translated;
            return true;
        }

        point = default;
        return false;
    }
}
