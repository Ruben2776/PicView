using Avalonia;
using Avalonia.Controls;

namespace PicView.Avalonia.Views.UC.Previews;

/// <summary>
/// A mini main window with its interface shown: the start-up logo on its background, between the titlebar and the
/// bottom toolbar. The titlebar is in the look of macOS when <see cref="IsMacLook"/>, otherwise of Windows and Linux.
/// </summary>
public partial class InterfacePreview : UserControl
{
    /// <summary>Whether the titlebar is drawn as on macOS; by default, whether PicView runs on macOS.</summary>
    public static readonly StyledProperty<bool> IsMacLookProperty =
        AvaloniaProperty.Register<InterfacePreview, bool>(nameof(IsMacLook), OperatingSystem.IsMacOS());

    public InterfacePreview()
    {
        InitializeComponent();
        ShowLook();
    }

    public bool IsMacLook
    {
        get => GetValue(IsMacLookProperty);
        init => SetValue(IsMacLookProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsMacLookProperty)
        {
            ShowLook();
        }
    }

    private void ShowLook()
    {
        var isMac = IsMacLook;
        WinLogo.IsVisible = !isMac;
        WinLeftButtons.IsVisible = !isMac;
        WinWindowButtons.IsVisible = !isMac;
        MacLights.IsVisible = isMac;
        MacRightButtons.IsVisible = isMac;
    }
}
