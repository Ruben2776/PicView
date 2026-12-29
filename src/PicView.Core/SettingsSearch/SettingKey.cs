namespace PicView.Core.SettingsSearch;

/// <summary>
/// Names a setting row in the Settings window, so a suggestion and the row it leads to share one name instead of
/// matching text. A row that is the whole of its category has no key: its category suggestion leads to it.
/// </summary>
public enum SettingKey
{
    // General
    ApplicationStartup,
    ConfirmPermanentDelete,
    ConfirmRecycle,
    RecycleOnSave,
    FileHistory,
    FullPathInTitleBar,
    WhenDeletingFile,

    // Appearance
    Theme,
    HighlightColor,
    Background,
    ConstrainBackground,
    WindowBlur,

    // Interface
    BottomToolbar,
    ShowInterface,
    FadeInButtons,
    HoverNavigationBar,
    CustomizeToolbar,
    TitlebarStyle,

    // Image
    Scrolling,
    SideBySide,
    SideBySideOrder,
    AutoPlayMotionPhotos,
    AutoRecognizePanorama,
    ImageAliasing,

    // Window
    AutoFitWindow,
    WindowMargin,
    OpeningMode,
    StayTopMost,
    StayCentered,
    ZoomResizesWindow,
    ConfirmOnEsc,
    EscLeavesFullscreen,
    WindowSystem,

    // Gallery
    GalleryDockPosition,
    ShowDockedGallery,
    HideDockedGallery,
    AutoHideDockedGallery,
    MotionPhotoBadges,
    DockedGalleryItemSize,
    ExpandedGalleryItemSize,
    GalleryItemSpacing,
    GalleryLineSpacing,
    GalleryDisplayMode,
    GridThumbnailStretch,
    DockedGalleryThumbnailStretch,
    GalleryMouseBehavior,
    GalleryMouseWheel,

    // Navigation
    SearchSubdirectory,
    Looping,
    TaskbarProgress,
    ArchiveFolderStructure,
    NavigateByClicking,
    NavigationSpeed,

    // Zoom
    ZoomToFit,
    ResetZoom,
    AllowZoomOut,
    UnrestrictedPanning,
    AnimatedZoom,
    ZoomPercentagePopup,
    ZoomPreviewer,
    ZoomSpeed,

    // Mouse
    DoubleClick,
    Touchpad,

    // Crop
    ShowCropWindow,
    ShowSizePreview,
    HideSizePreviewWhenWindowIsOpen,

    // Animations
    DisableGalleryAnimation,
    DisableCopyAnimation,
    DisableFadeAnimation,
    DisableMenuAnimation
}
