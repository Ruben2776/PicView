using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using PicView.Core.Gallery;

namespace PicView.Avalonia.Views.UC.Previews;

/// <summary>
/// A mini main window, the start-up logo (or <see cref="Icon"/>) on its background, with a strip of dots standing in
/// for the docked gallery along the edge that <see cref="Position"/> names.
/// </summary>
public partial class GalleryDockPreview : UserControl
{
    public static readonly StyledProperty<GalleryDockPosition> PositionProperty =
        AvaloniaProperty.Register<GalleryDockPreview, GalleryDockPosition>(nameof(Position),
            GalleryDockPosition.Bottom);

    /// <summary>The picture in the window content; null shows the start-up logo.</summary>
    public static readonly StyledProperty<IImage?> IconProperty =
        AvaloniaProperty.Register<GalleryDockPreview, IImage?>(nameof(Icon));

    /// <summary>
    /// The width and height the picture in the window content is drawn at; NaN, the default, fills the window content.
    /// </summary>
    public static readonly StyledProperty<double> IconSizeProperty =
        AvaloniaProperty.Register<GalleryDockPreview, double>(nameof(IconSize), double.NaN);

    // The start-up logo the markup puts in the window content
    private readonly IImage? _logo;

    public GalleryDockPreview()
    {
        InitializeComponent();
        _logo = Logo.Source;
        ShowPosition(Position);
    }

    public IImage? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public double IconSize
    {
        get => GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    public GalleryDockPosition Position
    {
        get => GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PositionProperty)
        {
            ShowPosition(change.GetNewValue<GalleryDockPosition>());
        }
        else if (change.Property == IconProperty)
        {
            Logo.Source = change.GetNewValue<IImage?>() ?? _logo;
        }
        else if (change.Property == IconSizeProperty)
        {
            var size = change.GetNewValue<double>();
            IconBox.Width = size;
            IconBox.Height = size;
        }
    }

    private void ShowPosition(GalleryDockPosition position)
    {
        DockPanel.SetDock(Strip, position switch
        {
            GalleryDockPosition.Top => Dock.Top,
            GalleryDockPosition.Left => Dock.Left,
            GalleryDockPosition.Right => Dock.Right,
            _ => Dock.Bottom
        });
        // The class the strip's styles pick its line by
        Strip.Classes.Set("bottom", position is not (GalleryDockPosition.Top or GalleryDockPosition.Left
            or GalleryDockPosition.Right));
        Strip.Classes.Set("top", position == GalleryDockPosition.Top);
        Strip.Classes.Set("left", position == GalleryDockPosition.Left);
        Strip.Classes.Set("right", position == GalleryDockPosition.Right);
        Dots.Orientation = position is GalleryDockPosition.Left or GalleryDockPosition.Right
            ? Orientation.Vertical
            : Orientation.Horizontal;
    }
}
