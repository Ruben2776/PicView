using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Views.UC.Previews;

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
