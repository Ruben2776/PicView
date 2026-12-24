using PicView.Core.Availability;
using PicView.Core.Config;
using PicView.Core.ImageDecoding;
using PicView.Core.Keybindings;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Tests.Config;

/// <summary>
/// The one table that says what each toolbar button is.
/// </summary>
[Collection("Sequential")]
public class ToolbarButtonCatalogTests
{
    // The ids layouts are saved by. Never remove or rename one; a new button need not be added here
    private static readonly string[] SavedIds =
    [
        "Open", "ZoomOut", "ZoomIn", "ResetZoom", "OneToOne", "Zoom", "SmallPrevious", "Previous", "Next", "SmallNext",
        "Previous10", "Next10", "Previous100", "Next100", "First", "Last", "PreviousArchive", "NextArchive",
        "RotateLeft", "RotateRight", "Flip", "Settings", "TopMost", "AutoFit", "Looping", "Scroll", "SideBySide",
        "GoogleMaps", "BingMaps", "Print", "Gallery", "ImageInfo", "Resize", "Batch", "Crop", "Panorama", "Compare",
        "Effects", "CopyFile", "CopyImage", "DuplicateFile", "ShowInFolder", "Save", "SaveAs", "SaveAsPdf",
        "Recycle", "DeletePermanently", "Divider"
    ];

    public ToolbarButtonCatalogTests()
    {
        SetDefaults();
        TranslationManager.LoadLanguage("en");
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
    }

    [Fact]
    public void EverySavedId_IsStillInTheCatalog() =>
        Assert.All(SavedIds, id => Assert.NotNull(ToolbarButtonCatalog.Find(id)));

    [Fact]
    public void Ids_AreUnique_AndHoldTheDefaultLayout()
    {
        Assert.Equal(ToolbarButtonIds.All.Length, ToolbarButtonIds.All.Distinct(StringComparer.Ordinal).Count());
        Assert.All(ToolbarButtonIds.Default, id => Assert.Contains(id, ToolbarButtonIds.All, StringComparer.Ordinal));
    }

    [Fact]
    public void EveryOrdinaryEntry_RunsAnActionThatExists() =>
        Assert.All(ToolbarButtonCatalog.Entries.Where(entry => !entry.HasOwnControl),
            entry => Assert.Contains(entry.Action!, KeybindCategoryDefinition.ActionNames.AsEnumerable(), StringComparer.Ordinal));

    [Fact]
    public void Actions_AreRunByOneEntry_ExceptTheTwoSizesOfPreviousAndNext()
    {
        var shared = ToolbarButtonCatalog.Entries
            .Where(entry => entry.Action is not null)
            .GroupBy(entry => entry.Action!, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => string.Join(' ', group.Select(entry => entry.Id).Order(StringComparer.Ordinal)))
            .Order(StringComparer.Ordinal);

        Assert.Equal(["Next SmallNext", "Previous SmallPrevious"], shared);
    }

    [Fact]
    public void EveryEntry_HasItsTexts()
    {
        var t = TranslationManager.Translation;
        Assert.All(ToolbarButtonCatalog.Entries, entry =>
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Label(t)), entry.Id);
            if (entry.ToolTip is { } toolTip)
            {
                Assert.False(string.IsNullOrWhiteSpace(toolTip(t)), entry.Id);
            }

            if (entry.PickerToolTip is { } pickerToolTip)
            {
                Assert.False(string.IsNullOrWhiteSpace(pickerToolTip(t)), entry.Id);
            }
        });
    }

    [Fact]
    public void Find_UnknownId_IsNull() => Assert.Null(ToolbarButtonCatalog.Find("Removed"));

    [Fact]
    public void IsEnabled_Arrows_AreAlsoEnabledUnderTheExpandedGallery()
    {
        using var vm = new MainWindowViewModel(null!, null!, null!, null!);
        var tab = vm.WindowTabs.ActiveTab.Value;
        tab.Display(new ImageModel
            { FileInfo = new FileInfo("a.jpg"), Image = new object(), ImageType = ImageType.Bitmap });
        var arrows = ToolbarButtonCatalog.Entries
            .Where(entry => entry.Action is { } action && ActionRules.RuleOf(action)
                is ActionRule.CanNavigateForwards or ActionRule.CanNavigateBackwards)
            .ToArray();
        Assert.NotEmpty(arrows);
        var crop = ToolbarButtonCatalog.Find("Crop")!;
        Assert.True(crop.IsEnabled(vm));

        foreach (var arrow in arrows)
        {
            var answers = new List<bool>();
            using var watch = arrow.WatchEnabled(vm).Subscribe(answers.Add);
            Assert.False(arrow.IsEnabled(vm));

            tab.Gallery.IsGalleryExpanded.Value = true;

            Assert.True(arrow.IsEnabled(vm));
            Assert.Equal([false, true], answers);
            Assert.False(crop.IsEnabled(vm));
            tab.Gallery.IsGalleryExpanded.Value = false;
        }
    }

    [Fact]
    public void IsEnabled_NextUnderTheExpandedGalleryOfADisposedTab_IsFalse()
    {
        using var vm = new MainWindowViewModel(null!, null!, null!, null!);
        var tab = vm.WindowTabs.ActiveTab.Value;
        var next = ToolbarButtonCatalog.Find("Next")!;
        tab.Gallery.IsGalleryExpanded.Value = true;
        Assert.True(next.IsEnabled(vm));

        tab.Dispose();

        Assert.False(next.IsEnabled(vm));
    }

    [Fact]
    public void IsEnabled_OwnControl_IsAlwaysTrue()
    {
        using var vm = new MainWindowViewModel(null!, null!, null!, null!);
        var zoom = ToolbarButtonCatalog.Find("Zoom")!;
        var answers = new List<bool>();

        using var watch = zoom.WatchEnabled(vm).Subscribe(answers.Add);

        Assert.True(zoom.IsEnabled(vm));
        Assert.Equal([true], answers);
    }

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }
}
