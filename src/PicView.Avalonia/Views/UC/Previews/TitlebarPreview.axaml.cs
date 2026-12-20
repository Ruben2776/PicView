using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using PicView.Core.Config;

namespace PicView.Avalonia.Views.UC.Previews;

/// <summary>
/// A mini main window, the start-up logo on its background, under a titlebar of <see cref="TitlebarStyle"/>: in the
/// look of macOS when <see cref="IsMacLook"/>, otherwise of Windows and Linux, which share one titlebar.
/// </summary>
public partial class TitlebarPreview : UserControl
{
    public static readonly StyledProperty<TitlebarStyle> TitlebarStyleProperty =
        AvaloniaProperty.Register<TitlebarPreview, TitlebarStyle>(nameof(TitlebarStyle));

    /// <summary>Whether the titlebar is drawn as on macOS; by default, whether PicView runs on macOS.</summary>
    public static readonly StyledProperty<bool> IsMacLookProperty =
        AvaloniaProperty.Register<TitlebarPreview, bool>(nameof(IsMacLook), OperatingSystem.IsMacOS());

    private static readonly Thickness Divider = new(1, 0, 0, 0);

    public TitlebarPreview()
    {
        InitializeComponent();
        ShowStyle();
    }

    public TitlebarStyle TitlebarStyle
    {
        get => GetValue(TitlebarStyleProperty);
        set => SetValue(TitlebarStyleProperty, value);
    }

    public bool IsMacLook
    {
        get => GetValue(IsMacLookProperty);
        set => SetValue(IsMacLookProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TitlebarStyleProperty || change.Property == IsMacLookProperty)
        {
            ShowStyle();
        }
    }

    private void ShowStyle()
    {
        var isSimple = TitlebarStyle == TitlebarStyle.Simple;
        var isMac = IsMacLook;

        WinLogo.IsVisible = !isMac;
        WinLeftButtons.IsVisible = !isMac && !isSimple;
        WinTabButtons.IsVisible = !isMac && !isSimple;
        WinWindowButtons.IsVisible = !isMac;
        MacLights.IsVisible = isMac;
        MacRightButtons.IsVisible = isMac && !isSimple;

        // The simple titlebar centers its title across the whole bar; the standard one starts it after the buttons
        Grid.SetColumn(Title, isSimple ? 0 : 1);
        Grid.SetColumnSpan(Title, isSimple ? 3 : 1);
        Title.HorizontalAlignment = isSimple ? HorizontalAlignment.Center : HorizontalAlignment.Left;

        // Only the standard titlebar has lines between its window buttons
        foreach (var button in WinWindowButtons.Children.OfType<Border>())
        {
            button.BorderThickness = isSimple ? default : Divider;
        }
    }
}
