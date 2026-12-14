using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using PicView.Core.Gallery;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// A mini main window, the start-up logo on its background, with a strip of dots standing in for the docked gallery
/// along the edge that <see cref="Position"/> names.
/// </summary>
public partial class GalleryDockPreview : UserControl
{
    public static readonly StyledProperty<GalleryDockPosition> PositionProperty =
        AvaloniaProperty.Register<GalleryDockPreview, GalleryDockPosition>(nameof(Position),
            GalleryDockPosition.Bottom);

    public GalleryDockPreview()
    {
        InitializeComponent();
        ShowPosition(Position);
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
