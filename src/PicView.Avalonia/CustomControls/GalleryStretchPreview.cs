using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using PicView.Avalonia.Gallery;
using PicView.Core.Gallery;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// A box standing in for a gallery with the thumbnail stretch that <see cref="StretchMode"/> names: items shaped by
/// their picture for Uniform and Uniform to fill, square ones otherwise, each with a picture fitted in it or filling it.
/// Each kind fixes its items in its markup.
/// </summary>
public abstract class GalleryStretchPreview : UserControl
{
    public static readonly StyledProperty<GalleryStretchMode> StretchModeProperty =
        AvaloniaProperty.Register<GalleryStretchPreview, GalleryStretchMode>(nameof(StretchMode),
            GalleryStretchMode.Uniform);

    private Control? _shapedTiles;
    private Control? _squareTiles;
    private Border? _frame;

    public GalleryStretchMode StretchMode
    {
        get => GetValue(StretchModeProperty);
        set => SetValue(StretchModeProperty, value);
    }

    /// <summary>
    /// Shows <see cref="StretchMode"/>, now and whenever it changes: <paramref name="shapedTiles"/> or
    /// <paramref name="squareTiles"/>, and the class <c>fill</c> on <paramref name="frame"/> when pictures fill their
    /// items.
    /// </summary>
    protected void ShowStretchIn(Control shapedTiles, Control squareTiles, Border frame)
    {
        _shapedTiles = shapedTiles;
        _squareTiles = squareTiles;
        _frame = frame;
        ShowStretch(StretchMode);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StretchModeProperty)
        {
            ShowStretch(change.GetNewValue<GalleryStretchMode>());
        }
    }

    private void ShowStretch(GalleryStretchMode mode)
    {
        if (_shapedTiles is null || _squareTiles is null || _frame is null)
        {
            return;
        }

        // The modes that leave the item width to the gallery shape items by their picture
        var shaped = mode is GalleryStretchMode.Uniform or GalleryStretchMode.UniformToFill;
        _shapedTiles.IsVisible = shaped;
        _squareTiles.IsVisible = !shaped;
        _frame.Classes.Set("fill", GalleryThumbnailStretch.ToStretch(mode) is Stretch.UniformToFill);
    }
}
