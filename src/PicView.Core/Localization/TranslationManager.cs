using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using PicView.Core.DebugTools;
using ZLinq;
using ZLinq.Linq;
using ZLinq.Traversables;

namespace PicView.Core.Localization;

[JsonSourceGenerationOptions(AllowTrailingCommas = true)]
[JsonSerializable(typeof(LanguageModel))]
internal partial class LanguageSourceGenerationContext : JsonSerializerContext;

/// <summary>
/// Helper class for managing language-related tasks, including loading and switching languages.
/// </summary>
public static class TranslationManager
{
    /// <summary>
    /// The current language model containing translations.
    /// </summary>
    public static LanguageModel Translation { get; private set; } = new();

    /// <summary>
    /// Whether the loaded language is written right to left, as Hebrew and Arabic are. It is the language of the file
    /// that was loaded, so a language with no translation is laid out as the English it falls back to.
    /// </summary>
    public static bool IsRightToLeft { get; private set; }

    /// <summary>
    /// Initializes the language model by setting all strings to empty.
    /// </summary>
    /// <remarks>
    /// This is used to defer loading translations until explicitly needed.
    /// </remarks>
    public static void Init()
    {
        Translation = new LanguageModel();
    }

    /// <summary>
    /// Puts a language model in place and returns the one it replaced, so a test can restore it.
    /// </summary>
    internal static LanguageModel Swap(LanguageModel model)
    {
        var previous = Translation;
        Translation = model;
        return previous;
    }

    /// <summary>
    /// Loads the language file based on the provided ISO language code.
    /// </summary>
    /// <param name="isoLanguageCode">The ISO language code (e.g., 'en', 'da').</param>
    /// <returns>Returns true if the language file was successfully loaded; false if an error occurred.</returns>
    public static bool LoadLanguage(string isoLanguageCode)
    {
        var jsonLanguageFile = DetermineLanguageFilePath(isoLanguageCode);

        try
        {
            LoadLanguageFromFile(jsonLanguageFile);
            return true;
        }
        catch (FileNotFoundException fnfEx)
        {
            DebugHelper.LogDebug(nameof(TranslationManager), nameof(LoadLanguage), fnfEx);
            return false;
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(TranslationManager), nameof(LoadLanguage), ex);
            return false;
        }
    }

    /// <summary>
    /// Determines the correct language based on the system's current culture and loads the corresponding language file.
    /// </summary>
    public static void DetermineAndLoadLanguage()
    {
        var isoLanguageCode = DetermineCorrectLanguage();
        Settings.UIProperties.UserLanguage = isoLanguageCode;
        LoadLanguage(isoLanguageCode);
    }

    /// <summary>
    /// Retrieves a list of available language files in the language directory.
    /// </summary>
    /// <returns>An enumerable collection of paths to available language JSON files.</returns>
    public static ValueEnumerable<Where<Children<FileSystemInfoTraverser, FileSystemInfo>, FileSystemInfo>, FileSystemInfo> GetLanguages() =>
        new DirectoryInfo(GetLanguagesDirectory)
            .ChildrenAndSelf()
            .Where(x => x.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Determines the file path for the specified ISO language code.
    /// </summary>
    /// <param name="isoLanguageCode">The ISO language code representing the desired language.</param>
    /// <returns>The file path of the matching language file, or the English language file as a fallback.</returns>
    private static string DetermineLanguageFilePath(string isoLanguageCode)
    {
        var matchingFile = GetLanguages().Where(x =>
            x.Name.StartsWith(isoLanguageCode, StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
        return matchingFile?.FullName ?? Path.Combine(GetLanguagesDirectory, "en.json");
    }

    /// <summary>
    /// Loads a language from the specified file path.
    /// </summary>
    /// <param name="filePath">The path to the language JSON file.</param>
    /// <exception cref="FileNotFoundException">Thrown when the language file is not found.</exception>
    private static void LoadLanguageFromFile(string filePath)
    {
        var jsonString = File.ReadAllBytes(filePath);
        if (JsonSerializer.Deserialize(jsonString, typeof(LanguageModel), LanguageSourceGenerationContext.Default) is LanguageModel language)
        {
            Translation = language;
            IsRightToLeft = IsRightToLeftLanguage(Path.GetFileNameWithoutExtension(filePath));
        }
    }

    /// <summary>
    /// Whether the language of <paramref name="isoLanguageCode"/> is written right to left. False when there is no such
    /// language.
    /// </summary>
    public static bool IsRightToLeftLanguage(string? isoLanguageCode)
    {
        if (string.IsNullOrEmpty(isoLanguageCode))
        {
            return false;
        }

        try
        {
            return CultureInfo.GetCultureInfo(isoLanguageCode).TextInfo.IsRightToLeft;
        }
        catch (CultureNotFoundException)
        {
            // A stored language that was edited by hand, which loads as English
            return false;
        }
    }
    
    public static LanguageModel GetLanguageModel(CultureInfo cultureInfo)
    {
        var isoLanguageCode = DetermineCorrectLanguage(cultureInfo);
        var jsonLanguageFile = DetermineLanguageFilePath(isoLanguageCode);
        var bytes = File.ReadAllBytes(jsonLanguageFile);
        if (JsonSerializer.Deserialize(bytes, typeof(LanguageModel), LanguageSourceGenerationContext.Default) is LanguageModel language)
        {
            Translation = language;
        }
        return Translation;
    }

    /// <summary>
    /// Retrieves the directory path where language files are stored.
    /// </summary>
    /// <returns>The path to the language files directory.</returns>
    public static string GetLanguagesDirectory => 
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config/Languages/");

    /// <summary>
    /// Determines the correct language code based on the system's current UI culture.
    /// </summary>
    /// <param name="cultureInfo">Optional culture to determine language for. If null, <see cref="CultureInfo.CurrentUICulture"/> is used.</param>
    /// <returns>The ISO language code to use for translations.</returns>
    public static string DetermineCorrectLanguage(CultureInfo? cultureInfo = null)
    {
        var userCulture = cultureInfo ?? CultureInfo.CurrentUICulture;
        var baseLanguageCode = userCulture.TwoLetterISOLanguageName; // Gets 'da' from 'da-DK'

        // Handle special cases, e.g., Chinese or different regions.
        // ReSharper disable once ConvertSwitchStatementToSwitchExpression
        switch (baseLanguageCode)
        {
            case "zh":
                // Simplified Chinese vs Traditional Chinese
                return userCulture.Name switch
                {
                    "zh-TW" or "zh-HK" or "zh-MO" => "zh-TW", // Traditional Chinese
                    var name when name.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase) => "zh-TW",
                    _ => "zh-CN" // Default to Simplified Chinese
                };
            case "sr":
                // Serbian Cyrillic vs Serbian Latin
                return userCulture.Name switch
                {
                    var name when name.StartsWith("sr-Latn", StringComparison.OrdinalIgnoreCase) => "sr-Latn",
                    _ => "sr-Cyrl" // Default to Serbian Cyrillic
                };
            case "de":
                // Handle German-speaking regions (Austria, Germany, Switzerland)
                return "de"; // Map all 'de-*' to 'de'
            case "pt":
                return "pt-br";
            default:
                var languageFilePath = DetermineLanguageFilePath(baseLanguageCode);
                return Path.GetFileNameWithoutExtension(languageFilePath)!;
        }
    }
}
