using System.Text.RegularExpressions;

namespace PicView.Tests.Config;

public partial class WindowSettingRecordReadsTests
{
    [GeneratedRegex(@"\bWindowProperties\b")]
    private static partial Regex WindowPropertiesWord();

    // The two properties that stay app-wide and are still read from the record.
    [GeneratedRegex(@"\bWindowProperties[!?]?\.(Margin|EscLeavesFullscreen)\b")]
    private static partial Regex AppWideRead();

    // A mention of the record's Sorting group; its two members that are not the Default File Order
    // (IncludeSubDirectories and FollowSystemSorting, App Settings of their own) are stripped first.
    [GeneratedRegex(@"\.Sorting\b")]
    private static partial Regex SortingGroup();

    [GeneratedRegex(@"[!?]?\.Sorting[!?]?\.(IncludeSubDirectories|FollowSystemSorting)\b")]
    private static partial Regex IncludeSubDirectoriesRead();

    // The nine record properties that moved onto the window, read or written through their group. The groups also
    // hold App Settings that stay on the record (OpeningMode, ZoomSpeed, ...), so the group must precede the
    // property; that keeps Translation.Looping and another type's ZoomToFit out. An alias of a whole group
    // (var ui = Settings.UIProperties;) is not caught, because those groups also hold App Settings.
    // Nor is a group and its property split across lines, or a property pattern (is { Looping: true }).
    [GeneratedRegex(@"\b(ImageScaling|Zoom|UIProperties)[!?]?\.(ShowImageSideBySide|ZoomToFit|ScrollEnabled|Looping|ShowInterface|ShowBottomNavBar|ShowHoverNavigationBar|BgColorChoice|IsConstrainBackgroundColorEnabled)\b")]
    private static partial Regex MovedImageInterfaceBackgroundRead();

    // The eight record properties of the Gallery group that moved onto the window, read or written through the
    // record's group. The receiver must be a name the record goes by in the tree (Settings, settings,
    // existingSettings, record, loaded, appSettings, ...); \b keeps a window's own `WindowSettings.Gallery.DockPosition`
    // (an ObservableValue on the view model) and a tab's `Gallery` view model out, since "WindowSettings" has no word
    // boundary before "Settings". The group also holds App Settings that stay on the record (ItemSpacing,
    // LineSpacing, ShowMotionPhotoBadges, GalleryMouseWheelBehavior, HideGalleryAtFileCount), which are not listed.
    // Not seen: the group held in a local first (var g = Settings.Gallery; g.DockPosition), a receiver with a name
    // not listed here, the group and its property split across lines, or a property pattern (is { DockPosition: ... }).
    [GeneratedRegex(@"\b(Settings|settings|record|existingSettings|appSettings|AppSettings|loaded|config|appConfig)[!?]?\.Gallery[!?]?\.(DockPosition|DockedGalleryStretchMode|ExpandedGalleryStretchMode|ExpandedGalleryDisplayMode|RowsWasLastUsedDisplayMode|DockedGalleryItemSize|ExpandedGalleryItemSize|IsGalleryDocked|GalleryThumbDockMode)\b")]
    private static partial Regex MovedGalleryRead();

    private static readonly string[] SkippedSegments = ["bin", "obj", "PicView.Tests", "PicView.Benchmarks"];
    // Exempt because they read WindowSettings itself or a tool window's own remembered placement (a different
    // WindowProperties); a new entry needs the same reason. Paths are relative to src.
    private static readonly string[] AllowedFiles =
    [
        @"PicView.Core/ViewModels/WindowSettings.cs",
        @"PicView.Core/Config/AppSettings.cs",
        @"PicView.Core/Config/SettingsManager.cs",
        @"PicView.Core/Config/RememberedWindowConfig.cs",
        @"PicView.Avalonia/Services/WindowInitializer.cs",
        @"PicView.Avalonia/Printing/PrintJobStarter.cs",
        @"PicView.Avalonia.Win32/Views/SettingsWindow.axaml.cs",
        @"PicView.Avalonia.Linux/Views/SettingsWindow.axaml.cs",
        @"PicView.Avalonia.MacOS/Views/SettingsWindow.axaml.cs"
    ];

    // Exempt because they read the Default File Order from the record and write it back, or define the record;
    // a new entry needs the same reason. Paths are relative to src.
    private static readonly string[] SortingAllowedFiles =
    [
        @"PicView.Core/FileSorting/FileOrder.cs",
        @"PicView.Core/Config/AppSettings.cs",
        @"PicView.Core/Config/SettingsManager.cs"
    ];

    private static bool OffendsSorting(string line)
    {
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return false;
        }

