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
    public void DisallowedKeybind_IsUnavailable(InputMode mode)
    {
        var inputs = mode switch
        {
            InputMode.Gallery => Shown() with { IsGalleryExpanded = true },
            InputMode.MotionPhoto => Shown(ImageType.MotionPhoto),
            _ => Shown(ImageType.AnimatedGif)
        };

        var transforms = new[]
        {
            "ZoomIn", "ZoomOut", "ResetZoom", "ResetZoomAndRotations", "RotateLeft", "RotateRight", "Rotate0",
            "Rotate90", "Rotate180", "Rotate270", "Flip", "ZoomTo50", "ZoomTo100", "ZoomTo150", "ZoomTo200"
        };
        string[] expected = mode == InputMode.Gallery
            ? ["Crop", "Panorama", .. transforms]
            : ["Crop", "Panorama"];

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
