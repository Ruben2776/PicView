namespace PicView.Core.ViewModels;

/// <summary>
/// What changed in what a <see cref="TabViewModel"/> shows, published through <see cref="TabViewModel.Shown"/>.
/// </summary>
public enum ShownChange
{
    /// <summary>
    /// A new image, or a new page of the shown multi-page TIFF, is shown.
    /// </summary>
    Image,

    /// <summary>
    /// The shown image is the same object; its file or its pixel size changed on disk.
    /// </summary>
    File,

    /// <summary>
    /// The shown files are the same, decoded again, as after the color transform changed: the images are new, and
    /// the zoom, the orientation, the shown page, the View History and the title's phase stay as they were.
    /// </summary>
    Redecoded
}
