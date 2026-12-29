namespace PicView.Core.Localization;

/// <summary>
/// Keeps a value that is not a sentence, such as a file name or a size, in order inside a text of PicView's language.
/// </summary>
public static class LeftToRightText
{
    /// <summary>
    /// Puts <paramref name="value"/> between the invisible marks of a left to right isolate when PicView's language is
    /// written right to left. There "001.jpg" would read "jpg.001". For showing only: the marks are part of the text.
    /// </summary>
    public static string Isolate(string value) => TranslationManager.IsRightToLeft ? $"\u2066{value}\u2069" : value;
}
