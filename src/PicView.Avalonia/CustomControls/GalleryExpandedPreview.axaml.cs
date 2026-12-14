using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// A box standing in for the expanded gallery in masonry mode: blank items in three columns on the gallery's
/// background and border, with <see cref="Icon"/> in a pop-up in front. Everything else in it is fixed in its markup.
/// </summary>
public partial class GalleryExpandedPreview : UserControl
{
    /// <summary>The picture in the pop-up, for the setting the preview stands beside.</summary>
    public static readonly StyledProperty<IImage?> IconProperty =
        AvaloniaProperty.Register<GalleryExpandedPreview, IImage?>(nameof(Icon));

    public GalleryExpandedPreview()
    {
        InitializeComponent();
    }

    public IImage? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IconProperty)
        {
            IconImage.Source = change.GetNewValue<IImage?>();
        }
    }
}
