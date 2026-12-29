using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace PicView.Avalonia.Views.UC.Previews;

/// <summary>
/// The bottom toolbar alone, in its default layout. When <see cref="IsCrossedOut"/>, a diagonal line cuts it apart,
/// for the bottom toolbar hidden.
/// </summary>
public partial class BottomBarPreview : UserControl
{
    public static readonly StyledProperty<bool> IsCrossedOutProperty =
        AvaloniaProperty.Register<BottomBarPreview, bool>(nameof(IsCrossedOut));

    public BottomBarPreview()
    {
        InitializeComponent();
        ShowCut();
    }

    public bool IsCrossedOut
    {
        get => GetValue(IsCrossedOutProperty);
        set => SetValue(IsCrossedOutProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsCrossedOutProperty)
        {
            ShowCut();
        }
    }

    private void ShowCut()
    {
        Cut.IsVisible = IsCrossedOut;
        Bar.Clip = IsCrossedOut ? (Geometry)Resources["SplitClip"]! : null;
    }
}
