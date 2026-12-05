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
    public void CanPanorama_ComparingCroppingOrGallery_IsFalse()
    {
        var comparing = Shown(isPanorama: true) with { IsShowingPair = true };
        var cropping = Shown(isPanorama: true) with { ViewKind = TabViewKind.Crop };
        var gallery = Shown(isPanorama: true) with { IsGalleryExpanded = true };

        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, comparing));
        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, cropping));
        Assert.False(ActionRules.Answer(ActionRule.CanPanorama, gallery));
    }

    [Fact]
    public void Resolve_PanoramaActive_IsBlockingPanorama()
    {
        var state = new InputModeState(IsPanoramaActive: true);

        Assert.Equal(InputMode.Panorama, state.Resolve());
        Assert.True(InputMode.Panorama.IsBlocking());

        // The Action that closes it and the Window Actions still run; the picture's own do not
        Assert.True(InputMode.Panorama.Allows(Actions.Panorama));
        Assert.True(InputMode.Panorama.Allows(Actions.SettingsWindow));
        Assert.False(InputMode.Panorama.Allows(Actions.ZoomIn));
        Assert.False(InputMode.Panorama.Allows(Actions.Next));
    }

    [Fact]
    public void Resolve_DialogOrCropOverPanorama_OutranksIt()
    {
        Assert.Equal(InputMode.Dialog, new InputModeState(IsDialogOpen: true, IsPanoramaActive: true).Resolve());
        Assert.Equal(InputMode.Crop, new InputModeState(IsCropping: true, IsPanoramaActive: true).Resolve());
    }
}
