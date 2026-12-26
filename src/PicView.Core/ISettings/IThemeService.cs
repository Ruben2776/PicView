namespace PicView.Core.ISettings;

/// <summary>
/// Applies what the settings record says about the theme; it writes none of it (ADR-0058).
/// </summary>
public interface IThemeService
{
    /// <summary>
    /// Applies the theme, with its accent colors and backdrops.
    /// </summary>
    void ApplyTheme();

    /// <summary>
    /// Applies the accent colors of the color theme.
    /// </summary>
    void ApplyColorTheme();

    /// <summary>
    /// Applies the backdrop behind every open window.
    /// </summary>
    void ApplyBackdrop();

    /// <summary>
    /// Sets the Active Main Window's background choice; does nothing when no Main Window is active.
    /// </summary>
    void SetBackground(int backgroundIndex);
}
