using System.Text.Json;
using PicView.Core.Localization;

namespace PicView.Tests.Localization;

/// <summary>
/// The Animations section's texts are in every language file, and English reads as the section specifies.
/// </summary>
[Collection("Sequential")]
public class AnimationTranslationTests
{
    private static readonly string[] Keys =
    [
        "Animations", "DisableGalleryAnimation", "DisableCopyAnimation", "DisableFadeAnimation", "DisableMenuAnimation"
    ];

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
    public void AnimationKeys_InEveryLanguageFile_AreTranslated(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(LanguagesFolder(), file)));
        foreach (var key in Keys)
        {
            Assert.True(doc.RootElement.TryGetProperty(key, out var value), $"{file} lacks {key}");
            Assert.False(string.IsNullOrWhiteSpace(value.GetString()), $"{file} has an empty {key}");
        }
    }

    [Fact]
    public void English_DisableMenuAnimation_ReadsAsSpecified()
    {
        Assert.True(TranslationManager.LoadLanguage("en"));
        Assert.Equal("Disable menu animations", TranslationManager.Translation.DisableMenuAnimation);
    }

    private static string LanguagesFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PicView.slnx")))
            {
                return Path.Combine(dir.FullName, "PicView.Core", "Config", "Languages");
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("PicView.slnx not found above " + AppContext.BaseDirectory);
    }
}
