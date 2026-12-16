using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Views.UC.Previews;

/// <summary>
/// The expanded gallery in rows mode: blank items in rows of one height, as wide as their pictures, with its icon in a
/// pop-up in front.
/// </summary>
public partial class GalleryRowsPreview : GalleryLayoutPreview
{
    public GalleryRowsPreview()
    {
        InitializeComponent();
        ShowIconIn(IconImage);
    }
}
