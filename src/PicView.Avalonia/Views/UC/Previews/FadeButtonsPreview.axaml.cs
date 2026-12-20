using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace PicView.Avalonia.Views.UC.Previews;

/// <summary>
/// A mini main window with its interface hidden, the start-up logo on its background, with the buttons that fade in
/// on mouse hover: the title and window buttons, the navigation arrows, the hover bar and the gallery shortcut. When
/// <see cref="IsCrossedOut"/>, a diagonal line cuts it apart, for the fade-in buttons disabled.
/// </summary>
public partial class FadeButtonsPreview : UserControl
{
    public static readonly StyledProperty<bool> IsCrossedOutProperty =
        AvaloniaProperty.Register<FadeButtonsPreview, bool>(nameof(IsCrossedOut));

    public FadeButtonsPreview()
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
        Frame.Clip = IsCrossedOut ? (Geometry)Resources["SplitClip"]! : null;
    }
}
