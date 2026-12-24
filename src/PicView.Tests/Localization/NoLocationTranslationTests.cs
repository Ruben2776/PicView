using System.Text.Json;

namespace PicView.Tests.Localization;

/// <summary>
/// The message a map button shows for an image without a location is in every language file.
/// </summary>
public class NoLocationTranslationTests
{
    public static TheoryData<string> LanguageFiles
    {
        get
        {
            var files = new TheoryData<string>();
            foreach (var path in Directory.EnumerateFiles(LanguagesFolder(), "*.json"))
            {
                files.Add(Path.GetFileName(path));
            }

            return files;
        }
    }

    [Theory, MemberData(nameof(LanguageFiles))]
    public void NoLocation_InEveryLanguageFile_IsTranslated(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(LanguagesFolder(), file)));

        Assert.True(doc.RootElement.TryGetProperty("NoLocation", out var value), $"{file} lacks NoLocation");
        Assert.False(string.IsNullOrWhiteSpace(value.GetString()), $"{file} has an empty NoLocation");
    }

    private static string LanguagesFolder() => Path.Combine(SourceTree.Src, "PicView.Core", "Config", "Languages");
}
