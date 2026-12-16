using PicView.Avalonia.CustomControls;

namespace PicView.Avalonia.Views.UC.Previews;

/// <summary>
/// The Expanded Gallery's grid in one thumbnail stretch: items spanning columns for Uniform and Uniform to fill,
/// square ones otherwise.
/// </summary>
public partial class GalleryGridStretchPreview : GalleryStretchPreview
{
    public GalleryGridStretchPreview()
    {
        InitializeComponent();
        ShowStretchIn(ShapedTiles, SquareTiles, Frame);
    }
}
