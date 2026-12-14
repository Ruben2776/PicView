using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;

namespace PicView.Tests.Views;

/// <summary>
/// The box that stands in for the expanded gallery: blank masonry items with its icon in a pop-up in front.
/// </summary>
[Collection("Sequential")]
public class GalleryExpandedPreviewTests
{
    [AvaloniaFact]
    public void Preview_ItemsAndPopUpResolveTheirColours()
    {
        var icon = (IImage)Application.Current!.FindResource("ScalingImage")!;
        var preview = new GalleryExpandedPreview { Icon = icon };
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

    [AvaloniaFact]
    public void Icon_ChangesThePicture_AndNullClearsIt()
    {
        var preview = new GalleryExpandedPreview();
        var image = preview.FindControl<Image>("IconImage")!;
        Assert.Null(image.Source);

        var icon = new DrawingImage();
        preview.Icon = icon;
        Assert.Same(icon, image.Source);

        preview.Icon = null;
        Assert.Null(image.Source);
    }
}
