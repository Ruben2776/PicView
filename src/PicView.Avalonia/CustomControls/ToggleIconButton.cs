using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Media;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// An <see cref="IconButton"/> that is either on or off, as <see cref="IsOn"/> says. It shows
/// <see cref="OnIcon"/> while on and <see cref="OffIcon"/> while off, and its theme gives it the accent color as
/// background while on.
/// </summary>
/// <remarks>
/// It does not change <see cref="IsOn"/> when clicked: bind it to the state its command toggles.
/// </remarks>
[PseudoClasses(OnPseudoClass)]
public class ToggleIconButton : IconButton
{
    internal const string OnPseudoClass = ":on";

    /// <summary>
    /// Defines the <see cref="IsOn"/> property.
    /// </summary>
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<ToggleIconButton, bool>(nameof(IsOn));

    /// <summary>
    /// Defines the <see cref="OnIcon"/> property.
    /// </summary>
    public static readonly StyledProperty<DrawingImage?> OnIconProperty =
        AvaloniaProperty.Register<ToggleIconButton, DrawingImage?>(nameof(OnIcon));

    /// <summary>
    /// Defines the <see cref="OffIcon"/> property.
    /// </summary>
    public static readonly StyledProperty<DrawingImage?> OffIconProperty =
        AvaloniaProperty.Register<ToggleIconButton, DrawingImage?>(nameof(OffIcon));

    protected override Type StyleKeyOverride => typeof(ToggleIconButton);

    /// <summary>
    /// Gets or sets whether the button is on.
    /// </summary>
    public bool IsOn
    {
        get => GetValue(IsOnProperty);
        set => SetValue(IsOnProperty, value);
    }

    /// <summary>
    /// Gets or sets the icon shown while <see cref="IsOn"/> is true.
    /// </summary>
    public DrawingImage? OnIcon
    {
        get => GetValue(OnIconProperty);
        set => SetValue(OnIconProperty, value);
    }

    /// <summary>
    /// Gets or sets the icon shown while <see cref="IsOn"/> is false.
    /// </summary>
    public DrawingImage? OffIcon
    {
        get => GetValue(OffIconProperty);
        set => SetValue(OffIconProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsOnProperty)
        {
            PseudoClasses.Set(OnPseudoClass, IsOn);
            UpdateIcon();
        }
        else if (change.Property == OnIconProperty || change.Property == OffIconProperty)
        {
            UpdateIcon();
        }
    }

    private void UpdateIcon()
    {
        SetCurrentValue(IconProperty, IsOn ? OnIcon : OffIcon);

        // A new icon takes the resting color, so give it back the hover color when it changes under the pointer,
        // as it does when clicked
        if (IsPointerOver)
        {
            TriggerPointerEntered();
        }
    }
}
