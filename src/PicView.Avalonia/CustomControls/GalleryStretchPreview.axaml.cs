using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using PicView.Avalonia.Gallery;
using PicView.Core.Gallery;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// A box standing in for the Expanded Gallery's grid with the thumbnail stretch that <see cref="StretchMode"/> names:
/// items spanning columns for Uniform and Uniform to fill, square ones otherwise, each with a picture fitted in it or
/// filling it.
/// </summary>
public partial class GalleryStretchPreview : UserControl
{
    public static readonly StyledProperty<GalleryStretchMode> StretchModeProperty =
        AvaloniaProperty.Register<GalleryStretchPreview, GalleryStretchMode>(nameof(StretchMode),
            GalleryStretchMode.Uniform);

    public GalleryStretchPreview()
    {
        InitializeComponent();
        ShowStretch(StretchMode);
    }

    public GalleryStretchMode StretchMode
    {
        get => GetValue(StretchModeProperty);
        set => SetValue(StretchModeProperty, value);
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
        // The modes that leave the item width to the grid span columns by the picture's shape
        var spans = mode is GalleryStretchMode.Uniform or GalleryStretchMode.UniformToFill;
        SpanningTiles.IsVisible = spans;
        SquareTiles.IsVisible = !spans;
        Frame.Classes.Set("fill", GalleryThumbnailStretch.ToStretch(mode) is Stretch.UniformToFill);
    }
}
