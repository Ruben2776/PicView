using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Core.Gallery;

namespace PicView.Tests.Views;

/// <summary>
/// The box that stands in for the Expanded Gallery's grid in one thumbnail stretch: items spanning columns or all
/// square, each with a picture fitted in it or filling it.
/// </summary>
[Collection("Sequential")]
public class GalleryStretchPreviewTests
{
    // The items shown, with the preview in a window so that their styles apply and they are laid out
    private static Border[] ShownTiles(GalleryStretchPreview preview) =>
        new[] { "SpanningTiles", "SquareTiles" }
            .Select(name => preview.FindControl<Canvas>(name)!)
            .Where(static canvas => canvas.IsVisible)
            .SelectMany(static canvas => canvas.Children.Cast<Border>())
            .ToArray();

    private static void WithShown(GalleryStretchPreview preview, Action test)
    {
        var window = new Window { Content = preview };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            test();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(GalleryStretchMode.Uniform, true, Stretch.Uniform)]
    [InlineData(GalleryStretchMode.UniformToFill, true, Stretch.UniformToFill)]
    [InlineData(GalleryStretchMode.Square, false, Stretch.Uniform)]
    [InlineData(GalleryStretchMode.FillSquare, false, Stretch.UniformToFill)]
    public void Preview_ShowsItsStretch(GalleryStretchMode mode, bool spans, Stretch stretch)
    {
        var outline = (IImage)Application.Current!.FindResource("ImageOutLine")!;
        var preview = new GalleryStretchPreview { StretchMode = mode };

        WithShown(preview, () =>
        {
            var tiles = ShownTiles(preview);
            Assert.NotEmpty(tiles);
            foreach (var tile in tiles)
            {
                Assert.NotNull(tile.Background);
                Assert.NotNull(tile.BorderBrush);
                Assert.True(tile.ClipToBounds);
                var image = Assert.IsType<Image>(tile.Child);
                Assert.Same(outline, image.Source);
                Assert.Equal(stretch, image.Stretch);
            }

            // Spanning items are as wide as one, two or three columns; square ones are as wide as they are high
            var widths = tiles.Select(static tile => tile.Bounds.Width).Distinct().Count();
            Assert.Equal(spans, widths > 1);
            Assert.Equal(!spans, tiles.All(static tile => tile.Bounds.Width == tile.Bounds.Height));
        });
    }

    [AvaloniaFact]
    public void StretchMode_Changed_ShowsTheNewStretch()
    {
        var preview = new GalleryStretchPreview { StretchMode = GalleryStretchMode.Square };

        WithShown(preview, () =>
        {
            preview.StretchMode = GalleryStretchMode.UniformToFill;
            Dispatcher.UIThread.RunJobs();

            var tiles = ShownTiles(preview);
            Assert.True(tiles.Select(static tile => tile.Bounds.Width).Distinct().Count() > 1);
            Assert.All(tiles, static tile => Assert.Equal(Stretch.UniformToFill, ((Image)tile.Child!).Stretch));
        });
    }
}
