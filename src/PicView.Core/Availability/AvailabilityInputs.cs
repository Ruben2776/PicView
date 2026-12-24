using PicView.Core.ImageDecoding;
using PicView.Core.ViewModels;

namespace PicView.Core.Availability;

/// <summary>
/// Everything the <see cref="ActionRules"/> read, as plain values (ADR-0054). <c>default</c> is a Tab showing nothing.
/// </summary>
/// <param name="FilePath">The path of the Tab's file, or <c>null</c> when it has none.</param>
/// <param name="HasImage">The Tab has an image.</param>
/// <param name="IsSvgDrawing">The image is an SVG drawing.</param>
/// <param name="HasSvgPath">The SVG's text is on disk, for the file or for a pasted SVG.</param>
/// <param name="ImageType">The type of the shown image, if any.</param>
/// <param name="ViewKind">The kind of view the Tab shows.</param>
/// <param name="IsShowingPair">The Tab shows two images side by side.</param>
/// <param name="IsGalleryExpanded">The Tab's gallery is shown expanded.</param>
/// <param name="IsScrollingEnabled">The window scrolls instead of zooming with the wheel.</param>
/// <param name="IsSideBySide">The window is in Side-by-Side.</param>
/// <param name="IsRenaming">The title bar is being edited to rename the file.</param>
/// <param name="IsFollowingSystemSorting">The file order follows the file manager's: Follow System Sorting is on and
/// the platform has a file manager to follow.</param>
/// <param name="IsPanorama">The image is a 360° panorama that can be shown as a sphere.</param>
/// <param name="IsPanoramaOpen">The sphere is opening or open.</param>
/// <param name="IsSvgWithoutSize">The file is an SVG that states no size.</param>
public readonly record struct AvailabilityInputs(
    string? FilePath,
    bool HasImage,
    bool IsSvgDrawing,
    bool HasSvgPath,
    ImageType? ImageType,
    TabViewKind ViewKind,
    bool IsShowingPair,
    bool IsGalleryExpanded,
    bool IsScrollingEnabled,
    bool IsSideBySide,
    bool IsRenaming,
    bool IsFollowingSystemSorting,
    bool IsPanorama = false,
    bool IsPanoramaOpen = false,
    bool IsSvgWithoutSize = false);
