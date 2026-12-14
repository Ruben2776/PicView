using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// A box standing in for the expanded gallery in one display mode: blank items on the gallery's background and border,
/// fixed in the markup of each kind, with <see cref="Icon"/> in a pop-up in front.
/// </summary>
public abstract class GalleryLayoutPreview : UserControl
{
    /// <summary>The picture in the pop-up, for the setting the preview stands beside.</summary>
    public static readonly StyledProperty<IImage?> IconProperty =
        AvaloniaProperty.Register<GalleryLayoutPreview, IImage?>(nameof(Icon));

    private Image? _iconImage;

    public IImage? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>Shows <see cref="Icon"/> in <paramref name="image"/>, now and whenever it changes.</summary>
    protected void ShowIconIn(Image image)
    {
        _iconImage = image;
        image.Source = Icon;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IconProperty && _iconImage is { } image)
        {
            image.Source = change.GetNewValue<IImage?>();
        }
    }
}
