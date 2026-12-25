using PicView.Core.Config;

namespace PicView.Core.ColorHandling;

/// <summary>
/// What a window shows behind its content. The order is the order of the Settings window's choices.
/// </summary>
public enum WindowBackdrop
{
    /// <summary>An opaque window.</summary>
    None = 0,

    /// <summary>The acrylic blur of what is behind the window.</summary>
    Blur = 1,

    /// <summary>A see-through window, with no blur.</summary>
    Transparent = 2,

    /// <summary>The Mica material, on Windows 11 only.</summary>
    Mica = 3
}

/// <summary>
/// Reads and writes the window backdrop as the three flags on <see cref="Theme"/>. Kept as flags so that settings
/// files from before the choice keep what they had, and older versions still read <see cref="Theme.UseAcrylic"/>.
/// </summary>
public static class WindowBackdrops
{
    /// <summary>
    /// Whether the system offers the Mica backdrop: Windows 11 and later.
    /// </summary>
    public static bool IsMicaSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    /// <summary>
    /// The backdrop the current settings ask for.
    /// </summary>
    public static WindowBackdrop Current => FromSettings(SettingsManager.Settings.Theme, IsMicaSupported);

    /// <summary>
    /// The backdrop <paramref name="theme"/> asks for. The glass theme always blurs; otherwise no transparency wins,
    /// then Mica (a blur where Mica is not supported), then the blur, and with none of them the window is transparent.
    /// </summary>
    public static WindowBackdrop FromSettings(Theme theme, bool isMicaSupported) =>
        theme.GlassTheme ? WindowBackdrop.Blur : SavedChoice(theme, isMicaSupported);

    /// <summary>The backdrop the picker returns to when leaving Glass, even after a restart.</summary>
    internal static WindowBackdrop SavedChoice(Theme theme, bool isMicaSupported)
    {
        if (theme.UseNoTransparency)
        {
            return WindowBackdrop.None;
        }

        if (theme.UseMica)
        {
            return isMicaSupported ? WindowBackdrop.Mica : WindowBackdrop.Blur;
        }

        return theme.UseAcrylic ? WindowBackdrop.Blur : WindowBackdrop.Transparent;
    }

    /// <summary>
    /// Sets the flags on <paramref name="theme"/> so they ask for <paramref name="backdrop"/>, and for nothing else.
    /// </summary>
    public static void Write(Theme theme, WindowBackdrop backdrop)
    {
        theme.UseNoTransparency = backdrop == WindowBackdrop.None;
        theme.UseMica = backdrop == WindowBackdrop.Mica;
        theme.UseAcrylic = backdrop == WindowBackdrop.Blur;
    }

    /// <summary>
    /// Whether the window shows a material behind its content, so its own backgrounds can stay clear.
    /// </summary>
    public static bool HasEffect(WindowBackdrop backdrop) => backdrop is WindowBackdrop.Blur or WindowBackdrop.Mica;
}
