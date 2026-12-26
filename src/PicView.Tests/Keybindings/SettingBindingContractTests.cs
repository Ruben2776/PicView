using System.Text.RegularExpressions;

namespace PicView.Tests.Keybindings;

public partial class SettingBindingContractTests
{
    /// <summary>
    /// ADR-0020: a published setting with a toggle Action must have a OneWay binding. That includes the first window's read-only
    /// scalars on <c>AppSettings</c> (ADR-0057). A ToggleButton binds
    /// IsChecked TwoWay by default, so a TwoWay checkbox beside an Action that also writes
    /// the setting toggles twice. Every such binding, to a shared setting or to a Main Window's own (ADR-0009), must
    /// say <c>Mode=OneWay</c>.
    /// </summary>
    [Fact]
    public void IsChecked_BoundToAPublishedSetting_IsOneWay()
    {
        var root = FindSourceRoot();
        var total = 0;
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(root, "*.axaml", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file);
            var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (parts.Contains("bin") || parts.Contains("obj"))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            foreach (Match match in IsCheckedBindingRegex().Matches(text))
            {
                var binding = match.Value;
                if (!binding.Contains("GlobalSettings.", StringComparison.Ordinal) &&
                    !binding.Contains("AppSettings.", StringComparison.Ordinal) &&
                    !binding.Contains("WindowSettings.", StringComparison.Ordinal))
                {
                    continue;
                }

                // Stay Centered, Zoom Resizes Window, Scroll to change images and Avoid Zooming Out have no Action: each
                // one's control is its one writer, so its binding is TwoWay on purpose. No setting on Extra has an
                // Action either (ADR-0058)
                if (binding.Contains(ExtraSettingsBinding, StringComparison.Ordinal) ||
                    binding.Contains(StayCenteredBinding, StringComparison.Ordinal) ||
                    binding.Contains(ZoomResizesWindowBinding, StringComparison.Ordinal) ||
                    binding.Contains(ScrollChangingImagesBinding, StringComparison.Ordinal) ||
                    binding.Contains(AvoidingZoomingOutBinding, StringComparison.Ordinal))
                {
                    continue;
                }

                if (IsInsideComment(text, match.Index))
                {
                    continue;
                }

                // Crop and Animations have no toggle Actions. Their controls write through the binding (see
                // CropControlTests and AnimationSettingsViewTests).
                var start = text.LastIndexOf('<', match.Index);
                if (DirectSettingRegex().IsMatch(binding) && start >= 0 &&
                    !text.AsSpan(start, text.IndexOf('>', match.Index) - start).Contains("Command=", StringComparison.Ordinal))
                {
                    continue;
                }

                total++;
                if (!binding.Contains("Mode=OneWay", StringComparison.Ordinal))
                {
                    var line = text.AsSpan(0, match.Index).Count('\n') + 1;
                    offenders.Add($"{relative}:{line}");
                }
            }
        }

        Assert.True(total > 0, "No IsChecked binding to a published setting was found; the scan is broken.");
        Assert.True(offenders.Count == 0, "IsChecked bindings to a published setting without Mode=OneWay:\n" +
                                          string.Join("\n", offenders));
    }

    /// <summary>
    /// ADR-0009: a menu item that shows a toggled setting's state toggles it through its Action, so clicking it is
    /// never a check mark that changes nothing.
    /// </summary>
    [Fact]
    public void MenuItem_ShowingAToggledSetting_RunsAnAction()
    {
        var root = FindSourceRoot();
        var total = 0;
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(root, "*.axaml", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file);
            var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (parts.Contains("bin") || parts.Contains("obj"))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            foreach (Match match in StyledMenuItemRegex().Matches(text))
            {
                var isChecked = IsCheckedBindingRegex().Match(match.Value);
                if (!isChecked.Success || IsInsideComment(text, match.Index) ||
                    (!isChecked.Value.Contains("GlobalSettings.", StringComparison.Ordinal) &&
                     !isChecked.Value.Contains("AppSettings.", StringComparison.Ordinal) &&
                     !isChecked.Value.Contains("WindowSettings.", StringComparison.Ordinal)))
                {
                    continue;
                }

                total++;
                var hasCommand = match.Value.Contains("Command=", StringComparison.Ordinal);
                if (hasCommand == DirectSettingRegex().IsMatch(isChecked.Value))
                {
                    var line = text.AsSpan(0, match.Index).Count('\n') + 1;
                    offenders.Add($"{relative}:{line}");
                }
            }
        }

        Assert.True(total > 0, "No menu item showing a published setting was found; the scan is broken.");
        Assert.True(offenders.Count == 0, "Menu items that need exactly one writer (an Action or a direct crop binding):\n" +
                                          string.Join("\n", offenders));
    }

    [GeneratedRegex(@"^IsChecked=""\{CompiledBinding GlobalSettings\.(?:ShowCropWindow|ShowSizePreview|HideSizePreviewWhenWindowIsOpen|IsGalleryAnimationDisabled|IsCopyAnimationDisabled|IsFadeAnimationDisabled|IsMenuAnimationDisabled)\.Value,\s*Mode=TwoWay\}""$")]
    private static partial Regex DirectSettingRegex();

    private const string ExtraSettingsBinding = "GlobalSettings.Extra.";
    private const string StayCenteredBinding = "WindowSettings.IsStayingCentered.";
    private const string ZoomResizesWindowBinding = "WindowSettings.IsZoomResizingWindow.";
    private const string ScrollChangingImagesBinding = "GlobalSettings.IsScrollChangingImages.";
    private const string AvoidingZoomingOutBinding = "GlobalSettings.IsAvoidingZoomingOut.";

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

    private static string FindSourceRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PicView.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("PicView.slnx not found above " + AppContext.BaseDirectory);
    }

    [GeneratedRegex(@"<customControls:StyledMenuItem\b[^>]*>")]
    private static partial Regex StyledMenuItemRegex();

    [GeneratedRegex("IsChecked=\"\\{[^\"]*\\}\"")]
    private static partial Regex IsCheckedBindingRegex();
}
