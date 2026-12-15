namespace PicView.Avalonia.CustomControls;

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
