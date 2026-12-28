using System.Text.Json.Serialization;
using PicView.Core.Gallery;

// ReSharper disable All

namespace PicView.Core.Config;

public class AppSettings
{
    /// <summary>
    /// The version of the configurable settings, not the application itself.
    /// </summary>
    public double Version { get; set; } = SettingsConfiguration.CurrentSettingsVersion;
    public WindowProperties? WindowProperties { get; set; }
    public UIProperties? UIProperties { get; set; }
    public Theme? Theme { get; set; }
    public Gallery? Gallery { get; set; }
    public ImageScaling? ImageScaling { get; set; }
    public Sorting? Sorting { get; set; }
    public Zoom? Zoom { get; set; }
    public StartUp? StartUp { get; set; }
    public Navigation? Navigation { get; set; }
    public AnimationSettings? Animation { get; set; }
}

/// <summary>
/// Which of PicView's animations are turned off. Every animation is on by default.
/// </summary>
public class AnimationSettings
{
    /// <summary>Whether the gallery opens, closes and changes mode at once, without its tween.</summary>
    public bool DisableGalleryAnimation { get; set; } = false;

    /// <summary>Whether copying skips the dark flash over the image.</summary>
    public bool DisableCopyAnimation { get; set; } = false;

    /// <summary>Whether the hover bar, click arrows, gallery icon and alt buttons show and hide at once, without fading.</summary>
    public bool DisableFadeAnimation { get; set; } = false;

    /// <summary>Whether pop-up dialogs, the drop-down menu and tooltips show and hide at once, without animating.</summary>
    public bool DisableMenuAnimation { get; set; } = false;
}

public class WindowProperties
{
    /// <summary>
    /// Gets or sets the vertical position of the window relative to the top edge of the screen.
    /// </summary>
    /// <remarks>
    /// This property determines the Y-coordinate of the window's top boundary in screen pixels.
    /// Adjusting this value changes the vertical placement of the window on the screen.
    /// </remarks>
    public double Top { get; set; } = 0;

    /// <summary>
    /// Gets or sets the horizontal position of the window relative to the left edge of the screen.
    /// </summary>
    /// <remarks>
    /// This property represents the X-coordinate of the window's left boundary in screen pixels.
    /// Modifying this value adjusts the horizontal placement of the window on the screen.
    /// </remarks>
    public double Left { get; set; } = 0;

    /// <summary>
    /// Gets or sets the width of the window in pixels.
    /// </summary>
    public double Width { get; set; } = 750;

    /// <summary>
    /// Gets or sets the height of the window in pixels.
    /// </summary>
    public double Height { get; set; } = 1024;

    /// <summary>
    /// Determines whether the application window should automatically adjust
    /// its size to fit the displayed content.
    /// </summary>
    /// <remarks>
    /// When set to <c>true</c>, the window automatically resizes to fit the content, disabling manual resizing.
    /// When set to <c>false</c> the image will be centered in the container, and manual resizing and window behavior is enabled
    /// </remarks>
    public bool AutoFit { get; set; } = false;

    /// <summary>
    /// Determines whether the window should be displayed as the top-most window.
    /// </summary>
    /// <remarks>
    /// When this property is set to true, the window stays above all other non-topmost windows, even when it is not active.
    /// Setting it to false removes the top-most behavior, allowing other windows to overlay it.
    /// </remarks>
    public bool TopMost { get; set; } = false;

    /// <summary>
    /// Determines whether the window is in a maximized state.
    /// </summary>
    /// <remarks>
    /// This property determines if the window occupies the entire working area of the screen,
    /// excluding system-reserved spaces like the taskbar or dock. When set to true, the window
    /// adapts its dimensions to match the available screen area within these constraints.
    /// </remarks>
    public bool Maximized { get; set; } = false;

    /// <summary>
    /// Determines whether the window is displayed in fullscreen mode.
    /// </summary>
    /// <remarks>
    /// When this property is set to true, the application window occupies the entire screen
    /// and does not display window decorations such as the title bar or borders.
    /// </remarks>
    public bool Fullscreen { get; set; } = false;

    /// <summary>
    /// Determines whether pressing Escape in a fullscreen window leaves fullscreen instead of closing the window.
    /// </summary>
    public bool EscLeavesFullscreen { get; set; } = true;

