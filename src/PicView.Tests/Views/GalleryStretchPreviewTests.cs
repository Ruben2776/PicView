using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Core.Gallery;
using GalleryDockedStretchPreview = PicView.Avalonia.Views.UC.Previews.GalleryDockedStretchPreview;
using GalleryGridStretchPreview = PicView.Avalonia.Views.UC.Previews.GalleryGridStretchPreview;

namespace PicView.Tests.Views;

/// <summary>
/// The boxes that stand in for a gallery in one thumbnail stretch: the Expanded Gallery's grid, with items spanning
/// columns or all square, and the Docked Gallery's single row, with items as wide as their picture or all square. Each
/// item has a picture fitted in it or filling it.
/// </summary>
[Collection("Sequential")]
public class GalleryStretchPreviewTests
{
    private static GalleryStretchPreview New(string kind, GalleryStretchMode mode) => kind == "Grid"
        ? new GalleryGridStretchPreview { StretchMode = mode }
        : new GalleryDockedStretchPreview { StretchMode = mode };

    // The items shown, with the preview in a window so that their styles apply and they are laid out
    private static Border[] ShownTiles(GalleryStretchPreview preview) =>
        new[] { "ShapedTiles", "SquareTiles" }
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
    [InlineData("Grid", GalleryStretchMode.Uniform, true, Stretch.Uniform)]
    [InlineData("Grid", GalleryStretchMode.UniformToFill, true, Stretch.UniformToFill)]
    [InlineData("Grid", GalleryStretchMode.Square, false, Stretch.Uniform)]
    [InlineData("Grid", GalleryStretchMode.FillSquare, false, Stretch.UniformToFill)]
    [InlineData("Docked", GalleryStretchMode.Uniform, true, Stretch.Uniform)]
    [InlineData("Docked", GalleryStretchMode.UniformToFill, true, Stretch.UniformToFill)]
    [InlineData("Docked", GalleryStretchMode.Square, false, Stretch.Uniform)]
    [InlineData("Docked", GalleryStretchMode.FillSquare, false, Stretch.UniformToFill)]
    public void Preview_ShowsItsStretch(string kind, GalleryStretchMode mode, bool shaped, Stretch stretch)
    {
        var outline = (IImage)Application.Current!.FindResource("ImageOutLine")!;
        var preview = New(kind, mode);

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

            // Shaped items differ in width; square ones are as wide as they are high
            var widths = tiles.Select(static tile => tile.Bounds.Width).Distinct().Count();
            Assert.Equal(shaped, widths > 1);
            Assert.Equal(!shaped, tiles.All(static tile => tile.Bounds.Width == tile.Bounds.Height));
        });
    }

    [AvaloniaTheory]
    [InlineData(GalleryStretchMode.Uniform)]
    [InlineData(GalleryStretchMode.Square)]
    public void DockedPreview_ShowsOneRow(GalleryStretchMode mode)
    {
        var preview = New("Docked", mode);

        WithShown(preview, () =>
        {
            var tiles = ShownTiles(preview);
            Assert.True(tiles.Length > 1);
            Assert.Single(tiles.Select(static tile => tile.Bounds.Y).Distinct());
        });
    }

    [AvaloniaTheory]
    [InlineData("Grid")]
    [InlineData("Docked")]
    public void StretchMode_Changed_ShowsTheNewStretch(string kind)
    {
        var preview = New(kind, GalleryStretchMode.Square);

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
