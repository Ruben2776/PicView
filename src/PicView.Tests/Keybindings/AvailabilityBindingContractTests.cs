using System.Text.RegularExpressions;
using PicView.Core.Availability;
using PicView.Core.Keybindings;

namespace PicView.Tests.Keybindings;

/// <summary>
/// ADR-0054: every item that runs a ruled Action binds the answer of the rule
/// <see cref="ActionRules.RuleOf"/> names. An item names its Action twice, once in <c>CommandParameter</c> and once in
/// its binding, and this is what catches the two drifting apart. It reads only XAML: ordinary toolbar buttons take
/// their answer from <c>ToolbarButtonEntry.IsEnabled</c>, and <c>ToolbarButtonTests</c> checks them (ADR-0059).
/// </summary>
public partial class AvailabilityBindingContractTests
{
    [Fact]
    public void RuledActionItem_BindsItsRule()
    {
        var total = 0;
        var offenders = new List<string>();
        var missed = new List<string>();

        foreach (var (relative, text) in AxamlFiles())
        {
            var scanned = 0;
            foreach (Match element in StartTagRegex().Matches(text))
            {
                var parameter = ActionParameterRegex().Match(element.Value);
                if (!parameter.Success || IsInsideComment(text, element.Index))
                {
                    continue;
                }

                scanned++;
                var action = parameter.Groups["action"].Value;
                var rule = ActionRules.RuleOf(action);
                if (rule == ActionRule.Always)
                {
                    continue;
                }

                total++;
                if (IsEnabledByCodeBehind(relative, element.Value, action))
                {
                    // Its code-behind is the single writer, so a binding here would be a second one
                    if (Regex.IsMatch(element.Value, @"\sIsEnabled="))
                    {
                        offenders.Add($"{relative}:{LineOf(text, element.Index)} Actions.{action} → no IsEnabled, " +
                                      "since its code-behind writes it");
                    }

                    continue;
                }

                var property = rule == ActionRule.ShowsCloseImage || IsHiddenInsteadOfDisabled(relative, element.Value, action)
                    ? "IsVisible"
                    : "IsEnabled";
                var expected = rule switch
                {
                    ActionRule.CanNavigateForwards or ActionRule.CanNavigateBackwards => $".{rule}.Value",
                    _ => $"Availability.{rule}.Value"
                };

                if (!BindsPath(element.Value, property, expected) &&
                    !BindsPathInPropertyElement(text, element, property, expected))
                {
                    var line = LineOf(text, element.Index);
                    offenders.Add($"{relative}:{line} Actions.{action} → {property} ending in {expected}");
                }
            }

            // A CommandParameter the start-tag scan did not see, in single quotes or an unusual tag, would otherwise
            // be skipped instead of checked
            var written = 0;
            foreach (Match occurrence in RawActionParameterRegex().Matches(text))
            {
                if (!IsInsideComment(text, occurrence.Index))
                {
                    written++;
                }
            }

            if (written != scanned)
            {
                missed.Add($"{relative}: {written} Action CommandParameters in the text, {scanned} seen by the scan");
            }
        }

        Assert.True(total > 0, "No item running a ruled Action was found; the scan is broken.");
        Assert.True(missed.Count == 0, "Files whose Action CommandParameters the start-tag scan missed:\n" +
                                       string.Join("\n", missed));
        Assert.True(offenders.Count == 0, "Items that run a ruled Action without binding its rule:\n" +
                                          string.Join("\n", offenders));
    }

    /// <summary>
    /// ADR-0017: the navigation flags are <c>bool</c>s, so a converter like <c>IsNotNull</c> turns them into "always
    /// enabled".
    /// </summary>
    [Fact]
    public void NoBinding_RunsANavigationFlagThroughAConverter()
    {
        var offenders = new List<string>();

        foreach (var (relative, text) in AxamlFiles())
        {
            foreach (Match binding in IsEnabledBindingRegex().Matches(text))
            {
                if (IsInsideComment(text, binding.Index))
                {
                    continue;
                }

                if (binding.Value.Contains("CanNavigate", StringComparison.Ordinal) &&
                    binding.Value.Contains("Converter=", StringComparison.Ordinal))
                {
                    offenders.Add($"{relative}:{LineOf(text, binding.Index)}");
                }
            }
        }

        Assert.True(offenders.Count == 0, "IsEnabled bindings that run a navigation flag through a converter:\n" +
                                          string.Join("\n", offenders));
    }

    /// <summary>
    /// ADR-0054 deleted the Tab's four writable availability flags, so no binding may name one again.
    /// </summary>
    [Fact]
    public void NoBinding_UsesADeletedShouldFlag()
    {
        var scanned = 0;
        var offenders = new List<string>();

        foreach (var (relative, text) in AxamlFiles())
        {
            foreach (Match binding in EnabledOrVisibleBindingRegex().Matches(text))
            {
                if (IsInsideComment(text, binding.Index))
                {
                    continue;
                }

                scanned++;
                if (DeletedFlagRegex().Match(binding.Value) is { Success: true } flag)
                {
                    offenders.Add($"{relative}:{LineOf(text, binding.Index)} {flag.Value}");
                }
            }
        }

        Assert.True(scanned > 0, "No IsEnabled or IsVisible binding was found; the scan is broken.");
        Assert.True(offenders.Count == 0, "Bindings that use a deleted availability flag:\n" +
                                          string.Join("\n", offenders));
    }

