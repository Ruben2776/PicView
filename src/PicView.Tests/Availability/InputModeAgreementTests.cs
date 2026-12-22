using PicView.Avalonia.Input;
using PicView.Core.Availability;
using PicView.Core.ImageDecoding;
using PicView.Core.Keybindings;
using PicView.Core.ViewModels;

namespace PicView.Tests.Availability;

public class InputModeAgreementTests
{
    private static AvailabilityInputs Shown(ImageType type = ImageType.Bitmap) =>
        new() { FilePath = "a.jpg", HasImage = true, ImageType = type, ViewKind = TabViewKind.ImageViewer };

    [Theory]
    [InlineData(InputMode.Gallery)]
    [InlineData(InputMode.MotionPhoto)]
    [InlineData(InputMode.AnimatedImage)]
    [InlineData(InputMode.Panorama)]
    public void DisallowedKeybind_IsUnavailable(InputMode mode)
    {
        var inputs = mode switch
        {
            InputMode.Gallery => Shown() with { IsGalleryExpanded = true },
            InputMode.MotionPhoto => Shown(ImageType.MotionPhoto),
            InputMode.Panorama => Shown() with { IsPanorama = true, IsPanoramaOpen = true },
            _ => Shown(ImageType.AnimatedGif)
        };

        string[] turns = ["RotateLeft", "RotateRight", "Rotate0", "Rotate90", "Rotate180", "Rotate270", "Flip"];
        string[] transforms = ["ZoomIn", "ZoomOut", "ResetZoom", "ResetZoomAndRotations", "ZoomTo50", "ZoomTo100", "ZoomTo150", "ZoomTo200", .. turns];
        string[] expected = mode switch
        {
            InputMode.Gallery => ["Crop", "Panorama", .. transforms],
            // The sphere zooms and resets its own view, so only turning, flipping and cropping are left out
            InputMode.Panorama => ["Crop", .. turns],
            _ => ["Crop", "Panorama"]
        };

        var disallowed = KeybindCategoryDefinition.ActionNames.Where(a => mode.Disallows(a)).ToArray();
        Assert.Equal(expected.Order(StringComparer.Ordinal), disallowed.Order(StringComparer.Ordinal));

        foreach (var action in disallowed)
        {
            var rule = ActionRules.RuleOf(action);
            Assert.True(rule != ActionRule.Always, $"{action} is disallowed in {mode} but has no rule");
            Assert.False(ActionRules.Answer(rule, inputs), $"{action} is disallowed in {mode} but its rule holds");
        }
    }
}
