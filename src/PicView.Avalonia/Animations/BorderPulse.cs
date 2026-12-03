using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace PicView.Avalonia.Animations;

/// <summary>
/// Draws the eye to one <see cref="Border"/> with the <c>searchBorder</c> class: its border takes the accent color and
/// its background a tint of it, then both fade back; another control only gets the class. The class's brush transitions
/// do the fading. Pulsing another control, or the same one again, ends the pulse before it.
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
            border.Background = new SolidColorBrush(accent, PulseBackgroundOpacity);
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
}