    [Theory]
    [InlineData("<MenuItem IsEnabled=\"{CompiledBinding Availability.CanCrop.Value, Mode=OneWay}\" />", true)]
    [InlineData("<MenuItem IsEnabled=\"{Binding Path=Availability.CanCrop.Value}\" />", true)]
    [InlineData("<Button IsEnabled=\"{CompiledBinding ParentWindowContext.Availability.CanCrop.Value}\" />", true)]
    [InlineData("<MenuItem IsEnabled=\"{CompiledBinding !Availability.CanCrop.Value}\" />", false)]
    [InlineData("<MenuItem IsEnabled=\"{CompiledBinding Availability.CanCrop.Value, Converter={x:Static ObjectConverters.IsNotNull}}\" />", false)]
    [InlineData("<MenuItem IsEnabled=\"{CompiledBinding Availability.CanPrint.Value}\" />", false)]
    [InlineData("<MenuItem IsEnabled=\"True\" />", false)]
    [InlineData("<MenuItem />", false)]
    public void BindsPath_Element_IsSeenOnlyForTheRulesPath(string element, bool bound)
    {
        Assert.Equal(bound, BindsPath(element, "IsEnabled", "Availability.CanCrop.Value"));
    }

    [Theory]
    [InlineData("<Button.IsEnabled><Binding Path=\"Availability.CanCrop.Value\" /></Button.IsEnabled></Button>", true)]
    [InlineData("<Button.IsEnabled><MultiBinding Converter=\"{x:Static BoolConverters.Or}\"><Binding Path=\"IsGalleryExpanded.Value\" /><Binding Path=\"Availability.CanCrop.Value\" /></MultiBinding></Button.IsEnabled></Button>", true)]
    [InlineData("<Button.IsEnabled><Binding Path=\"Availability.CanCrop.Value\" Converter=\"{x:Static ObjectConverters.IsNotNull}\" /></Button.IsEnabled></Button>", false)]
    [InlineData("<Button.IsEnabled><Binding Path=\"!Availability.CanCrop.Value\" /></Button.IsEnabled></Button>", false)]
    [InlineData("<Button.IsEnabled><Binding Path=\"Availability.CanPrint.Value\" /></Button.IsEnabled></Button>", false)]
    [InlineData("<Button.IsVisible><Binding Path=\"Availability.CanCrop.Value\" /></Button.IsVisible></Button>", false)]
    [InlineData("</Button><Button.IsEnabled><Binding Path=\"Availability.CanCrop.Value\" /></Button.IsEnabled>", false)]
    public void BindsPathInPropertyElement_IsSeenOnlyForTheRulesPath(string body, bool bound)
    {
        var text = "<Button CommandParameter=\"x\">" + body;
        var element = StartTagRegex().Match(text);
        Assert.Equal(bound, BindsPathInPropertyElement(text, element, "IsEnabled", "Availability.CanCrop.Value"));
    }

