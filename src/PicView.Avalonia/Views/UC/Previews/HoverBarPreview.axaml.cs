using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace PicView.Avalonia.Views.UC.Previews;

/// <summary>
/// The hover bar alone: its buttons and the file slider. When <see cref="IsCrossedOut"/>, a diagonal line cuts it
/// apart, for the hover bar hidden.
/// </summary>
public partial class HoverBarPreview : UserControl
{
    public static readonly StyledProperty<bool> IsCrossedOutProperty =
        AvaloniaProperty.Register<HoverBarPreview, bool>(nameof(IsCrossedOut));

    public HoverBarPreview()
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
