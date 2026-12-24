using PicView.Core.ImageDecoding;
using PicView.Core.Keybindings;
using PicView.Core.ViewModels;

namespace PicView.Core.Availability;

/// <summary>
/// The one table of when each Action can run (ADR-0054). Pure: it reads only the values it is given, never the disk,
/// and allocates nothing.
/// </summary>
public static class ActionRules
{
    /// <summary>
    /// The rule that decides whether <paramref name="action"/> can run, or <see cref="ActionRule.Always"/> when it
    /// has none. A Window Action has none: its window always opens, and follows what its Main Window shows. Resize is
    /// the exception, off in Side-by-Side.
    /// </summary>
    public static ActionRule RuleOf(string action) =>
        action switch
        {
            Actions.CopyFile or Actions.CopyFilePath or Actions.CopyBase64 or Actions.OpenWith
                or Actions.OpenInExplorer or Actions.DeleteFile or Actions.DuplicateFile or Actions.Rename
                or Actions.Reload or Actions.ShowFileProperties or Actions.Search
                or Actions.NextFolder or Actions.PrevFolder or Actions.NextArchive or Actions.PrevArchive
                or Actions.OpenInGoogleMaps or Actions.OpenInBingMaps
                => ActionRule.HasFile,

            Actions.Save => ActionRule.CanSave,

            Actions.SaveAs or Actions.SetAsWallpaper or Actions.SetAsWallpaperTiled
                or Actions.SetAsWallpaperCentered or Actions.SetAsWallpaperStretched
                or Actions.SetAsWallpaperFitted or Actions.SetAsWallpaperFilled or Actions.SetAsLockScreen
                or Actions.SetAsLockscreenCentered
                => ActionRule.HasImage,

            Actions.CopyImage => ActionRule.CanCopyImage,

            Actions.SortFilesByName or Actions.SortFilesBySize or Actions.SortFilesByExtension
                or Actions.SortFilesByCreationTime or Actions.SortFilesByLastAccessTime
                or Actions.SortFilesByLastWriteTime or Actions.SortFilesByDate or Actions.SortFilesRandomly
                or Actions.SortFilesAscending or Actions.SortFilesDescending
                => ActionRule.CanSort,

            Actions.ZoomIn or Actions.ZoomOut or Actions.ZoomTo50 or Actions.ZoomTo100 or Actions.ZoomTo150
                or Actions.ZoomTo200 => ActionRule.CanZoom,

            Actions.ResetZoom or Actions.ResetZoomAndRotations => ActionRule.CanResetZoom,

            Actions.RotateLeft or Actions.RotateRight
                or Actions.Rotate0 or Actions.Rotate90 or Actions.Rotate180 or Actions.Rotate270 or Actions.Flip
                => ActionRule.CanTransform,

            Actions.Crop => ActionRule.CanCrop,

            Actions.Panorama => ActionRule.CanPanorama,

            Actions.Print or Actions.SaveAsPDF => ActionRule.CanPrint,

            Actions.ResizeWindow or Actions.ResizeImage => ActionRule.CanResize,

            Actions.OptimizeImage => ActionRule.CanOptimize,

            Actions.CloseImage => ActionRule.ShowsCloseImage,

            Actions.Next or Actions.Last or Actions.Next10 or Actions.Next100 => ActionRule.CanNavigateForwards,

            Actions.Prev or Actions.First or Actions.Prev10 or Actions.Prev100 => ActionRule.CanNavigateBackwards,

            _ => ActionRule.Always
        };

    /// <summary>
    /// Whether <paramref name="rule"/> is one of the two that the Tab answers.
    /// </summary>
    internal static bool IsNavigation(ActionRule rule) =>
        rule is ActionRule.CanNavigateForwards or ActionRule.CanNavigateBackwards;

    /// <summary>
    /// Whether <paramref name="rule"/> holds for <paramref name="inputs"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="rule"/> is a navigation rule, which the Tab answers.
    /// </exception>
    public static bool Answer(ActionRule rule, in AvailabilityInputs inputs) =>
        rule switch
        {
            ActionRule.Always => true,
            ActionRule.HasFile => inputs.FilePath is not null,
            ActionRule.HasImage => HasImage(inputs),
            ActionRule.CanSave => HasImage(inputs) && !inputs.IsSvgWithoutSize,
            ActionRule.CanCopyImage => CanCopyImage(inputs),
            ActionRule.CanSort => !inputs.IsFollowingSystemSorting,
            ActionRule.CanZoom => inputs.HasImage && !inputs.IsGalleryExpanded &&
                                  (!inputs.IsScrollingEnabled || inputs.IsPanoramaOpen),
            ActionRule.CanResetZoom => inputs.HasImage && !inputs.IsGalleryExpanded,
            ActionRule.CanTransform => inputs.HasImage && !inputs.IsGalleryExpanded && !inputs.IsPanoramaOpen,
            ActionRule.CanCrop => inputs.ImageType == ImageType.Bitmap && !inputs.IsShowingPair &&
                                  inputs.ViewKind != TabViewKind.Crop && !inputs.IsRenaming &&
                                  !inputs.IsGalleryExpanded && !inputs.IsPanoramaOpen,
            // Only the image viewer draws the sphere: not the crop, and not the comparison viewer
            ActionRule.CanPanorama => inputs.ImageType == ImageType.Bitmap && inputs.IsPanorama &&
                                      !inputs.IsShowingPair && inputs.ViewKind is TabViewKind.ImageViewer &&
                                      !inputs.IsRenaming && !inputs.IsGalleryExpanded,
            ActionRule.CanPrint => CanCopyImage(inputs) && !inputs.IsSideBySide,
            ActionRule.CanResize => !inputs.IsSideBySide,
            ActionRule.CanOptimize => CanOptimize(inputs.FilePath),
            ActionRule.ShowsCloseImage => inputs.ViewKind is TabViewKind.ImageViewer or TabViewKind.Comparison,
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, "The Tab answers this rule.")
        };

    private static bool HasImage(in AvailabilityInputs inputs) =>
        inputs.HasImage && !(inputs.IsSvgDrawing && inputs.FilePath is null);

    private static bool CanCopyImage(in AvailabilityInputs inputs) =>
        inputs.HasImage && (!inputs.IsSvgDrawing || inputs.HasSvgPath);

    private static bool CanOptimize(string? path)
    {
        if (path is null)
        {
            return false;
        }

        var extension = Path.GetExtension(path.AsSpan());
        return extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".gif", StringComparison.OrdinalIgnoreCase);
    }
}