    /// <summary>
    /// The window system PicView starts with on Linux. Read once, before the first window.
    /// </summary>
    public LinuxWindowSystem WindowSystem { get; set; } = LinuxWindowSystem.Automatic;

    /// <summary>
    /// Determines whether the window remains centered on the screen.
    /// </summary>
    /// <remarks>
    /// When this property is set to true, the window will automatically adjust its position
    /// to stay centered on the screen when navigating. Only applies when <see cref="AutoFit"/> is <c>true</c>.
    /// </remarks>
    public bool KeepCentered { get; set; } = false;

    /// <summary>
    /// Whether zooming resizes the window, so it takes the size of the zoomed image.
    /// </summary>
    /// <remarks>
    /// Only applies when <see cref="AutoFit"/> is <c>true</c>.
    /// </remarks>
    public bool ZoomResizesWindow { get; set; } = false;

    /// <summary>
    /// The vertical spacing between the taskbar, or the dock, and the top of the window.
    /// </summary>
    /// <remarks>
    /// Only applies when <see cref="AutoFit"/> is <c>true</c>.
    /// </remarks>
    public double Margin { get; set; } = 15;
}

public class UIProperties
{
    /// <summary>
    /// Determines the language used for the application's user interface.
    /// </summary>
    /// <remarks>It will load the corresponding .json language file, in the `Config/Languages` directory.
    /// E.G., "en" will load "en.json".
    /// </remarks>
    public string UserLanguage { get; set; } = "en";

    /// <summary>
    /// Determines whether the primary user interface is displayed in the application.
    /// </summary>
    public bool ShowInterface { get; set; } = true;

    /// <summary>
    /// Indicates whether alternative interface buttons are displayed in the user interface.
    /// </summary>
    /// <remarks>
    /// The alternative interface buttons refer to the hidden buttons that show when the cursor hovers nearby.
    /// </remarks>
    public bool ShowAltInterfaceButtons { get; set; } = true;

    /// <summary>
    /// How every main window's titlebar looks. Stored as a number.
    /// </summary>
    public TitlebarStyle TitlebarStyle { get; set; } = TitlebarStyle.Standard;

    /// <summary>Whether the Crop tool window is shown while cropping.</summary>
    public bool ShowCropWindow { get; set; } = true;
    public bool ShowSizePreview { get; set; } = true;
    public bool HideSizePreviewWhenWindowIsOpen { get; set; } = true;

    /// <summary>
    /// Indicates whether the bottom navigation bar is displayed within the application UI.
    /// </summary>
    /// <remarks>
    /// If <see cref="ShowInterface"/> is <c>false</c> it will be hidden regardless.
    /// </remarks>
    public bool ShowBottomNavBar { get; set; } = true;

    /// <summary>
    /// The bottom bar's buttons, in order, by their <see cref="ToolbarButtonIds"/>. Null is the default layout,
    /// <see cref="ToolbarButtonIds.Default"/>. Ids that are not known are skipped.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? ToolbarButtons { get; set; }

    public bool ShowHoverNavigationBar { get; set; } = true;

    /// <summary>
    /// Indicates whether the taskbar progress is enabled when navigating pictures.
    /// </summary>
    public bool IsTaskbarProgressEnabled { get; set; } = true;

    /// <summary>
    /// Represents the navigation speed, determining the seconds interval at which navigation operations occur,
    /// where the corresponding key or button is held down.
    /// </summary>
    public double NavSpeed { get; set; } = 0.22000000000000003;

    /// <summary>
    /// Specifies whether looping functionality is enabled or disabled in the application.
    /// When set to true, the media or gallery transitions seamlessly from the end to the beginning.
    /// When false, the transition will stop at the last item.
    /// </summary>
    public bool Looping { get; set; } = false;

    /// <summary>
    /// Represents the selected background color choice for the user interface.
    /// This value determines which background color or theme is applied to the main window.
    /// </summary>
    /// <remarks>
    /// Refer to the <see cref="PicView.Avalonia.ColorMangement.BackgroundManager"/> for the mapping.
    /// </remarks>
    public int BgColorChoice { get; set; } = 0;

    /// <summary>
    /// Where a file that is opened from outside the current view goes. Stored as a number.
    /// </summary>
    public OpeningMode OpeningMode { get; set; } = OpeningMode.NewWindow;

