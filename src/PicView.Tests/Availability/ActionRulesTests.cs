using PicView.Core.Availability;
using PicView.Core.ImageDecoding;
using PicView.Core.Keybindings;
using PicView.Core.ViewModels;

namespace PicView.Tests.Availability;

public class ActionRulesTests
{
    private static AvailabilityInputs Shown(string? file = "a.jpg", ImageType? type = ImageType.Bitmap) =>
        new() { FilePath = file, HasImage = true, ImageType = type, ViewKind = TabViewKind.ImageViewer };

    // The empty input; `default with { ... }` does not compile, so tests start from this field instead.
    private static readonly AvailabilityInputs Nothing = default;

    private static bool Answer(ActionRule rule, in AvailabilityInputs inputs) => ActionRules.Answer(rule, inputs);

    [Fact]
    public void HasFile_FollowsTheFilePath()
    {
        Assert.False(Answer(ActionRule.HasFile, Nothing));
        Assert.True(Answer(ActionRule.HasFile, Shown()));
    }

    [Fact]
    public void HasImage_PastedSvg_IsOff()
    {
        Assert.True(Answer(ActionRule.HasImage, Shown()));
        Assert.False(Answer(ActionRule.HasImage, Nothing));
        Assert.True(Answer(ActionRule.HasImage, Shown() with { IsSvgDrawing = true }));
        Assert.False(Answer(ActionRule.HasImage,
            Shown(file: null) with { IsSvgDrawing = true, HasSvgPath = true }));
    }

    [Fact]
    public void CanSave_SvgThatStatesNoSize_IsOffButStillSavesAs()
    {
        var sized = Shown("a.svg", ImageType.Svg);
        var unsized = sized with { IsSvgWithoutSize = true };

        Assert.True(Answer(ActionRule.CanSave, Shown()));
        Assert.True(Answer(ActionRule.CanSave, sized));
        Assert.False(Answer(ActionRule.CanSave, unsized));
        Assert.True(Answer(ActionRule.HasImage, unsized));
        Assert.False(Answer(ActionRule.CanSave, Nothing));
    }

    [Fact]
    public void CanCopyImage_SvgNeedsItsTextOnDisk()
    {
        Assert.True(Answer(ActionRule.CanCopyImage, Shown()));
        Assert.True(Answer(ActionRule.CanCopyImage, Shown() with { IsSvgDrawing = true, HasSvgPath = true }));
        Assert.True(Answer(ActionRule.CanCopyImage,
            Shown(file: null) with { IsSvgDrawing = true, HasSvgPath = true }));
        Assert.False(Answer(ActionRule.CanCopyImage, Shown(file: null) with { IsSvgDrawing = true }));
    }

    [Fact]
    public void CanPrint_IsCopyImageOutsideSideBySide()
    {
        var cases = new[]
        {
            Shown(),
            Shown() with { IsSvgDrawing = true, HasSvgPath = true },
            Shown(file: null) with { IsSvgDrawing = true, HasSvgPath = true },
            Shown(file: null) with { IsSvgDrawing = true }
        };

        foreach (var inputs in cases)
        {
            Assert.Equal(Answer(ActionRule.CanCopyImage, inputs), Answer(ActionRule.CanPrint, inputs));
            Assert.False(Answer(ActionRule.CanPrint, inputs with { IsSideBySide = true }));
        }

        Assert.True(Answer(ActionRule.CanPrint, Shown() with { IsShowingPair = true }));
    }

    [Fact]
    public void CanResize_OffOnlyInSideBySide()
    {
        Assert.True(Answer(ActionRule.CanResize, Shown()));
        Assert.True(Answer(ActionRule.CanResize, Nothing));
        Assert.False(Answer(ActionRule.CanResize, Shown() with { IsSideBySide = true }));
        // The last file is shown alone, and Side-by-Side is still on
        Assert.False(Answer(ActionRule.CanResize, Shown() with { IsSideBySide = true, IsShowingPair = false }));
    }