        var stripped = IncludeSubDirectoriesRead().Replace(line, string.Empty);
        return SortingGroup().IsMatch(stripped);
    }

    // Exempt because they seed the window's settings from the record and store them back when it closes, or define
    // the record; a new entry needs the same reason. Paths are relative to src.
    private static readonly string[] MovedSettingsAllowedFiles =
    [
        @"PicView.Core/ViewModels/WindowSettings.cs",
        @"PicView.Core/Config/AppSettings.cs",
        @"PicView.Core/Config/SettingsManager.cs"
    ];

    private static bool OffendsMovedSetting(string line)
    {
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return false;
        }

        return MovedImageInterfaceBackgroundRead().IsMatch(line);
    }

    // Exempt because they define the record and the window's gallery settings, seed the window's settings from the
    // record and store them back, or validate the loaded record; a new entry needs the same reason. Paths are
    // relative to src.
    private static readonly string[] GalleryAllowedFiles =
    [
        @"PicView.Core/ViewModels/WindowSettings.cs",
        @"PicView.Core/ViewModels/WindowGallerySettings.cs",
        @"PicView.Core/Config/AppSettings.cs",
        @"PicView.Core/Config/SettingsManager.cs"
    ];

    private static bool OffendsMovedGallery(string line)
    {
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return false;
        }

        return MovedGalleryRead().IsMatch(line);
    }

    private static List<string> FindOffenders(Func<string, bool> offends, string[] allowedFiles)
    {
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(SourceTree.Src, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(SourceTree.Src, file);
            var segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (segments.Any(s => SkippedSegments.Contains(s, StringComparer.Ordinal)) ||
                allowedFiles.Contains(string.Join('/', segments), StringComparer.Ordinal))
            {
                continue;
            }

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (offends(lines[i]))
                {
                    offenders.Add($"{relative}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        return offenders;
    }

    private static bool Offends(string line)
    {
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return false;
        }

        var stripped = AppWideRead().Replace(line, string.Empty);
        return WindowPropertiesWord().IsMatch(stripped);
    }

    [Theory]
    [InlineData("var properties = Settings.WindowProperties;", true)]
    [InlineData("_ = Settings.WindowProperties!.AutoFit;", true)]
    [InlineData("var m = Settings.WindowProperties.Margin;", false)]
    [InlineData("if (Settings.WindowProperties?.EscLeavesFullscreen == true)", false)]
    [InlineData("config.WindowProperties!.LastTab = 1;", true)]
    [InlineData("appConfig.WindowProperties!.TopMost = true;", true)]
    [InlineData("IWindowProperties x;", false)]
    [InlineData("RememberedWindowProperties x;", false)]
    [InlineData("// Settings.WindowProperties.AutoFit", false)]
    [InlineData("/// Settings.WindowProperties.AutoFit", false)]
    public void Offends_Line_MatchesTheRule(string line, bool expected)
    {
        Assert.Equal(expected, Offends(line));
    }

    [Fact]
    public void ProductionCode_ReadsWindowPropertiesOnlyThroughWindowSettings()
    {
        var offenders = FindOffenders(Offends, AllowedFiles);

        Assert.True(offenders.Count == 0,
            "Window Settings are read from the window, not the record:" + Environment.NewLine +
            string.Join(Environment.NewLine, offenders));
    }

    [Theory]
    [InlineData("var f = Settings.Sorting.SortPreference;", true)]
    [InlineData("Settings.Sorting!.Ascending = false;", true)]
    [InlineData("var sorting = Settings.Sorting;", true)]
    [InlineData("if (Settings.Sorting?.Name == true)", true)]
    [InlineData("var s = SettingsManager.Settings.Sorting.Name;", true)]
    [InlineData("if (Settings.Sorting.IncludeSubDirectories)", false)]
    [InlineData("if (Settings.Sorting!.IncludeSubDirectories)", false)]
    [InlineData("if (Settings.Sorting?.IncludeSubDirectories == true)", false)]
    [InlineData("if (Settings.Sorting.FollowSystemSorting)", false)]
    [InlineData("// Settings.Sorting.SortPreference", false)]
    [InlineData("/// Settings.Sorting.Ascending", false)]
    [InlineData("var x = tab.Order.Ordering;", false)]
    public void OffendsSorting_Line_MatchesTheRule(string line, bool expected)
    {
        Assert.Equal(expected, OffendsSorting(line));
    }

    [Fact]
    public void ProductionCode_ReadsTheSortOnlyThroughTheDirectoryOrders()
    {
        var offenders = FindOffenders(OffendsSorting, SortingAllowedFiles);

        Assert.True(offenders.Count == 0,
            "The sort field and direction belong to the Listed Directory (DirectoryOrders); the record holds only " +
            "the Default File Order, read through FileOrder:" +
            Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Theory]
    [InlineData("var a = Settings.ImageScaling.ShowImageSideBySide;", true)]
    [InlineData("Settings.ImageScaling!.ZoomToFit = true;", true)]
    [InlineData("if (Settings.Zoom?.ScrollEnabled == true)", true)]
    [InlineData("var l = Settings.UIProperties.Looping;", true)]
    [InlineData("Settings.UIProperties.ShowInterface = false;", true)]
    [InlineData("var b = SettingsManager.Settings.UIProperties.ShowBottomNavBar;", true)]
    [InlineData("var h = Settings.UIProperties.ShowHoverNavigationBar;", true)]
    [InlineData("var c = Settings.UIProperties.BgColorChoice;", true)]
    [InlineData("Settings.UIProperties.IsConstrainBackgroundColorEnabled = true;", true)]
    [InlineData("if (Settings.UIProperties.OpeningMode == OpeningMode.NewTab)", false)]
    [InlineData("var s = Settings.Zoom.ZoomSpeed;", false)]
    [InlineData("var n = Settings.ImageScaling.IsScalingSetToNearestNeighbor;", false)]
    [InlineData("var t = Translation.Looping;", false)]
    [InlineData("var f = input.ZoomToFit;", false)]
    [InlineData("// Settings.UIProperties.Looping", false)]
    [InlineData("/// Settings.Zoom.ScrollEnabled", false)]
    public void OffendsMovedSetting_Line_MatchesTheRule(string line, bool expected)
    {
        Assert.Equal(expected, OffendsMovedSetting(line));
    }

    [Fact]
    public void ProductionCode_ReadsTheMovedImageInterfaceAndBackgroundSettingsOnlyThroughTheWindow()
    {
        var offenders = FindOffenders(OffendsMovedSetting, MovedSettingsAllowedFiles);

        Assert.True(offenders.Count == 0,
            "These settings belong to the window (WindowSettings), not the record:" +
            Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Theory]
    [InlineData("var p = Settings.Gallery.DockPosition;", true)]
    [InlineData("settings.Gallery!.IsGalleryDocked = true;", true)]
    [InlineData("settings.Gallery!.GalleryThumbDockMode = GalleryThumbDockMode.AutoHide;", true)]
    [InlineData("var s = record.Gallery?.ExpandedGalleryItemSize;", true)]
    [InlineData("var s = SettingsManager.Settings.Gallery.DockedGalleryItemSize;", true)]
    [InlineData("Settings.Gallery.DockedGalleryStretchMode = x;", true)]
    [InlineData("Settings.Gallery.ExpandedGalleryStretchMode = x;", true)]
    [InlineData("Settings.Gallery.ExpandedGalleryDisplayMode = x;", true)]
    [InlineData("Settings.Gallery.RowsWasLastUsedDisplayMode = x;", true)]
    [InlineData("var i = Settings.Gallery.ItemSpacing;", false)]
    [InlineData("var i = Settings.Gallery.LineSpacing;", false)]
    [InlineData("var i = Settings.Gallery.ShowMotionPhotoBadges;", false)]
    [InlineData("var i = Settings.Gallery.GalleryMouseWheelBehavior;", false)]
    [InlineData("var i = Settings.Gallery.HideGalleryAtFileCount;", false)]
    [InlineData("var p = vm.WindowSettings.Gallery.DockPosition.Value;", false)]
    [InlineData("var p = WindowSettings.Gallery.IsGalleryDocked;", false)]
    [InlineData("var p = WindowSettings.Gallery.ThumbDockMode;", false)]
    [InlineData("var p = tab.Gallery.DockPosition;", false)]
    [InlineData("var p = windowSettings.Gallery.DockPosition;", false)]
    [InlineData("// Settings.Gallery.DockPosition", false)]
    [InlineData("/// Settings.Gallery.IsGalleryDocked", false)]
    [InlineData("/// Settings.Gallery.GalleryThumbDockMode", false)]
    public void OffendsMovedGallery_Line_MatchesTheRule(string line, bool expected)
    {
        Assert.Equal(expected, OffendsMovedGallery(line));
    }

    [Fact]
    public void ProductionCode_ReadsTheGalleryWindowSettingsOnlyThroughTheWindow()
    {
        var offenders = FindOffenders(OffendsMovedGallery, GalleryAllowedFiles);

        Assert.True(offenders.Count == 0,
            "The gallery's dock edge, stretch modes, display mode, item sizes and docked choice belong to the window " +
            "(WindowSettings.Gallery), not the record:" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }
}