    /// <summary>
    /// Read only to migrate it; see <see cref="OpeningMode"/>.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? OpenInSameWindow { get; set; }

    /// <summary>
    /// Determines whether a confirmation dialog is displayed when the Escape key is pressed.
    /// </summary>
    public bool ShowConfirmationOnEsc { get; set; } = true;

    /// <summary>
    /// Determines whether a confirmation dialog is shown when attempting to recycle items.
    /// </summary>
    public bool ShowRecycleConfirmation { get; set; } = false;

    /// <summary>
    /// Indicates whether a confirmation dialog should be displayed before performing a permanent deletion action.
    /// </summary>
    public bool ShowPermanentDeletionConfirmation { get; set; } = true;

    /// <summary>
    /// Whether saving, cropping, resizing, converting and optimizing send the file they write over or replace to the
    /// Recycle Bin (Trash). When false the file is written over, or deleted, with no copy kept.
    /// </summary>
    public bool RecycleOnSave { get; set; } = true;

    /// <summary>
    /// Whether a picture whose GPano metadata declares a spherical panorama
    /// is opened as a sphere by itself, without the user asking for it. A plain 2:1 picture stays flat.
    /// </summary>
    public bool AutoRecognizePanorama { get; set; } = true;

    /// <summary>
    /// Indicates whether the application limits the background color to just behind the picture.
    /// </summary>
    public bool IsConstrainBackgroundColorEnabled { get; set; } = false;

    /// <summary>
    /// Indicates whether the application uses the inbuilt print preview window for printing
    /// </summary>
    public bool ShowPrintPreview { get; set; } = true;

    /// <summary>
    /// 0 => None, 1 => Reset zoom, 2 => Toggle fullscreen, 3 => Toggle between 100% zoom and the fit
    /// </summary>
    public int DoubleClickBehavior { get; set; } = 1;
    
    public bool ShowFullPathInTitleBar { get; set; } = false;

    /// <summary>
    /// Determines whether the embedded video of a motion photo is played automatically
    /// when the image is shown. When false, playback starts via the motion photo badge.
    /// </summary>
    public bool AutoPlayMotionPhotos { get; set; } = false;
}

public class Theme
{
    /// <summary>
    /// Indicates whether the application theme is in dark mode.
    /// </summary>
    public bool Dark { get; set; } = true;

    /// <summary>
    /// Represents the color theme configuration setting, which determines the accent and primary colors used in the application.
    /// </summary>
    public int ColorTheme { get; set; } = 4;

    /// <summary>
    /// Whether the color theme is matched to the system accent color on every start. Turned on for a first run and a
    /// reset, and off once a color theme is picked. Off by default, so settings saved before it keep their color.
    /// </summary>
    public bool UseSystemAccent { get; set; } = false;

    /// <summary>
    /// Whether dark or light is matched to the system appearance on every start. Turned off once another theme is
    /// picked. The glass theme ignores it.
    /// </summary>
    public bool UseSystemTheme { get; set; } = true;

    /// <summary>
    /// Indicates whether the glass theme is enabled. When it is, light/dark theme is ignored.
    /// </summary>
    public bool GlassTheme { get; set; } = false;

    /// <summary>
    /// Whether windows blur what is behind them. The glass theme blurs regardless. One of the three window backdrop
    /// flags; see <see cref="ColorHandling.WindowBackdrops"/>. With all three off, windows are transparent.
    /// </summary>
    public bool UseAcrylic { get; set; } = true;

    /// <summary>
    /// Whether windows use the Mica backdrop, on Windows 11. Elsewhere they blur instead. A window backdrop flag;
    /// see <see cref="ColorHandling.WindowBackdrops"/>.
    /// </summary>
    public bool UseMica { get; set; } = false;

    /// <summary>
    /// Whether windows are opaque, with no backdrop at all. Wins over the other window backdrop flags; see
    /// <see cref="ColorHandling.WindowBackdrops"/>.
    /// </summary>
    public bool UseNoTransparency { get; set; } = false;
}

public class Gallery
{
    /// <summary>
    /// Whether a new tab starts with its gallery docked: the last choice the user made by hand in any tab. Not a
    /// tab's current state; see <see cref="GalleryModeSwitcher"/>.
    /// </summary>
    public bool IsGalleryDocked { get; set; } = false;

