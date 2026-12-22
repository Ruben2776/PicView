using PicView.Core.Keybindings;

namespace PicView.Avalonia.Input;

/// <summary>
/// The single mode a window is in, which decides what its Keybinds do.
/// Declared from lowest to highest rank: when several apply, the highest-ranked one wins.
/// </summary>
public enum InputMode
{
    Normal = 0,

    // An image is a motion photo or an animated image, never both
    AnimatedImage,
    MotionPhoto,

    // A 360 photo shown as a sphere takes the arrows, Space and Escape, and leaves the other keys to their Actions.
    // While the sphere opens it takes only Escape
    Panorama,

    // The expanded gallery covers the image, so it ranks above what the image is doing
    Gallery,
    Crop,
    Renaming,
    Dialog
}

/// <summary>
/// What is active in a window and its active tab, from which its <see cref="InputMode"/> follows.
/// </summary>
/// <param name="IsDialogOpen">A pop-up, the drop-down menu or the main menu is open.</param>
/// <param name="IsAnimatedImageActive">The active tab shows an animated image.</param>
/// <param name="IsGalleryExpanded">The active tab's gallery is shown expanded.</param>
public readonly record struct InputModeState(
    bool IsDialogOpen = false,
    bool IsRenaming = false,
    bool IsCropping = false,
    bool IsMotionPhotoActive = false,
    bool IsAnimatedImageActive = false,
    bool IsGalleryExpanded = false,
    bool IsPanoramaActive = false)
{
    /// <summary>
    /// Returns the highest-ranked Input Mode that applies.
    /// </summary>
    public InputMode Resolve()
    {
        if (IsDialogOpen)
        {
            return InputMode.Dialog;
        }

        if (IsRenaming)
        {
            return InputMode.Renaming;
        }

        if (IsCropping)
        {
            return InputMode.Crop;
        }

        if (IsGalleryExpanded)
        {
            return InputMode.Gallery;
        }

        if (IsPanoramaActive)
        {
            return InputMode.Panorama;
        }

        if (IsMotionPhotoActive)
        {
            return InputMode.MotionPhoto;
        }

        return IsAnimatedImageActive ? InputMode.AnimatedImage : InputMode.Normal;
    }
}

public static class InputModeExtensions
{
    extension(InputMode mode)
    {
        /// <summary>
        /// Whether only the Actions <paramref name="mode"/> handles or allows may run, with every other Keybind
        /// doing nothing.
        /// </summary>
        public bool IsBlocking() =>
            mode is InputMode.Dialog or InputMode.Renaming or InputMode.Crop;

        /// <summary>
        /// Whether the blocking <paramref name="mode"/> lets the ordinary <paramref name="action"/> run there.
        /// The crop view zooms (ADR-0027) and turns with its tab, so Crop handles the zoom Actions and the turn and
        /// flip Actions. A window works outside the main view, so Crop and Dialog let Window Actions run (ADR-0029).
        /// Renaming allows none.
        /// </summary>
        public bool Allows(string action) =>
            mode switch
            {
                InputMode.Crop => action is Actions.ZoomIn or Actions.ZoomOut or Actions.ResetZoom
                                      or Actions.ZoomTo50 or Actions.ZoomTo100 or Actions.ZoomTo150
                                      or Actions.ZoomTo200
                                      or Actions.RotateLeft or Actions.RotateRight or Actions.Rotate0
                                      or Actions.Rotate90 or Actions.Rotate180 or Actions.Rotate270 or Actions.Flip ||
                                  KeybindCategoryDefinition.IsWindowAction(action),
                InputMode.Dialog => KeybindCategoryDefinition.IsWindowAction(action),
                _ => false
            };

        /// <summary>
        /// Whether <paramref name="mode"/> is a non-blocking mode other than Normal, which disallows Actions
        /// that need a still image.
        /// </summary>
        public bool DisallowsStillImageActions() =>
            mode is InputMode.Gallery or InputMode.MotionPhoto or InputMode.AnimatedImage;

        /// <summary>
        /// Whether the non-blocking <paramref name="mode"/> disallows the ordinary <paramref name="action"/>: an
        /// Action that needs a still image outside Normal; in the expanded gallery that covers the image, the
        /// zoom, turn and flip Actions; and on the sphere, the turn, flip and crop Actions. The sphere zooms and
        /// resets its own view, and the Panorama Action closes it, so it is not among the modes that disallow
        /// Actions that need a still image.
        /// </summary>
        public bool Disallows(string action) =>
            (mode.DisallowsStillImageActions() && KeybindCategoryDefinition.NeedsStillImage(action)) ||
            (mode is InputMode.Gallery && KeybindCategoryDefinition.TransformsImage(action)) ||
            (mode is InputMode.Panorama && KeybindCategoryDefinition.TurnsOrCropsImage(action));
    }
}
