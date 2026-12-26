using System.Text.Json;
using PicView.Core.Localization;

namespace PicView.Tests.Localization;

public class LanguageFileTests
{
    [Fact]
    public void EnglishFile_EveryModelProperty_HasAKey()
    {
        var keys = EnglishKeys();

        var missing = new List<string>();
        foreach (var property in typeof(LanguageModel).GetProperties())
        {
            if (property.PropertyType == typeof(string) && !keys.Contains(property.Name))
            {
                missing.Add(property.Name);
            }
        }

        Assert.True(missing.Count == 0, "Missing from en.json: " + string.Join(", ", missing));
    }

    [Fact]
    public void EnglishFile_EveryKey_HasAModelProperty()
    {
        var properties = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in typeof(LanguageModel).GetProperties())
        {
            if (property.PropertyType == typeof(string))
            {
                properties.Add(property.Name);
            }
        }

        var orphans = new List<string>();
        foreach (var key in EnglishKeys())
        {
            if (!properties.Contains(key))
            {
                orphans.Add(key);
            }
        }

        Assert.True(orphans.Count == 0, "Not in LanguageModel: " + string.Join(", ", orphans));
    }

    private static HashSet<string> EnglishKeys()
    {
        var path = Path.Combine(SourceTree.Src, "PicView.Core", "Config", "Languages", "en.json");
        using var document = JsonDocument.Parse(File.ReadAllBytes(path),
            new JsonDocumentOptions { AllowTrailingCommas = true });

        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            keys.Add(property.Name);
        }

        return keys;
    }
}