    /// <summary>Show the Docked Gallery over the image only while the pointer is near its edge.</summary>
    public bool AutoHideDockedGallery { get; set; } = false;

    /// <summary>
    /// The edge every Docked Gallery sits at.
    /// </summary>
    public GalleryDockPosition DockPosition { get; set; } = GalleryDockPosition.Bottom;
    /// <summary>
    /// Determines how images will be stretched or scaled, when the gallery is in full/expanded mode.
    /// </summary>
    public GalleryStretchMode ExpandedGalleryStretchMode { get; set; } = GalleryStretchMode.Uniform;
    public GalleryStretchMode DockedGalleryStretchMode { get; set; } = GalleryStretchMode.UniformToFill;

    /// <summary>
    /// How the Expanded Gallery arranges its items. App-wide; the Docked Gallery ignores it.
    /// </summary>
    public GalleryDisplayMode ExpandedGalleryDisplayMode { get; set; } = GalleryDisplayMode.Grid;

    /// <summary>
    /// Whether Rows (true) or Masonry (false) was the last used of the two,
    /// which is where the Expanded Gallery's switch button goes from Grid.
    /// </summary>
    public bool RowsWasLastUsedDisplayMode { get; set; }

    /// <summary>
    /// Determines whether gallery thumbnails of motion photos display the motion photo badge.
    /// </summary>
    public bool ShowMotionPhotoBadges { get; set; } = false;

    /// <summary>
    /// Specifies the height/width of the gallery items displayed at the docked section of the gallery view.
    /// </summary>
    public double DockedGalleryItemSize { get; set; } = GalleryDefaults.DefaultDockedGalleryHeight;

    /// <summary>
    /// Specifies the height of gallery thumbnails, when the gallery is in expanded mode.
    /// </summary>
    public double ExpandedGalleryItemSize { get; set; } = GalleryDefaults.DefaultExpandedGalleryHeight;

    public double ItemSpacing { get; set; } = 25;

    public double LineSpacing { get; set; } = 20;

    public GalleryMouseWheel GalleryMouseWheelBehavior { get; set; } = GalleryMouseWheel.Scroll;

    /// <summary>
    /// What the left mouse button does in the gallery.
    /// </summary>
    public GalleryMouseBehavior GalleryMouseBehavior { get; set; } = GalleryMouseBehavior.DragImage;

    /// <summary>
    /// The number of files at which a tab hides its gallery: a tab whose file list has this many files or more shows
    /// no gallery and loads no Gallery Items, without changing its Gallery Mode. 0 or less is no limit. Not shown in
    /// the Settings window; it is set in the settings file.
    /// </summary>
    public int HideGalleryAtFileCount { get; set; } = 0;
}

public class ImageScaling
{
    /// <summary>
    /// Indicates whether images should be stretched to fill the available space (height).
    /// </summary>
    public bool ZoomToFit { get; set; } = false;
    /// Legacy setting, only used for switching between high quality image scaling. Set false for High Quality.
    public bool IsScalingSetToNearestNeighbor { get; set; } = false;

    /// <summary>
    /// Specifies whether two images should be displayed side by side in the viewer.
    /// Primarily for manga and comic viewing. See <see cref="ComparisonConfig"/> for comparison option.
    /// </summary>
    public bool ShowImageSideBySide { get; set; } = false;

    /// <summary>
    /// Whether Side-by-Side shows the second image on the left and the first on the right. Only the placement
    /// changes: the file order and the images stay the same.
    /// </summary>
    public bool IsSideBySideRightToLeft { get; set; } = false;
}

public class Zoom
{
    /// <summary>
    /// Specifies the speed at which zooming operations are performed.
    /// Determines how quickly the zoom level changes in response to user input or programmatic adjustments.
    /// </summary>
    public double ZoomSpeed { get; set; } = 0.3;

    /// <summary>
    /// A value indicating whether the application prevents zooming out beyond the original size of the image.
    /// </summary>
    public bool AvoidZoomingOut { get; set; } = true;

    /// <summary>
    /// Whether the image can be dragged at any zoom level and anywhere, even fully outside the viewer, instead of being
    /// kept inside it. Does not apply to the crop tool.
    /// </summary>
    public bool IsPanningUnrestricted { get; set; }

