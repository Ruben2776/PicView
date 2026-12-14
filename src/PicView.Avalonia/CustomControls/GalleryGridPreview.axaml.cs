namespace PicView.Avalonia.CustomControls;

/// <summary>
/// The expanded gallery in grid mode: blank items all of one size, with its icon in a pop-up in front.
/// </summary>
public partial class GalleryGridPreview : GalleryLayoutPreview
{
    public GalleryGridPreview()
    {
        InitializeComponent();
        ShowIconIn(IconImage);
    }
}
