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
    public const string OneToOne = "OneToOne";
    public const string Zoom = "Zoom";
    public const string Previous = "Previous";
    public const string Next = "Next";
    public const string SmallPrevious = "SmallPrevious";
    public const string SmallNext = "SmallNext";
    public const string Previous10 = "Previous10";
    public const string Next10 = "Next10";
    public const string Previous100 = "Previous100";
    public const string Next100 = "Next100";
    public const string First = "First";
    public const string Last = "Last";
    public const string PreviousArchive = "PreviousArchive";
    public const string NextArchive = "NextArchive";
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
    public const string Recycle = "Recycle";
    public const string DeletePermanently = "DeletePermanently";
    public const string Save = "Save";
    public const string SaveAs = "SaveAs";
    public const string SaveAsPdf = "SaveAsPdf";
    public const string Panorama = "Panorama";
    public const string TopMost = "TopMost";
    public const string AutoFit = "AutoFit";
    public const string Looping = "Looping";
    public const string Scroll = "Scroll";
    public const string SideBySide = "SideBySide";

    /// <summary>
    /// Not a button: it fills the room between the buttons before it, at the bar's left edge, and those after it, at
    /// its right edge.
    /// </summary>
    public const string Divider = "Divider";

    /// <summary>
    /// The bottom bar's buttons when <see cref="UIProperties.ToolbarButtons"/> is null.
    /// </summary>
    public static readonly string[] Default =
        [Open, ZoomOut, ZoomIn, ResetZoom, Previous, Next, RotateLeft, RotateRight, Flip, Settings];

    /// <summary>
    /// Every button the bottom bar can show, in the order the toolbar button picker lists them.
    /// </summary>
    public static readonly string[] All =
    [
        Open, ZoomOut, ZoomIn, ResetZoom, OneToOne, Zoom, SmallPrevious, Previous, Next, SmallNext, Previous10, Next10,
        Previous100, Next100, First, Last, PreviousArchive, NextArchive,
        RotateLeft, RotateRight, Flip, Settings, TopMost, AutoFit, Looping, Scroll, SideBySide, GoogleMaps, BingMaps,
        Print, Gallery, ImageInfo, Resize, Batch, Crop, Panorama, Compare, Effects, CopyFile, CopyImage, DuplicateFile,
        ShowInFolder, Save, SaveAs, SaveAsPdf, Recycle, DeletePermanently, Divider
    ];

    /// <summary>
    /// The ids of <see cref="All"/> that are not in <paramref name="shown"/>, in <see cref="All"/> order.
    /// Ids in <paramref name="shown"/> that are not known are ignored.
    /// </summary>
    public static string[] NotShown(ReadOnlySpan<string> shown)
    {
        var result = new string[All.Length];
        var count = 0;
        foreach (var id in All)
        {
            if (!Contains(shown, id))
            {
                result[count++] = id;
            }
        }

        return count == result.Length ? result : result.AsSpan(0, count).ToArray();
    }

    private static bool Contains(ReadOnlySpan<string> ids, string id)
    {
        foreach (var other in ids)
        {
            if (string.Equals(other, id, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether <paramref name="ids"/> is the default layout, so it can be saved as null.
    /// </summary>
    public static bool IsDefault(ReadOnlySpan<string> ids) => ids.SequenceEqual(Default);
}
