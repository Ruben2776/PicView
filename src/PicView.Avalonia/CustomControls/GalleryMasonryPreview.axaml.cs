namespace PicView.Avalonia.CustomControls;

/// <summary>
/// The expanded gallery in masonry mode: blank items in three columns of differing heights, with its icon in a
/// pop-up in front.
/// </summary>
public partial class GalleryMasonryPreview : GalleryLayoutPreview
{
    public GalleryMasonryPreview()
    {
        InitializeComponent();
        ShowIconIn(IconImage);
    }
}
