using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using GalleryGridPreview = PicView.Avalonia.Views.UC.Previews.GalleryGridPreview;
using GalleryMasonryPreview = PicView.Avalonia.Views.UC.Previews.GalleryMasonryPreview;
using GalleryRowsPreview = PicView.Avalonia.Views.UC.Previews.GalleryRowsPreview;

namespace PicView.Tests.Views;

/// <summary>
/// The boxes that stand in for the expanded gallery's display modes: blank items with an icon in a pop-up in front.
/// </summary>
[Collection("Sequential")]
public class GalleryLayoutPreviewTests
{
    private static GalleryLayoutPreview New(string kind) => kind switch
    {
        "Grid" => new GalleryGridPreview(),
        "Masonry" => new GalleryMasonryPreview(),
        _ => new GalleryRowsPreview()
    };

    [AvaloniaTheory]
    [InlineData("Grid")]
    [InlineData("Masonry")]
    [InlineData("Rows")]
    public void Preview_ItemsAndPopUpResolveTheirColours(string kind)
    {
        var icon = (IImage)Application.Current!.FindResource("ScalingImage")!;
        var preview = New(kind);
        preview.Icon = icon;
        var window = new Window { Content = preview };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var tiles = preview.FindControl<Canvas>("Tiles")!;
            Assert.NotEmpty(tiles.Children);
            foreach (var tile in tiles.Children.Cast<Border>())
            {
                Assert.NotNull(tile.Background);
                Assert.NotNull(tile.BorderBrush);
                Assert.Equal(new Thickness(1), tile.BorderThickness);
                Assert.True(tile.Bounds.Width > 0 && tile.Bounds.Height > 0);
            }

            var popUp = preview.FindControl<Border>("IconPopUp")!;
            Assert.NotNull(popUp.Background);
            Assert.NotNull(popUp.BorderBrush);
            Assert.Equal(new CornerRadius(6), popUp.CornerRadius);
            Assert.Same(icon, preview.FindControl<Image>("IconImage")!.Source);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("Grid")]
    [InlineData("Masonry")]
    [InlineData("Rows")]
    public void Icon_ChangesThePicture_AndNullClearsIt(string kind)
    {
        var preview = New(kind);
        var image = preview.FindControl<Image>("IconImage")!;
        Assert.Null(image.Source);

        var icon = new DrawingImage();
        preview.Icon = icon;
        Assert.Same(icon, image.Source);

        preview.Icon = null;
        Assert.Null(image.Source);
    }
}
