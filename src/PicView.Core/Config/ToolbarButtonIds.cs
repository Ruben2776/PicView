namespace PicView.Core.Config;

/// <summary>
/// The ids the bottom bar's buttons are saved by, in <see cref="UIProperties.ToolbarButtons"/>. An id never changes
/// once released, even when its button's class is renamed, so saved layouts keep working.
/// </summary>
public static class ToolbarButtonIds
{
    public const string Open = "Open";
    public const string ZoomOut = "ZoomOut";
    public const string ZoomIn = "ZoomIn";
    public const string ResetZoom = "ResetZoom";
    public const string Previous = "Previous";
    public const string Next = "Next";
    public const string SmallPrevious = "SmallPrevious";
    public const string SmallNext = "SmallNext";
    public const string First = "First";
    public const string Last = "Last";
    public const string SmallFirst = "SmallFirst";
    public const string SmallLast = "SmallLast";
    public const string RotateLeft = "RotateLeft";
    public const string RotateRight = "RotateRight";
    public const string Flip = "Flip";
    public const string Settings = "Settings";
    public const string GoogleMaps = "GoogleMaps";
    public const string BingMaps = "BingMaps";
    public const string Print = "Print";
    public const string Gallery = "Gallery";
    public const string ImageInfo = "ImageInfo";
    public const string Resize = "Resize";
    public const string Batch = "Batch";
    public const string Crop = "Crop";
    public const string Compare = "Compare";
    public const string Effects = "Effects";
    public const string CopyFile = "CopyFile";
    public const string CopyImage = "CopyImage";
    public const string DuplicateFile = "DuplicateFile";
    public const string ShowInFolder = "ShowInFolder";

    /// <summary>
    /// The bottom bar's buttons when <see cref="UIProperties.ToolbarButtons"/> is null.
    /// </summary>
    public static readonly string[] Default =
        [Open, ZoomOut, ZoomIn, ResetZoom, Previous, Next, RotateLeft, RotateRight, Flip, Settings];

    /// <summary>
    /// Whether <paramref name="ids"/> is the default layout, so it can be saved as null.
    /// </summary>
    public static bool IsDefault(ReadOnlySpan<string> ids) => ids.SequenceEqual(Default);
}
