namespace PicView.Core.Gallery;
/// <summary>
/// Behaviour of the thumbnail gallery. Stored as number.
/// </summary>
public enum GalleryThumbDockMode
{
    /// <summary>Thumbnail gallery is always hidden.</summary>
    AlwaysHidden = 0,

    /// <summary>Thumbnail gallery is always visible</summary>
    AlwaysVisible = 1,

    /// <summary>Thumbnail gallery is shown as overlay on mouse hover.</summary>
    AutoHide = 2
}

