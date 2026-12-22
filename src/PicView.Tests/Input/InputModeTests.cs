using PicView.Avalonia.Input;

namespace PicView.Tests.Input;

public class InputModeTests
{
    [Fact]
    public void Resolve_NothingActive_IsNormal()
    {
        Assert.Equal(InputMode.Normal, new InputModeState().Resolve());
    }

    [Theory]
    [InlineData(true, false, false, false, InputMode.Dialog)]
    [InlineData(false, true, false, false, InputMode.Renaming)]
    [InlineData(false, false, true, false, InputMode.Crop)]
    [InlineData(false, false, false, true, InputMode.MotionPhoto)]
    public void Resolve_OneActive_IsThatMode(
        bool isDialogOpen, bool isRenaming, bool isCropping, bool isMotionPhotoActive,
        InputMode expected)
    {
        var state = new InputModeState(isDialogOpen, isRenaming, isCropping, isMotionPhotoActive);

        Assert.Equal(expected, state.Resolve());
    }

    [Theory]
    // A dialog opened while cropping takes over, so Esc closes the dialog, not the crop
    [InlineData(true, false, true, false, InputMode.Dialog)]
    [InlineData(true, true, true, true, InputMode.Dialog)]
    [InlineData(false, true, true, false, InputMode.Renaming)]
    [InlineData(false, false, true, true, InputMode.Crop)]
    public void Resolve_SeveralActive_HighestRankedWins(
        bool isDialogOpen, bool isRenaming, bool isCropping, bool isMotionPhotoActive,
        InputMode expected)
    {
        var state = new InputModeState(isDialogOpen, isRenaming, isCropping, isMotionPhotoActive);

        Assert.Equal(expected, state.Resolve());
    }

    [Theory]
    [InlineData(InputMode.Dialog, true)]
    [InlineData(InputMode.Renaming, true)]
    [InlineData(InputMode.Crop, true)]
    [InlineData(InputMode.MotionPhoto, false)]
    [InlineData(InputMode.Normal, false)]
    public void IsBlocking_OnlyDialogRenamingAndCrop(InputMode mode, bool expected)
    {
        Assert.Equal(expected, mode.IsBlocking());
    }

    [Theory]
    [InlineData(InputMode.Crop, "ZoomIn", true)]
    [InlineData(InputMode.Crop, "ZoomOut", true)]
    [InlineData(InputMode.Crop, "ResetZoom", true)]
    [InlineData(InputMode.Crop, "ZoomTo100", true)]
    [InlineData(InputMode.Dialog, "ZoomTo100", false)]
    [InlineData(InputMode.Crop, "RotateLeft", true)]
    [InlineData(InputMode.Crop, "RotateRight", true)]
    [InlineData(InputMode.Crop, "Rotate0", true)]
    [InlineData(InputMode.Crop, "Rotate90", true)]
    [InlineData(InputMode.Crop, "Rotate180", true)]
    [InlineData(InputMode.Crop, "Rotate270", true)]
    [InlineData(InputMode.Crop, "Flip", true)]
    [InlineData(InputMode.Dialog, "RotateRight", false)]
    [InlineData(InputMode.Crop, "ResetZoomAndRotations", false)]
    [InlineData(InputMode.Crop, "Next", false)]
    [InlineData(InputMode.Dialog, "ZoomIn", false)]
    [InlineData(InputMode.Renaming, "ResetZoom", false)]
    [InlineData(InputMode.Normal, "ZoomIn", false)]
    [InlineData(InputMode.Crop, "SettingsWindow", true)]
    [InlineData(InputMode.Crop, "EffectsWindow", true)]
    [InlineData(InputMode.Crop, "FileAssociationsWindow", true)]
    [InlineData(InputMode.Dialog, "SettingsWindow", true)]
    [InlineData(InputMode.Dialog, "AboutWindow", true)]
    [InlineData(InputMode.Dialog, "Next", false)]
    [InlineData(InputMode.Renaming, "SettingsWindow", false)]
    [InlineData(InputMode.Crop, "Print", false)]
    [InlineData(InputMode.Normal, "SettingsWindow", false)]
    public void Allows_CropZoomsAndTurnsAndWindowsOpenInCropAndDialog(InputMode mode, string action, bool expected)
    {
        Assert.Equal(expected, mode.Allows(action));
    }

    [Fact]
    public void AnimatedImage_IsNonBlockingAndDisallowsStillImageActions()
    {
        Assert.False(InputMode.AnimatedImage.IsBlocking());
        Assert.True(InputMode.AnimatedImage.DisallowsStillImageActions());
    }

    [Fact]
    public void Resolve_GalleryExpanded_IsGallery()
    {
        Assert.Equal(InputMode.Gallery, new InputModeState(IsGalleryExpanded: true).Resolve());
    }

    [Theory]
    // The expanded gallery covers the image, so it ranks above what the image is doing
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void Resolve_GalleryRanksAboveNonBlockingModes(
        bool isMotionPhotoActive, bool isAnimatedImageActive)
    {
        var state = new InputModeState(IsMotionPhotoActive: isMotionPhotoActive,
            IsAnimatedImageActive: isAnimatedImageActive,
            IsGalleryExpanded: true);

        Assert.Equal(InputMode.Gallery, state.Resolve());
    }

    [Theory]
    [InlineData(true, false, false, InputMode.Dialog)]
    [InlineData(false, true, false, InputMode.Renaming)]
    [InlineData(false, false, true, InputMode.Crop)]
    public void Resolve_BlockingModeAndGallery_IsTheBlockingMode(
        bool isDialogOpen, bool isRenaming, bool isCropping, InputMode expected)
    {
        var state = new InputModeState(isDialogOpen, isRenaming, isCropping, IsGalleryExpanded: true);

        Assert.Equal(expected, state.Resolve());
    }

    [Fact]
    public void Resolve_CropAndGallery_IsCrop()
    {
        Assert.Equal(InputMode.Crop, new InputModeState(IsCropping: true, IsGalleryExpanded: true).Resolve());
    }

    [Fact]
    public void Gallery_IsNonBlockingAndDisallowsStillImageActions()
    {
        Assert.False(InputMode.Gallery.IsBlocking());
        Assert.True(InputMode.Gallery.DisallowsStillImageActions());
    }

    [Fact]
    public void IsBlocking_Panorama_IsFalse()
    {
        // The keys the sphere leaves fall through to their ordinary Actions, and P still closes it
        Assert.False(InputMode.Panorama.IsBlocking());
        Assert.False(InputMode.Panorama.DisallowsStillImageActions());
    }

    [Fact]
    public void Enum_PanoramaRanksBelowGallery()
    {
        Assert.True(InputMode.Panorama < InputMode.Gallery);
    }

    [Fact]
    public void Resolve_GalleryExpandedOverPanorama_IsGallery()
    {
        var state = new InputModeState(IsGalleryExpanded: true, IsPanoramaActive: true);

        Assert.Equal(InputMode.Gallery, state.Resolve());
    }

    [Fact]
    public void Resolve_PanoramaOverMotionPhoto_IsPanorama()
    {
        var state = new InputModeState(IsMotionPhotoActive: true, IsPanoramaActive: true);

        Assert.Equal(InputMode.Panorama, state.Resolve());
    }
}
