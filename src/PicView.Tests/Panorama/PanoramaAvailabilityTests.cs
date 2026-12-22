using PicView.Avalonia.Input;
using PicView.Core.Availability;
using PicView.Core.ImageDecoding;
using PicView.Core.Keybindings;
using PicView.Core.ViewModels;

namespace PicView.Tests.Panorama;

public class PanoramaAvailabilityTests
{
    private static AvailabilityInputs Shown(bool isPanorama, ImageType type = ImageType.Bitmap) =>
        new()
        {
            FilePath = "a.jpg",
            HasImage = true,
            ImageType = type,
            ViewKind = TabViewKind.ImageViewer,
            IsPanorama = isPanorama
        };

    [Fact]
    public void CanPanorama_ShownPanorama_IsTrue()
    {
        Assert.True(ActionRules.Answer(ActionRule.CanPanorama, Shown(isPanorama: true)));
        Assert.Equal(ActionRule.CanPanorama, ActionRules.RuleOf(Actions.Panorama));
    }

    [Fact]
    public void CanPanorama_OrdinaryOrAnimatedImage_IsFalse()
    {
        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, Shown(isPanorama: false)));
        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, Shown(isPanorama: true, ImageType.AnimatedGif)));
    }

    [Fact]
    public void CanPanorama_PairCroppingOrGallery_IsFalse()
    {
        // A pair is Side-by-Side or a comparison, which both show two images at once
        var pair = Shown(isPanorama: true) with { IsShowingPair = true };
        var cropping = Shown(isPanorama: true) with { ViewKind = TabViewKind.Crop };
        var gallery = Shown(isPanorama: true) with { IsGalleryExpanded = true };

        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, pair));
        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, cropping));
        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, gallery));
    }

    [Fact]
    public void CanPanorama_ComparisonView_IsFalse()
    {
        // The comparison viewer, read on its own rather than through the pair it shows
        var comparing = Shown(isPanorama: true) with { ViewKind = TabViewKind.Comparison };

        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, comparing));
    }

    [Fact]
    public void Resolve_DialogOrCropOverPanorama_OutranksIt()
    {
        Assert.Equal(InputMode.Dialog, new InputModeState(IsDialogOpen: true, IsPanoramaActive: true).Resolve());
        Assert.Equal(InputMode.Crop, new InputModeState(IsCropping: true, IsPanoramaActive: true).Resolve());
    }
}
