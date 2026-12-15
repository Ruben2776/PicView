namespace PicView.Core.Comparison;

public enum ComparisonMode
{
    Overlay = 0,
    Split = 1,
    Blink = 2,
    Difference = 3,
    Synced = 4,
    PixelInfo = 5
}

public enum ComparisonBarPosition
{
    Bottom = 0,
    Top = 1,
    Left = 2,
    Right = 3
}

/// <summary>
/// The comparison preferences, kept in Comparison.json by <see cref="Config.ComparisonConfig" />.
/// </summary>
public class ComparisonSettings
{
    public ComparisonMode Mode { get; set; } = ComparisonMode.Difference;
    public double OverlayOpacity { get; set; } = 0.5;
    public double SplitRatio { get; set; } = 0.5;
    public bool IsSplitHorizontal { get; set; }
    public bool IsBlinkFast { get; set; } = true;
    public double BlinkInterval { get; set; } = 1.0;
    public bool IsStretchFill { get; set; } = true;
    public ComparisonBarPosition BarPosition { get; set; } = ComparisonBarPosition.Bottom;
}
