using System.Text.RegularExpressions;

namespace PicView.Tests.Config;

/// <summary>
/// The App Settings have one write path (ADR-0058): nothing else assigns one in the record or saves the record.
/// </summary>
public partial class AppSettingRecordWritesTests
{
    // An assignment of a property of one of the record's groups, plain or compound; a comparison and a lambda's arrow
    // are not one. Not seen: a group held in a local first (var ui = Settings.UIProperties; ui.NavSpeed = 1), a
    // property split across lines, an increment or decrement, or a deconstruction.
    [GeneratedRegex(@"\bSettings[!?]?\.\w+[!?]?\.(?<name>\w+)\s*(\?\?|<<|>>>?|[-+*/%&|^])?=(?![=>])")]
    private static partial Regex RecordAssignment();

    [GeneratedRegex(@"\bSaveSettingsAsync\(")]
    private static partial Regex RecordSave();

    // The writers of the settings, and the record's own loading, resetting and moving; a new entry needs the same
    // reason. Paths are relative to src.
    private static readonly string[] AssignmentAllowedFiles =
    [
        "PicView.Core/ViewModels/GlobalSettingsViewModel.cs",
        "PicView.Core/ViewModels/ExtraSettings.cs",
        "PicView.Core/ViewModels/GallerySharedSettingsViewModel.cs",
        "PicView.Core/Config/SettingsManager.cs"
    ];

    // Each may assign only the named properties: what App Start works out for itself, and the toolbar layout, which
    // its editor writes before asking for the shared save.
    private static readonly (string Path, string Name)[] AssignmentAllowedProperties =
    [
        ("PicView.Avalonia/ColorManagement/ThemeManager.cs", "Dark"),
        ("PicView.Avalonia/ColorManagement/ThemeManager.cs", "UseSystemTheme"),
        ("PicView.Avalonia/StartUp/AppLifecycle.cs", "UseSystemAccent"),
        ("PicView.Avalonia/StartUp/AppLifecycle.cs", "ColorTheme"),
        ("PicView.Core/Localization/TranslationManager.cs", "UserLanguage"),
        ("PicView.Avalonia/WindowBehavior/WindowFunctions.cs", "Margin"),
        ("PicView.Avalonia/Controllers/BottomBarController.cs", "ToolbarButtons")
    ];

    // Where the save is defined, and the save of every shared file as PicView exits; a new entry needs the same reason.
    // Paths are relative to src.
    private static readonly string[] SaveAllowedFiles =
    [
        "PicView.Core/Config/SettingsManager.cs",
        "PicView.Avalonia/StartUp/SharedFiles.cs"
    ];

    private static bool IsComment(string line) => line.TrimStart().StartsWith("//", StringComparison.Ordinal);

    private static bool OffendsAssignment(string path, string line)
    {
        if (IsComment(line) || AssignmentAllowedFiles.Contains(path, StringComparer.Ordinal))
        {
            return false;
        }

        return RecordAssignment().Matches(line)
            .Any(match => !AssignmentAllowedProperties.Contains((path, match.Groups["name"].Value)));
    }

    private static bool OffendsSave(string path, string line) =>
        !IsComment(line) && !SaveAllowedFiles.Contains(path, StringComparer.Ordinal) && RecordSave().IsMatch(line);

    private const string Other = "PicView.Avalonia/Views/Other.cs";
    private const string ThemeManagerFile = "PicView.Avalonia/ColorManagement/ThemeManager.cs";

    [Theory]
    [InlineData(Other, "Settings.Zoom.ZoomSpeed = 1;", true)]
    [InlineData(Other, "SettingsManager.Settings.Theme.Dark = true;", true)]
    [InlineData(Other, "Settings!.Theme!.Dark = true;", true)]
    [InlineData(Other, "Settings?.Theme?.Dark = true;", true)]
    [InlineData(Other, "Settings.UIProperties.ToolbarButtons ??= [];", true)]
    [InlineData(Other, "Settings.Theme.Dark |= value;", true)]
    [InlineData(Other, "Settings.UIProperties.NavSpeed += 0.1;", true)]
    [InlineData(Other, "x => Settings.Zoom.ZoomSpeed = x", true)]
    [InlineData(Other, "if (Settings.Zoom.ZoomSpeed == 1)", false)]
    [InlineData(Other, "if (Settings.Zoom.ZoomSpeed >= 1 || Settings.Zoom.ZoomSpeed != 0)", false)]
    [InlineData(Other, "Settings.Theme.Dark => true,", false)]
    [InlineData(Other, "var speed = Settings.Zoom.ZoomSpeed;", false)]
    [InlineData(Other, "// Settings.Zoom.ZoomSpeed = 1;", false)]
    [InlineData(Other, "/// Settings.Zoom.ZoomSpeed = 1", false)]
    [InlineData(Other, "existingSettings.Gallery.ItemSpacing = 1", false)]
    [InlineData(Other, "globalSettings.ShowFadeButtons.Value = show", false)]
    [InlineData("PicView.Core/ViewModels/ExtraSettings.cs", "Settings.Zoom.ZoomSpeed = 1;", false)]
    [InlineData(ThemeManagerFile, "Settings.Theme.Dark = true;", false)]
    [InlineData(ThemeManagerFile, "Settings.Theme.ColorTheme = 1;", true)]
    [InlineData(ThemeManagerFile, "Settings.Theme.Dark = Settings.Theme.GlassTheme = true;", true)]
    public void OffendsAssignment_Line_MatchesTheRule(string path, string line, bool expected)
    {
        Assert.Equal(expected, OffendsAssignment(path, line));
    }

    [Fact]
    public void ProductionCode_AssignsAppSettingsOnlyOnTheirPath()
    {
        var offenders = SourceTree.FindOffenders(OffendsAssignment);

        Assert.True(offenders.Count == 0,
            "An App Setting is changed through its bindable, whose write-through stores and saves it:" +
            Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Theory]
    [InlineData(Other, "await SaveSettingsAsync().ConfigureAwait(false);", true)]
    [InlineData(Other, "_ = SettingsManager.SaveSettingsAsync();", true)]
    [InlineData(Other, "SettingsSave = new CoalescedSave(saveSettings ?? SaveSettingsAsync);", false)]
    [InlineData(Other, "// await SaveSettingsAsync();", false)]
    [InlineData("PicView.Avalonia/StartUp/SharedFiles.cs", "await SaveSettingsAsync().ConfigureAwait(true);", false)]
    public void OffendsSave_Line_MatchesTheRule(string path, string line, bool expected)
    {
        Assert.Equal(expected, OffendsSave(path, line));
    }

    [Fact]
    public void ProductionCode_SavesTheRecordOnlyThroughTheSharedSave()
    {
        var offenders = SourceTree.FindOffenders(OffendsSave);

        Assert.True(offenders.Count == 0,
            "The record is saved by the shared save (CoreViewModel.SettingsSave):" +
            Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }
}
