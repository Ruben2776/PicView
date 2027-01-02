using System.Globalization;
using PicView.Core.Keybindings;
using PicView.Core.Localization;

namespace PicView.Tests.Keybindings;

public class KeybindCategoryDefinitionTests
{
    [Fact]
    public void InterfaceConfiguration_ListsBothGalleryToggles()
    {
        var language = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));
        var entries = KeybindCategoryDefinition.GetInterfaceConfigurationEntries(language);

        Assert.Contains((Actions.ToggleGallery, "Show or hide image gallery"), entries);
        Assert.Contains((Actions.ToggleDockedGallery, "Show or hide docked gallery"), entries);
    }

    [Theory]
    [InlineData(Actions.ZoomTo50)]
    [InlineData(Actions.ZoomTo100)]
    [InlineData(Actions.ZoomTo150)]
    [InlineData(Actions.ZoomTo200)]
    public void ZoomPresets_TransformTheImageAndAreListedUnderZoom(string action)
    {
        Assert.True(KeybindCategoryDefinition.TransformsImage(action));
        Assert.Contains(KeybindCategoryDefinition.GetZoomEntries(new LanguageModel { Zoom = "Zoom" }),
            e => e.FunctionName == action && e.DisplayName == $"Zoom {action[6..]}%");
    }

    [Fact]
    public void GetNavigationEntries_ContainsExpectedFunctionNames()
    {
        var languageModel = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));
        var entries = KeybindCategoryDefinition.GetNavigationEntries(languageModel);
        Assert.NotNull(entries);
        Assert.NotEmpty(entries);

        var functionNames = entries.Select(e => e.FunctionName).ToList();

        Assert.Contains("Next", functionNames);
        Assert.Contains("Prev", functionNames);
        Assert.Contains("Last", functionNames);
        Assert.Contains("First", functionNames);
        Assert.Contains("NextFolder", functionNames);
        Assert.DoesNotContain("GalleryClick", functionNames);
    }

    [Fact]
    public void GetNavigationEntries_DisplayNamesFromTranslation()
    {
        var languageModel = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));
        var entries = KeybindCategoryDefinition.GetNavigationEntries(languageModel);
        Assert.NotNull(entries);
        Assert.NotEmpty(entries);

        var nextEntry = entries.First(e => e.FunctionName == "Next");
        Assert.Equal("Next image", nextEntry.DisplayName);

        var prevEntry = entries.First(e => e.FunctionName == "Prev");
        Assert.Equal("Previous image", prevEntry.DisplayName);
    }
    
    [Fact]
    public void GetAllCategories_EntriesAreNotEmpty()
    {
        var languageModel = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));
        var categories = KeybindCategoryDefinition.GetAllCategories(languageModel);

        foreach (var (categoryName, entries) in categories)
        {
            foreach (var (functionName, displayName) in entries)
            {
                Assert.False(string.IsNullOrEmpty(functionName),
                    $"Category '{categoryName}' has an entry with empty function name");
                Assert.False(string.IsNullOrEmpty(displayName),
                    $"Category '{categoryName}', function '{functionName}' has an empty display name");
            }
        }
    }

    [Fact]
    public void GetAllCategories_NoDuplicateFunctionNamesWithinCategory()
    {
        var languageModel = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));
        var categories = KeybindCategoryDefinition.GetAllCategories(languageModel);

        foreach (var (categoryName, entries) in categories)
        {
            var functionNames = entries.Select(e => e.FunctionName).ToList();
            var unique = functionNames.Distinct().ToList();
            Assert.True(functionNames.Count == unique.Count,
                $"Category '{categoryName}' has duplicate function names");
        }
    }

    [Fact]
    public void NullTranslationProperties_FallBackToEmptyString()
    {
        // LanguageModel with all null properties
        var t = new LanguageModel();
        var entries = KeybindCategoryDefinition.GetNavigationEntries(t);

        // Should not throw and all display names should be empty strings
        foreach (var (_, displayName) in entries)
        {
            Assert.NotNull(displayName);
        }
    }

    [Fact]
    public void GetCopyEntries_CopyBase64HasConcatenatedDisplayName()
    {
        var languageModel = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));
        var entries = KeybindCategoryDefinition.GetCopyEntries(languageModel);
        var base64Entry = entries.First(e => e.FunctionName == "CopyBase64");
        Assert.Equal("Copy base64", base64Entry.DisplayName);
    }

    [Fact]
    public void GetCopyEntries_CopyAxamlFollowsCopyBase64()
    {
        var languageModel = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));
        var entries = KeybindCategoryDefinition.GetCopyEntries(languageModel);
        var index = entries.FindIndex(e => e.FunctionName == Actions.CopyBase64);
        Assert.True(index >= 0);
        Assert.Equal((Actions.CopyAxaml, "Copy AXAML"), entries[index + 1]);
    }

    [Fact]
    public void GetCopyEntries_CopySvgFollowsCopyAxaml()
    {
        var languageModel = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));
        var entries = KeybindCategoryDefinition.GetCopyEntries(languageModel);
        var index = entries.FindIndex(e => e.FunctionName == Actions.CopyAxaml);
        Assert.True(index >= 0);
        Assert.Equal((Actions.CopySvg, "Copy SVG"), entries[index + 1]);
    }

    [Fact]
    public void GetCopyEntries_PlatformSpecificCutFile()
    {
        var languageModel = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));
        var entries = KeybindCategoryDefinition.GetCopyEntries(languageModel);
        var functionNames = entries.Select(e => e.FunctionName).ToList();

        if (OperatingSystem.IsMacOS())
        {
            Assert.DoesNotContain("CutFile", functionNames);
        }
        else
        {
            Assert.Contains("CutFile", functionNames);
        }
    }

    [Fact]
    public void GetContextualEntries_ListsEveryContextualActionWithTranslatedNames()
    {
        var languageModel = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));

        var entries = KeybindCategoryDefinition.GetContextualEntries(languageModel);

        Assert.Equal(KeybindCategoryDefinition.ContextualActionNames, entries.Select(e => e.FunctionName));
        Assert.Equal(
            [
                "Confirm", "Play / pause", "Next frame", "Previous frame", "Speed up", "Slow down", "Normal speed",
                languageModel.Up, languageModel.Down, languageModel.Left, languageModel.Right
            ],
            entries.Select(e => e.DisplayName));
    }

    [Fact]
    public void GetScrollAndRotateEntries_ListsRotateRightAndRotateLeft()
    {
        var languageModel = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));

        var entries = KeybindCategoryDefinition.GetScrollAndRotateEntries(languageModel);

        Assert.Contains(("RotateRight", languageModel.RotateRight ?? string.Empty), entries);
        Assert.Contains(("RotateLeft", languageModel.RotateLeft ?? string.Empty), entries);
        Assert.DoesNotContain(entries, e => e.FunctionName is "Up" or "Down");
    }

    [Fact]
    public void GetAllCategories_LeavesOutContextualActions()
    {
        var languageModel = TranslationManager.GetLanguageModel(new CultureInfo("en-US"));

        var functionNames = KeybindCategoryDefinition.GetAllCategories(languageModel)
            .SelectMany(c => c.Entries)
            .Select(e => e.FunctionName);

        Assert.DoesNotContain(functionNames, KeybindCategoryDefinition.IsContextualAction);
    }

    [Fact]
    public void IsWindowAction_IsTheToolWindowsCategoryAndFileAssociations()
    {
        var expected = KeybindCategoryDefinition.GetToolWindowsEntries(new LanguageModel())
            .Select(e => e.FunctionName)
            .Append(Actions.FileAssociationsWindow)
            .Order(StringComparer.Ordinal);

        var windowActions = KeybindCategoryDefinition.ActionNames
            .Where(KeybindCategoryDefinition.IsWindowAction)
            .Order(StringComparer.Ordinal);

        Assert.Equal(expected, windowActions);
    }

    [Theory]
    [InlineData("Print")]
    [InlineData("ShowFileProperties")]
    [InlineData("OpenWith")]
    [InlineData("Crop")]
    [InlineData("")]
    public void IsWindowAction_OtherActions_IsFalse(string action)
    {
        Assert.False(KeybindCategoryDefinition.IsWindowAction(action));
    }
}