    [Theory]
    [InlineData(ImageType.Invalid, false)]
    [InlineData(ImageType.AnimatedGif, false)]
    [InlineData(ImageType.AnimatedWebp, false)]
    [InlineData(ImageType.AnimatedAvif, false)]
    [InlineData(ImageType.AnimatedPng, false)]
    [InlineData(ImageType.Bitmap, true)]
    [InlineData(ImageType.Svg, false)]
    [InlineData(ImageType.MotionPhoto, false)]
    public void CanCrop_OnlyAStillBitmap(ImageType type, bool expected)
    {
        Assert.Equal(expected, Answer(ActionRule.CanCrop, Shown(type: type)));
    }

    [Fact]
    public void CanCrop_Bitmap_TurnedOffByPairCropRenamingOrGallery()
    {
        Assert.True(Answer(ActionRule.CanCrop, Shown()));
        Assert.False(Answer(ActionRule.CanCrop, Shown() with { IsShowingPair = true }));
        Assert.False(Answer(ActionRule.CanCrop, Shown() with { ViewKind = TabViewKind.Crop }));
        Assert.False(Answer(ActionRule.CanCrop, Shown() with { IsRenaming = true }));
        Assert.False(Answer(ActionRule.CanCrop, Shown() with { IsGalleryExpanded = true }));
    }

    [Theory]
    [InlineData("a.jpg", true)]
    [InlineData("a.JPEG", true)]
    [InlineData("a.png", true)]
    [InlineData("a.Gif", true)]
    [InlineData("a.webp", false)]
    [InlineData("a.svg", false)]
    [InlineData("noext", false)]
    [InlineData(null, false)]
    public void CanOptimize_ByExtension(string? file, bool expected)
    {
        Assert.Equal(expected, Answer(ActionRule.CanOptimize, Shown(file: file)));
    }

    [Fact]
    public void CanZoom_NeedsAnImageAndOffWhileScrollingOrUnderTheGallery()
    {
        Assert.False(Answer(ActionRule.CanZoom, Nothing));
        Assert.True(Answer(ActionRule.CanZoom, Shown()));
        Assert.False(Answer(ActionRule.CanZoom, Shown() with { IsScrollingEnabled = true }));
        Assert.False(Answer(ActionRule.CanZoom, Shown() with { IsGalleryExpanded = true }));
    }

    [Fact]
    public void CanTransform_NeedsAnImageOutsideTheGallery()
    {
        Assert.True(Answer(ActionRule.CanTransform, Shown()));
        Assert.False(Answer(ActionRule.CanTransform, Nothing));
        Assert.False(Answer(ActionRule.CanTransform, Shown() with { IsGalleryExpanded = true }));
    }

    [Fact]
    public void CanTransform_PanoramaOpen_IsFalse() =>
        Assert.False(Answer(ActionRule.CanTransform, Shown() with { IsPanoramaOpen = true }));

    [Fact]
    public void CanCrop_PanoramaOpen_IsFalse() =>
        Assert.False(Answer(ActionRule.CanCrop, Shown() with { IsPanoramaOpen = true }));

    [Fact]
    public void CanResetZoom_PanoramaOpen_IsTrue() =>
        Assert.True(Answer(ActionRule.CanResetZoom, Shown() with { IsPanoramaOpen = true }));

    [Fact]
    public void CanResetZoom_GalleryExpanded_IsFalse() =>
        Assert.False(Answer(ActionRule.CanResetZoom, Shown() with { IsGalleryExpanded = true }));

    [Fact]
    public void CanZoom_ScrollingEnabledPanoramaOpen_IsTrue() =>
        Assert.True(Answer(ActionRule.CanZoom, Shown() with { IsScrollingEnabled = true, IsPanoramaOpen = true }));

    [Fact]
    public void CanZoom_ScrollingEnabledPanoramaClosed_IsFalse() =>
        Assert.False(Answer(ActionRule.CanZoom, Shown() with { IsScrollingEnabled = true }));

    [Fact]
    public void CanZoom_GalleryExpandedPanoramaOpen_IsFalse() =>
        Assert.False(Answer(ActionRule.CanZoom, Shown() with { IsGalleryExpanded = true, IsPanoramaOpen = true }));

