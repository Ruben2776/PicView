using System.Text.Json;

namespace PicView.Tests.Localization;

/// <summary>
/// The Window system setting's texts are in every language file.
/// </summary>
public class WindowSystemTranslationTests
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
    public void WindowSystem_InEveryLanguageFile_IsTranslated(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(LanguagesFolder(), file)));

        foreach (var key in new[] { "WindowSystem", "WindowSystemAppliesNextStart" })
        {
            Assert.True(doc.RootElement.TryGetProperty(key, out var value), $"{file} lacks {key}");
            Assert.False(string.IsNullOrWhiteSpace(value.GetString()), $"{file} has an empty {key}");
        }
    }

    private static string LanguagesFolder() => Path.Combine(SourceTree.Src, "PicView.Core", "Config", "Languages");
}