    private static bool BindsPath(string element, string property, string expected)
    {
        var attribute = Regex.Match(element, $"\\s{property}=\"(?<value>[^\"]*)\"");
        if (!attribute.Success)
        {
            return false;
        }

        var value = attribute.Groups["value"].Value;
        var binding = BindingRegex().Match(value);
        if (!binding.Success)
        {
            return false;
        }

        if (value.Contains("Converter=", StringComparison.Ordinal))
        {
            return false;
        }

        var path = FirstArgument(binding.Groups["args"].Value).Trim();
        if (path.StartsWith("Path=", StringComparison.Ordinal))
        {
            path = path["Path=".Length..].Trim();
        }

        return !path.StartsWith('!') && path.EndsWith(expected, StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether the item binds <paramref name="expected"/> in a property element, <c>&lt;Tag.IsEnabled&gt;</c>, between
    /// its start tag and its end tag: alone, or as one of a <c>MultiBinding</c>'s bindings, which combines the rule's
    /// answer with another condition, such as the expanded gallery that moves its selection either way.
    /// </summary>
    private static bool BindsPathInPropertyElement(string text, Match element, string property, string expected)
    {
        if (element.Value.EndsWith("/>", StringComparison.Ordinal))
        {
            return false;
        }

        var tag = TagNameRegex().Match(element.Value).Value;
        var bodyStart = element.Index + element.Length;
        var end = text.IndexOf($"</{tag}>", bodyStart, StringComparison.Ordinal);
        if (end < 0)
        {
            return false;
        }

        var body = text[bodyStart..end];
        var open = body.IndexOf($"<{tag}.{property}>", StringComparison.Ordinal);
        var close = open < 0 ? -1 : body.IndexOf($"</{tag}.{property}>", open, StringComparison.Ordinal);
        if (close < 0)
        {
            return false;
        }

        foreach (Match binding in PropertyElementBindingRegex().Matches(body[open..close]))
        {
            var path = binding.Groups["path"].Value.Trim();
            if (!binding.Value.Contains("Converter=", StringComparison.Ordinal) && !path.StartsWith('!') &&
                path.EndsWith(expected, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The binding's first argument, up to the first comma outside brackets and parentheses.
    /// </summary>
    private static string FirstArgument(string args)
    {
        var depth = 0;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case '(' or '[' or '{':
                    depth++;
                    break;
                case ')' or ']' or '}':
                    depth--;
                    break;
                case ',' when depth == 0:
                    return args[..i];
            }
        }

        return args;
    }

    private static IEnumerable<(string Relative, string Text)> AxamlFiles()
    {
        foreach (var file in Directory.EnumerateFiles(SourceTree.Src, "*.axaml", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(SourceTree.Src, file);
            var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (parts.Contains("bin") || parts.Contains("obj"))
            {
                continue;
            }

            yield return (relative, File.ReadAllText(file));
        }
    }

    /// <summary>
    /// The one item whose <c>IsEnabled</c> its code-behind writes instead of a binding: the compare bar's Zoom Out,
    /// which <c>CompareBar.ShowZoomOutButton</c> enables from <c>CanZoom</c> and the floor when zooming out below 100%
    /// is avoided. Matched by file, element name and Action, so nothing else can slip through.
    /// </summary>
    private static bool IsEnabledByCodeBehind(string relative, string element, string action) =>
        string.Equals(relative, Path.Combine("PicView.Avalonia", "Views", "Components", "CompareBar.axaml"),
            StringComparison.Ordinal) &&
        element.Contains("x:Name=\"ZoomOutButton\"", StringComparison.Ordinal) &&
        string.Equals(action, Actions.ZoomOut, StringComparison.Ordinal);

    /// <summary>
    /// The one item that binds its rule to <c>IsVisible</c> instead of <c>IsEnabled</c>: the drop-down menu's
    /// Panorama, which is hidden instead of disabled when its rule says no. Matched by file, element name and Action,
    /// so nothing else can slip through, and it must still bind the rule, through <c>IsVisible</c>.
    /// </summary>
    private static bool IsHiddenInsteadOfDisabled(string relative, string element, string action) =>
        string.Equals(relative, Path.Combine("PicView.Avalonia", "Views", "Menu", "DropDownMenu.axaml"),
            StringComparison.Ordinal) &&
        element.Contains("x:Name=\"PanoramaButton\"", StringComparison.Ordinal) &&
        string.Equals(action, Actions.Panorama, StringComparison.Ordinal);

    private static int LineOf(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;

    private static bool IsInsideComment(string text, int index)
    {
        var open = text.LastIndexOf("<!--", index, StringComparison.Ordinal);
        if (open < 0)
        {
            return false;
        }

        var close = text.LastIndexOf("-->", index, StringComparison.Ordinal);
        return close < open;
    }

    // A start tag, whose quoted attribute values may hold '>'
    [GeneratedRegex(@"<[\w:.]+(?:\s+[\w:.]+\s*=\s*""[^""]*"")*\s*/?>")]
    private static partial Regex StartTagRegex();

    [GeneratedRegex(@"\sCommandParameter=""\{x:Static\s+\w+:Actions\.(?<action>\w+)\}""")]
    private static partial Regex ActionParameterRegex();

    // Any CommandParameter naming an Action, however it is quoted or spaced
    [GeneratedRegex(@"CommandParameter\s*=\s*[""']\s*\{\s*x:Static\s+[^}]*Actions\.\w+\s*\}")]
    private static partial Regex RawActionParameterRegex();

    [GeneratedRegex(@"^\{(?:Compiled)?Binding\s+(?<args>.*)\}$", RegexOptions.Singleline)]
    private static partial Regex BindingRegex();

    // The element name of a start tag, after its '<'
    [GeneratedRegex(@"(?<=^<)[\w:.]+")]
    private static partial Regex TagNameRegex();

    // A Binding element in a property element, with its path; the whole tag is kept to see a converter on it
    [GeneratedRegex(@"<(?:Compiled)?Binding\s[^>]*?\bPath=""(?<path>[^""]*)""[^>]*>")]
    private static partial Regex PropertyElementBindingRegex();

    [GeneratedRegex(@"\sIsEnabled=""\{[^""]*\}""")]
    private static partial Regex IsEnabledBindingRegex();

    [GeneratedRegex(@"\sIs(?:Enabled|Visible)=""\{[^""]*\}""")]
    private static partial Regex EnabledOrVisibleBindingRegex();

    [GeneratedRegex(@"\b(?:ShouldCropBeEnabled|ShouldOptimizeImageBeEnabled|ShouldPrintBeEnabled|ShouldCloseImageBeVisible)\b")]
    private static partial Regex DeletedFlagRegex();
}
