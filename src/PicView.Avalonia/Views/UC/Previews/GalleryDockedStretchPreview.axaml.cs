using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Views.UC.Previews;

/// <summary>
/// The Docked Gallery's single row in one thumbnail stretch: items as wide as their picture for Uniform and Uniform to
/// fill, square ones otherwise.
/// </summary>
public partial class GalleryDockedStretchPreview : GalleryStretchPreview
{
    public GalleryDockedStretchPreview()
    {
        InitializeComponent();
        ShowStretchIn(ShapedTiles, SquareTiles, Frame);
    }
}
