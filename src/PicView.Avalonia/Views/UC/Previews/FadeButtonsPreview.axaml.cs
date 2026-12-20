using Avalonia;
using Avalonia.Controls;

namespace PicView.Avalonia.Views.UC.Previews;

/// <summary>
/// A mini main window with its interface hidden, the start-up logo on its background: with the buttons that fade in
/// on mouse hover (the title and window buttons, the navigation arrows, the hover bar and the gallery shortcut) when
/// <see cref="ShowsButtons"/>, otherwise the logo alone.
/// </summary>
public partial class FadeButtonsPreview : UserControl
{
    public static readonly StyledProperty<bool> ShowsButtonsProperty =
        AvaloniaProperty.Register<FadeButtonsPreview, bool>(nameof(ShowsButtons), true);

    public FadeButtonsPreview()
    {
        InitializeComponent();
        FadeButtons.IsVisible = ShowsButtons;
    }

    public bool ShowsButtons
    {
        get => GetValue(ShowsButtonsProperty);
        set => SetValue(ShowsButtonsProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShowsButtonsProperty)
        {
            FadeButtons.IsVisible = ShowsButtons;
        }
    }
}
