using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace PicView.Avalonia.Animations;

/// <summary>
/// Draws the eye to one <see cref="Border"/> with a <c>searchPulse</c> style, such as the <c>searchBorder</c> class's:
/// its border takes the accent color and its background a tint of it, then both fade back; another control only gets
/// the class. The style's brush transitions do the fading, and its <see cref="Border.Background"/> is the one tinted, so
/// the border must not set its own. Pulsing another control, or the same one again, ends the pulse before it.
/// </summary>
public sealed class BorderPulse : IDisposable
{
    private const string ClassSearchPulse = "searchPulse";
    private const string AccentColorKey = "AccentColor";
    private const double PulseBackgroundOpacity = 0.14;

    // The border's brush transitions take 0.4 s each way, so the pulse is over after about 1.5 s
    private static readonly TimeSpan PulseHold = TimeSpan.FromMilliseconds(1100);

    private Control? _pulsed;
    private IDisposable? _timer;

    public void Pulse(Control control)
    {
        End();

        _pulsed = control;
        control.Classes.Add(ClassSearchPulse);

        if (control is Border border &&
            border.TryFindResource(AccentColorKey, border.ActualThemeVariant, out var resource) &&
            resource is Color accent)
        {
            border.Background = new SolidColorBrush(Tint(accent, BaseBackground(border)));
        }

        _timer = DispatcherTimer.RunOnce(End, PulseHold);
    }

    /// <summary>
    /// Takes the pulse away at once, if one is showing.
    /// </summary>
    public void End()
    {
        _timer?.Dispose();
        _timer = null;

        if (_pulsed is null)
        {
            return;
        }

        _pulsed.Classes.Remove(ClassSearchPulse);
        _pulsed.ClearValue(Border.BackgroundProperty);
        _pulsed = null;
    }

    public void Dispose() => End();

    /// <summary>
    /// The background <paramref name="border"/> fades back to, without a fade it is in the middle of.
    /// </summary>
    private static Color BaseBackground(Border border) =>
        border.GetBaseValue(Border.BackgroundProperty) is { HasValue: true, Value: ISolidColorBrush brush }
            ? Color.FromArgb((byte)Math.Round(brush.Color.A * brush.Opacity), brush.Color.R, brush.Color.G,
                brush.Color.B)
            : Colors.Transparent;

    /// <summary>
    /// <paramref name="accent"/> at <see cref="PulseBackgroundOpacity"/> laid over <paramref name="background"/>, so an
    /// opaque background stays opaque and a transparent one only gets the tint.
    /// </summary>
    private static Color Tint(Color accent, Color background)
    {
        const double top = PulseBackgroundOpacity;
        var under = background.A / 255.0 * (1 - top);
        var alpha = top + under;

        return Color.FromArgb(
            (byte)Math.Round(alpha * 255),
            Mix(accent.R, background.R),
            Mix(accent.G, background.G),
            Mix(accent.B, background.B));

        byte Mix(byte over, byte below) => (byte)Math.Round((over * top + below * under) / alpha);
    }
}
