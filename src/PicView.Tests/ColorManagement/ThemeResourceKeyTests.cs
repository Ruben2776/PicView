using System.Text.RegularExpressions;

namespace PicView.Tests.ColorManagement;

public partial class ThemeResourceKeyTests
{
    // A missing DynamicResource falls back silently, so a renamed key only shows as a wrong or absent color
    [GeneratedRegex(@"\{(?:Static|Dynamic)Resource\s+(\w+)\s*\}")]
    private static partial Regex UsedInAxaml();

    // Colors looked up by name, as in UIHelper.GetBrush("AccentColor")
    [GeneratedRegex(@"\bGet(?:Brush|Color|SolidColorBrush|Arc)\([^;]*?""(\w+)""\)")]
    private static partial Regex UsedInCode();

    // Brushes and images looked up by name, as in this.TryFindResource("PasteBrush", ...)
    [GeneratedRegex(@"\b(?:TryFindResource|FindResource)\(\s*""(\w+)""")]
    private static partial Regex LookedUpInCode();

    [GeneratedRegex(@"x:Key=""(\w+)""")]
    private static partial Regex Defined();

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [Fact]
    public void ResourceKeys_UsedInTheSource_AreDefined()
    {
        var axaml = ReadSources("*.axaml").Select(x => (x.File, Text: Comment().Replace(x.Text, string.Empty))).ToList();
        var defined = axaml.SelectMany(x => Defined().Matches(x.Text)).Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

        var used = axaml.SelectMany(x => UsedInAxaml().Matches(x.Text).Select(m => (x.File, Key: m.Groups[1].Value)))
            .Concat(ReadSources("*.cs")
                .SelectMany(x => UsedInCode().Matches(x.Text).Select(m => (x.File, Key: m.Groups[1].Value)))
                .Concat(ReadSources("*.cs")
                    .SelectMany(x => LookedUpInCode().Matches(x.Text).Select(m => (x.File, Key: m.Groups[1].Value)))))
            .ToList();
        Assert.NotEmpty(used);

        var missing = used.Where(x => !defined.Contains(x.Key)).Select(x => $"{x.Key} in {x.File}").Distinct(StringComparer.Ordinal).ToList();

        Assert.True(missing.Count == 0,
            "Resource keys that are not defined:" + Environment.NewLine + string.Join(Environment.NewLine, missing));
    }

    [GeneratedRegex(@"\{StaticResource\s+(\w+)\s*\}")]
    private static partial Regex UsedStatically();

    [Fact]
    public void KeysTheLightThemeChanges_AreNotUsedStatically()
    {
        // A StaticResource is looked up once in the dark dictionary, so the light theme would show the dark color
        var axaml = ReadSources("*.axaml").Select(x => (x.File, Text: Comment().Replace(x.Text, string.Empty))).ToList();
        var colors = axaml.Single(static x => x.File.EndsWith("MainColors.axaml", StringComparison.Ordinal)).Text;
        var light = Defined().Matches(colors[colors.IndexOf("x:Key=\"Light\"", StringComparison.Ordinal)..])
            .Select(static m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("MainTextColor", light);

        var wrong = axaml.SelectMany(x => UsedStatically().Matches(x.Text).Select(m => (x.File, Key: m.Groups[1].Value)))
            .Where(x => light.Contains(x.Key)).Select(static x => $"{x.Key} in {x.File}").ToList();

        Assert.True(wrong.Count == 0,
            "Use DynamicResource for:" + Environment.NewLine + string.Join(Environment.NewLine, wrong));
    }

    private static IEnumerable<(string File, string Text)> ReadSources(string pattern)
    {
        var separator = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(SourceTree.Src, pattern, SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{separator}bin{separator}", StringComparison.Ordinal) &&
                           !file.Contains($"{separator}obj{separator}", StringComparison.Ordinal) &&
                           !file.Contains($"{separator}PicView.Tests{separator}", StringComparison.Ordinal))
            .Select(file => (Path.GetRelativePath(SourceTree.Src, file), File.ReadAllText(file)));
    }
}
