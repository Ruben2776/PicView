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

        foreach (var action in KeybindCategoryDefinition.ActionNames)
        {
            if (!mode.Disallows(action))
            {
                continue;
            }

            var rule = ActionRules.RuleOf(action);
            Assert.True(rule != ActionRule.Always, $"{action} is disallowed in {mode} but has no rule");
            Assert.False(ActionRules.Answer(rule, inputs), $"{action} is disallowed in {mode} but its rule holds");
        }
    }
}