    [Fact]
    public void CanSort_OffWhileFollowingTheSystemSorting()
    {
        Assert.True(Answer(ActionRule.CanSort, Nothing));
        Assert.False(Answer(ActionRule.CanSort, Nothing with { IsFollowingSystemSorting = true }));
    }

    [Theory]
    [InlineData(TabViewKind.StartUpMenu, false)]
    [InlineData(TabViewKind.ImageViewer, true)]
    [InlineData(TabViewKind.Crop, false)]
    [InlineData(TabViewKind.Comparison, true)]
    public void ShowsCloseImage_ImageViewerOrComparison(TabViewKind kind, bool expected)
    {
        Assert.Equal(expected, Answer(ActionRule.ShowsCloseImage, Nothing with { ViewKind = kind }));
    }

    [Theory]
    [InlineData(Actions.CopyFile, ActionRule.HasFile)]
    [InlineData(Actions.CopyFilePath, ActionRule.HasFile)]
    [InlineData(Actions.CopyBase64, ActionRule.HasFile)]
    [InlineData(Actions.OpenWith, ActionRule.HasFile)]
    [InlineData(Actions.OpenInExplorer, ActionRule.HasFile)]
    [InlineData(Actions.OpenInGoogleMaps, ActionRule.HasFile)]
    [InlineData(Actions.OpenInBingMaps, ActionRule.HasFile)]
    [InlineData(Actions.DeleteFile, ActionRule.HasFile)]
    [InlineData(Actions.DuplicateFile, ActionRule.HasFile)]
    [InlineData(Actions.Rename, ActionRule.HasFile)]
    [InlineData(Actions.Reload, ActionRule.HasFile)]
    [InlineData(Actions.ShowFileProperties, ActionRule.HasFile)]
    [InlineData(Actions.Search, ActionRule.HasFile)]
    [InlineData(Actions.NextFolder, ActionRule.HasFile)]
    [InlineData(Actions.PrevFolder, ActionRule.HasFile)]
    [InlineData(Actions.NextArchive, ActionRule.HasFile)]
    [InlineData(Actions.PrevArchive, ActionRule.HasFile)]
    [InlineData(Actions.Save, ActionRule.CanSave)]
    [InlineData(Actions.SaveAs, ActionRule.HasImage)]
    [InlineData(Actions.SetAsWallpaper, ActionRule.HasImage)]
    [InlineData(Actions.SetAsWallpaperTiled, ActionRule.HasImage)]
    [InlineData(Actions.SetAsWallpaperCentered, ActionRule.HasImage)]
    [InlineData(Actions.SetAsWallpaperStretched, ActionRule.HasImage)]
    [InlineData(Actions.SetAsWallpaperFitted, ActionRule.HasImage)]
    [InlineData(Actions.SetAsWallpaperFilled, ActionRule.HasImage)]
    [InlineData(Actions.SetAsLockScreen, ActionRule.HasImage)]
    [InlineData(Actions.SetAsLockscreenCentered, ActionRule.HasImage)]
    [InlineData(Actions.CopyImage, ActionRule.CanCopyImage)]
    [InlineData(Actions.SortFilesByName, ActionRule.CanSort)]
    [InlineData(Actions.SortFilesBySize, ActionRule.CanSort)]
    [InlineData(Actions.SortFilesByExtension, ActionRule.CanSort)]
    [InlineData(Actions.SortFilesByCreationTime, ActionRule.CanSort)]
    [InlineData(Actions.SortFilesByLastAccessTime, ActionRule.CanSort)]
    [InlineData(Actions.SortFilesByLastWriteTime, ActionRule.CanSort)]
    [InlineData(Actions.SortFilesByDate, ActionRule.CanSort)]
    [InlineData(Actions.SortFilesRandomly, ActionRule.CanSort)]
    [InlineData(Actions.SortFilesAscending, ActionRule.CanSort)]
    [InlineData(Actions.SortFilesDescending, ActionRule.CanSort)]
    [InlineData(Actions.ZoomIn, ActionRule.CanZoom)]
    [InlineData(Actions.ZoomOut, ActionRule.CanZoom)]
    [InlineData(Actions.ZoomTo50, ActionRule.CanZoom)]
    [InlineData(Actions.ZoomTo100, ActionRule.CanZoom)]
    [InlineData(Actions.ZoomTo150, ActionRule.CanZoom)]
    [InlineData(Actions.ZoomTo200, ActionRule.CanZoom)]
    [InlineData(Actions.ResetZoom, ActionRule.CanResetZoom)]
    [InlineData(Actions.ResetZoomAndRotations, ActionRule.CanResetZoom)]
    [InlineData(Actions.RotateLeft, ActionRule.CanTransform)]
    [InlineData(Actions.RotateRight, ActionRule.CanTransform)]
    [InlineData(Actions.Rotate0, ActionRule.CanTransform)]
    [InlineData(Actions.Rotate90, ActionRule.CanTransform)]
    [InlineData(Actions.Rotate180, ActionRule.CanTransform)]
    [InlineData(Actions.Rotate270, ActionRule.CanTransform)]
    [InlineData(Actions.Flip, ActionRule.CanTransform)]
    [InlineData(Actions.Crop, ActionRule.CanCrop)]
    [InlineData(Actions.Print, ActionRule.CanPrint)]
    [InlineData(Actions.SaveAsPDF, ActionRule.CanPrint)]
    [InlineData(Actions.ResizeWindow, ActionRule.CanResize)]
    [InlineData(Actions.ResizeImage, ActionRule.CanResize)]
    [InlineData(Actions.OptimizeImage, ActionRule.CanOptimize)]
    [InlineData(Actions.CloseImage, ActionRule.ShowsCloseImage)]
    [InlineData(Actions.Next, ActionRule.CanNavigateForwards)]
    [InlineData(Actions.Last, ActionRule.CanNavigateForwards)]
    [InlineData(Actions.Next10, ActionRule.CanNavigateForwards)]
    [InlineData(Actions.Next100, ActionRule.CanNavigateForwards)]
    [InlineData(Actions.Prev, ActionRule.CanNavigateBackwards)]
    [InlineData(Actions.First, ActionRule.CanNavigateBackwards)]
    [InlineData(Actions.Prev10, ActionRule.CanNavigateBackwards)]
    [InlineData(Actions.Prev100, ActionRule.CanNavigateBackwards)]
    public void RuleOf_RuledAction_NamesItsRule(string action, ActionRule expected)
    {
        Assert.Equal(expected, ActionRules.RuleOf(action));
    }

