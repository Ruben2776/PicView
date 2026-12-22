using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace PicView.Avalonia.Views.UC.Previews;

/// <summary>
/// A mini main window with its interface hidden, the start-up logo on its background, with the buttons that fade in
/// on mouse hover: the title and window buttons, the navigation arrows, the hover bar and the gallery shortcut. When
/// <see cref="IsCrossedOut"/>, a diagonal line cuts it apart, for the fade-in buttons disabled. The window buttons are
/// in the look of macOS, on the left, when <see cref="IsMacLook"/>, otherwise of Windows and Linux, on the right.
/// </summary>
public partial class FadeButtonsPreview : UserControl
{
    public static readonly StyledProperty<bool> IsCrossedOutProperty =
        AvaloniaProperty.Register<FadeButtonsPreview, bool>(nameof(IsCrossedOut));

    /// <summary>Whether the window buttons are drawn as on macOS; by default, whether PicView runs on macOS.</summary>
    public static readonly StyledProperty<bool> IsMacLookProperty =
        AvaloniaProperty.Register<FadeButtonsPreview, bool>(nameof(IsMacLook), OperatingSystem.IsMacOS());

    public FadeButtonsPreview()
    {
        InitializeComponent();
        ShowCut();
        ShowLook();
    }

    public bool IsCrossedOut
    {
        get => GetValue(IsCrossedOutProperty);
        set => SetValue(IsCrossedOutProperty, value);
    }

    public bool IsMacLook
    {
        get => GetValue(IsMacLookProperty);
        init => SetValue(IsMacLookProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsCrossedOutProperty)
        {
            ShowCut();
        }
        else if (change.Property == IsMacLookProperty)
        {
            ShowLook();
        }
    }

    private void ShowLook()
    {
        var isMac = IsMacLook;
        WindowButtons.IsVisible = !isMac;
        MacLights.IsVisible = isMac;
    }

    private void ShowCut()
    {
        Cut.IsVisible = IsCrossedOut;
        Frame.Clip = IsCrossedOut ? (Geometry)Resources["SplitClip"]! : null;
    }
}
