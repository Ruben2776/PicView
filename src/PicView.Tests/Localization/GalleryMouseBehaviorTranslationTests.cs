using System.Text.Json;
using PicView.Core.Localization;

namespace PicView.Tests.Localization;

/// <summary>
/// The gallery mouse behavior texts are in every language file, and English reads as the setting specifies.
/// </summary>
[Collection("Sequential")]
public class GalleryMouseBehaviorTranslationTests
{
    private static readonly string[] Keys =
    [
        "GalleryMouseBehavior", "ClickToDragImage", "NoImageDragging", "DragToScrollGallery"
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
    public void MouseBehaviorKeys_InEveryLanguageFile_AreTranslated(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(LanguagesFolder(), file)));
        foreach (var key in Keys)
        {
            Assert.True(doc.RootElement.TryGetProperty(key, out var value), $"{file} lacks {key}");
            Assert.False(string.IsNullOrWhiteSpace(value.GetString()), $"{file} has an empty {key}");
        }
    }

    [Fact]
    public void English_MouseBehavior_ReadsAsSpecified()
    {
        Assert.True(TranslationManager.LoadLanguage("en"));
        Assert.Equal("Gallery mouse behavior", TranslationManager.Translation.GalleryMouseBehavior);
        Assert.Equal("Click to drag image", TranslationManager.Translation.ClickToDragImage);
        Assert.Equal("No image dragging", TranslationManager.Translation.NoImageDragging);
        Assert.Equal("Drag to scroll the gallery", TranslationManager.Translation.DragToScrollGallery);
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
