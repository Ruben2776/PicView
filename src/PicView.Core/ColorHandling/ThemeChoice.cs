using PicView.Core.Config;

namespace PicView.Core.ColorHandling;

/// <summary>
/// The theme the user chooses. The order is the order of the Settings window's choices.
/// </summary>
public enum ThemeChoice
{
    Dark = 0,
    Light = 1,
    Glass = 2
}

/// <summary>
/// Reads and writes the theme choice as the flags on <see cref="Theme"/>.
/// </summary>
public static class ThemeChoices
{
    /// <summary>
    /// The choice <paramref name="theme"/> holds. The glass theme ignores light and dark.
    /// </summary>
    public static ThemeChoice Of(Theme theme)
    {
        if (theme.GlassTheme)
        {
            return ThemeChoice.Glass;
        }

        return theme.Dark ? ThemeChoice.Dark : ThemeChoice.Light;
    }

    /// <summary>
    /// Sets the flags on <paramref name="theme"/> to <paramref name="choice"/>, which stops following the system
    /// appearance. Glass leaves <see cref="Theme.Dark"/> as it is.
    /// </summary>
    public static void Write(Theme theme, ThemeChoice choice)
    {
        theme.UseSystemTheme = false;
        theme.GlassTheme = choice == ThemeChoice.Glass;
        if (choice != ThemeChoice.Glass)
        {
            theme.Dark = choice == ThemeChoice.Dark;
        }
    }
}
