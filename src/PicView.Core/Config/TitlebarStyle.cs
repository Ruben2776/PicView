namespace PicView.Core.Config;

/// <summary>
/// How the main window's titlebar looks. Stored as a number.
/// </summary>
public enum TitlebarStyle
{
    /// <summary>The titlebar with the menu, search, new-tab and drop-down buttons.</summary>
    Standard = 0,

    /// <summary>Only the logo (or the macOS window buttons), the centered title and the window buttons.</summary>
    Simple = 1
}
