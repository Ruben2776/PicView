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
                .SelectMany(x => UsedInCode().Matches(x.Text).Select(m => (x.File, Key: m.Groups[1].Value))))
            .ToList();
        Assert.NotEmpty(used);

        var missing = used.Where(x => !defined.Contains(x.Key)).Select(x => $"{x.Key} in {x.File}").Distinct(StringComparer.Ordinal).ToList();

        Assert.True(missing.Count == 0,
            "Resource keys that are not defined:" + Environment.NewLine + string.Join(Environment.NewLine, missing));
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