    [Theory]
    [InlineData(Actions.Paste)]
    [InlineData(Actions.NewTab)]
    [InlineData(Actions.SettingsWindow)]
    [InlineData(Actions.DeleteFilePermanently)]
    public void RuleOf_UnruledAction_IsAlways(string action)
    {
        Assert.Equal(ActionRule.Always, ActionRules.RuleOf(action));
    }

    /// <summary>
    /// A window always opens, and its view follows what its Main Window shows, so no Window Action is ruled but
    /// Resize, which is off in Side-by-Side.
    /// </summary>
    [Fact]
    public void RuleOf_EveryWindowActionButResize_IsAlways()
    {
        var windowActions = typeof(Actions).GetFields()
            .Where(field => field is { IsLiteral: true, FieldType.Name: nameof(String) })
            .Select(field => (string)field.GetRawConstantValue()!)
            .Where(KeybindCategoryDefinition.IsWindowAction)
            .Where(action => action != Actions.ResizeWindow)
            .ToList();

        Assert.Contains(Actions.ConvertWindow, windowActions);
        Assert.All(windowActions, action => Assert.Equal(ActionRule.Always, ActionRules.RuleOf(action)));
    }

    [Fact]
    public void Answer_Always_IsTrue()
    {
        Assert.True(Answer(ActionRule.Always, Nothing));
    }

    [Theory]
    [InlineData(ActionRule.CanNavigateForwards)]
    [InlineData(ActionRule.CanNavigateBackwards)]
    public void Answer_NavigationRule_Throws(ActionRule rule)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ActionRules.Answer(rule, Nothing));
    }
}