    public bool ResetZoomOnChange { get; set; } = true;

    /// <summary>
    /// Indicates whether the zoom operation is animated when performed.
    /// If set to true, zooming will include an animation effect; otherwise, it will occur instantly.
    /// </summary>
    public bool IsZoomAnimated { get; set; } = false;

    /// <summary>
    /// Indicates whether the zoom percentage popup is displayed when adjusting the zoom level.
    /// This setting can be changed dynamically during application runtime.
    /// </summary>
    public bool IsShowingZoomPercentagePopup { get; set; } = false;

    public bool IsShowingZoomPreviewer { get; set; } = true;

    /// <summary>
    /// A property that determines whether scrolling functionality is enabled for images. Does not work for zoom operations.
    /// </summary>
    public bool ScrollEnabled { get; set; } = false;

    /// <summary>
    /// Indicates whether a touchpad is being used for interaction.
    /// This property can affect input behavior and user interface adaptations based on touchpad usage.
    /// </summary>
    public bool IsUsingTouchPad { get; set; } = false;
}

public class Sorting
{
    /// <summary>
    /// Sort alphabetically by file name.
    /// </summary>
    public bool Name { get; set; } = true;

    /// <summary>
    /// Sort by file size.
    /// </summary>
    public bool Size { get; set; } = false;

    /// <summary>
    /// Sort by file creation time.
    /// </summary>
    public bool CreationTime { get; set; } = false;
    /// <summary>
    /// Sort by when the file was last accessed.
    /// </summary>
    public bool LastAccessTime { get; set; } = false;
    /// <summary>
    /// Sort by when the file was last written to.
    /// </summary>
    public bool LastWriteTime { get; set; } = false;
    /// <summary>
    /// Sort randomly.
    /// </summary>
    public bool Random { get; set; } = false;

    /// <summary>
    /// Whether sorting should be performed in ascending order.
    /// </summary>
    public bool Ascending { get; set; } = true;
    
    /// <summary>
    ///  Maps the sort preference
    /// </summary>
    /// <remarks>
    /// 0 => Name,
    /// 1 => FileSize,
    /// 2 => CreationTime,
    /// 3 => Extension,
    /// 4 => LastAccessTime,
    /// 5 => LastWriteTime,
    /// 6 => Random,
    /// 7 => Date
    /// </remarks>
    public int SortPreference { get; set; } = 0;

    /// <summary>
    /// Indicates whether subdirectories should be included during sorting and navigation.
    /// </summary>
    public bool IncludeSubDirectories { get; set; } = false;

    /// <summary>
    /// Whether a folder is listed in the order the platform's file manager shows it in.
    /// </summary>
    public bool FollowSystemSorting { get; set; } = false;
}

public class StartUp
{
    /// <summary>
    /// What PicView does at startup when it was not launched with a file. Stored as a number.
    /// </summary>
    public StartUpBehavior Behavior { get; set; } = StartUpBehavior.None;

    /// <summary>
    /// Where the configuration files are stored. Stored as a number.
    /// </summary>
    public ConfigLocation ConfigLocation { get; set; } = ConfigLocation.Auto;
}


public class Navigation
{
    public bool IsNavigatingByClicking { get; set; } = false;

    /// <summary>
    /// The number of images to preload ahead in the direction of travel.
    /// </summary>
    public int PositiveIterations { get; set; } = 7;

    /// <summary>
    /// The number of images to preload behind, against the direction of travel.
    /// </summary>
    public int NegativeIterations { get; set; } = 3;
    
    /// <summary>
    /// Determines if the file history should be saved.
    /// </summary>
    public bool IsFileHistoryEnabled { get; set; } = true;

    /// <summary>
    /// Indicates whether navigation should move backward in the sequence when an image file is deleted.
    /// </summary>
    public bool IsNavigatingBackwardsWhenDeleting { get; set; } = true;

    /// <summary>
    /// Indicates whether images in an archive are ordered by their folder inside the archive before their file name,
    /// so an archive with one folder per volume or chapter opens in reading order. Applies when sorting by name.
    /// </summary>
    public bool IsRespectingArchiveStructure { get; set; } = true;
}