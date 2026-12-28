using PicView.Core.Localization;
using PicView.Core.ViewModels;

namespace PicView.Core.SettingsSearch;

public static class SettingsSearchIndex
{
    /// <summary>
    /// Builds the suggestions in the current language: one for each category and one for each
    /// <see cref="SettingKey"/>. The options of a setting are its keywords, not suggestions of their own.
    /// A text the language lacks leaves its suggestion out.
    /// </summary>
    public static List<SettingsSearchItem> Build()
    {
        var t = TranslationManager.Translation;
        var list = new List<SettingsSearchItem>(80);
        string? categoryName;
        SettingsCategory category;

        // General
        StartCategory(SettingsCategory.General, t.GeneralSettings);
        Add(SettingKey.ApplicationStartup, t.ApplicationStartup,
            t.Start, t.Open, t.OpenLastFile, t.ContinueWhereYouLeftOff, t.None, "Boot Launch Session");
        Add(SettingKey.ConfirmPermanentDelete, t.ShowConfirmationDialogWhenPermanentlyDeletingFile,
            t.FileManagement, t.PermanentlyDelete, t.DeleteFile, "Delete Confirm Dialog");
        Add(SettingKey.ConfirmRecycle, t.ShowConfirmationDialogWhenMovingFileToRecycleBin,
            t.FileManagement, t.MoveToRecycleBin, t.DeleteFile, "Delete Trash Confirm Dialog");
        Add(SettingKey.RecycleOnSave, t.RecycleFilesWhenSaving,
            t.FileManagement, t.MoveToRecycleBin, t.Save, t.Crop, t.Resize, t.ConvertTo, t.OptimizeImage,
            "Trash Backup Overwrite");
        Add(SettingKey.FileHistory, t.OpenFileHistory,
            t.FileManagement, t.FileHistoryEnabled, t.FileHistoryDisabled, "Recent History");
        Add(SettingKey.FullPathInTitleBar, t.ShowFullPathInTitleBar,
            t.FileManagement, t.File, "Title Path");
        Add(SettingKey.WhenDeletingFile, t.WhenDeletingAFile,
            t.FileManagement, t.NavigateForwards, t.NavigateBackwards, t.DeletedFile, "Delete Next Previous");

        // Appearance
        StartCategory(SettingsCategory.Appearance, t.Appearance);
        Add(SettingKey.Theme, t.Theme,
            t.DarkTheme, t.LightTheme, t.GlassTheme, "Dark Light Glass Mode");
        Add(SettingKey.HighlightColor, t.HighlightColor,
            t.Color, "Accent Colour");
        Add(SettingKey.Background, t.ChangeBackground,
            "Background Texture Wallpaper Checkerboard Transparent");
        Add(SettingKey.ConstrainBackground, t.ConstrainBackgroundToImage,
            "Background Constrain");
        Add(SettingKey.WindowBlur, t.WindowBackdrop,
            t.Blur, t.None, t.Transparent, "Mica Acrylic Transparency Translucent Backdrop");

        // Interface
        StartCategory(SettingsCategory.Interface, t.InterfaceConfiguration);
        Add(SettingKey.BottomToolbar, t.ShowBottomToolbar,
            t.HideBottomToolbar, "Interface UI Toolbar");
        Add(SettingKey.ShowInterface, t.ShowUI,
            t.HideUI, "Interface UI Hidden");
        Add(SettingKey.FadeInButtons, t.ShowFadeInButtonsOnHover,
            t.DisableFadeInButtonsOnHover, "Interface UI Buttons Fade");
        Add(SettingKey.HoverNavigationBar, t.ShowHoverNavigationBar,
            t.HideHoverNavigationBar, "Interface UI Hover Navigation");
        Add(SettingKey.CustomizeToolbar, t.CustomizeToolbarButtons,
            "Interface UI Toolbar Buttons Customize Customise Add Rearrange Reorder Toolbox", t.Edit, t.Remove);
        Add(SettingKey.TitlebarStyle, t.TitlebarStyle,
            "Interface UI Title Titlebar Simple Minimal Standard Buttons Window");

        // Animations
        StartCategory(SettingsCategory.Animations, t.Animations);
        Add(SettingKey.DisableGalleryAnimation, t.DisableGalleryAnimation,
            t.Animation, "Animation Motion Gallery");
        Add(SettingKey.DisableCopyAnimation, t.DisableCopyAnimation,
            t.Animation, "Animation Motion Copy Clipboard Flash");
        Add(SettingKey.DisableFadeAnimation, t.DisableFadeAnimation,
            t.Animation, "Animation Motion Fade Hover Buttons");
        Add(SettingKey.DisableMenuAnimation, t.DisableMenuAnimation,
            t.Animation, "Animation Motion Menu Popup Pop-up Dialog Tooltip");

        // Image
        StartCategory(SettingsCategory.Image, t.Image);
        Add(SettingKey.Scrolling, t.Scrolling,
            t.ScrollingEnabled, t.ScrollingDisabled, "Scroll");
        Add(SettingKey.SideBySide, t.SideBySide,
            "SideBySide Two Pages Spread");
        Add(SettingKey.SideBySideOrder, t.SideBySideOrder,
            t.LeftToRight, t.RightToLeft, "SideBySide Order Reverse Manga Right Left");
        Add(SettingKey.AutoPlayMotionPhotos, t.AutoPlayMotionPhotos,
            t.MotionPhoto, "Motion Photo Live Photo Video Autoplay");
        Add(SettingKey.AutoRecognizePanorama, t.AutoRecognizePanorama,
            t.Panorama, t.PanoramaHint, "Panorama Sphere 360 Equirectangular Pano");
        Add(SettingKey.ImageAliasing, t.ImageAliasing,
            t.HighQuality, t.NearestNeighbor, "Scaling Pixelated Nearest Neighbor");

        // Window
        StartCategory(SettingsCategory.Window, t.Window);
        Add(SettingKey.AutoFitWindow, t.AutoFitWindow,
            t.WindowScaling, "Fit Resize");
        Add(SettingKey.WindowMargin, t.WindowMargin,
            t.WindowScaling, "Margin");
        Add(SettingKey.OpeningMode, t.OpenInSameWindow,
            t.WindowManagement, t.OpenInNewWindow, t.OpenInNewTab, t.NewWindow, t.NewTab);
        Add(SettingKey.StayTopMost, t.StayTopMost,
            t.WindowManagement, "Topmost Always");
        Add(SettingKey.StayCentered, t.StayCentered,
            t.WindowManagement, "Center");
        Add(SettingKey.ZoomResizesWindow, t.ZoomResizesWindow,
            t.WindowManagement, t.AutoFitWindow, t.Zoom, "Scale Grow Shrink Follow");
        Add(SettingKey.ConfirmOnEsc, t.ShowConfirmationOnEsc,
            t.WindowManagement, "Escape Exit Close");
        Add(SettingKey.EscLeavesFullscreen, t.EscLeavesFullscreen,
            t.WindowManagement, t.Fullscreen, "Escape Exit Restore");
        Add(SettingKey.WindowSystem, t.WindowSystem,
            t.Auto, "Linux X11 Wayland XWayland Xorg Display");

        // Gallery
        StartCategory(SettingsCategory.Gallery, t.GallerySettings);
        Add(SettingKey.GalleryDockPosition, t.Orientation,
            t.ShowDockedGalleryAtBottom, t.ShowDockedGalleryAtTop, t.ShowDockedGalleryToTheLeft,
            t.ShowDockedGalleryToTheRight, t.Bottom, t.Top, t.Left, t.Right, "Position Dock");
        Add(SettingKey.ShowDockedGallery, t.ShowDockedGallery,
            t.ShowDockedGalleryWhenUiIsHidden, "Show Open Docked Dock Strip");
        Add(SettingKey.HideDockedGallery, t.HideDockedGallery,
            t.Close, "Hide Close Remove Docked Dock Strip");
        Add(SettingKey.AutoHideDockedGallery, t.AutoHideDockedGallery,
            "Auto Hide Autohide Docked Gallery Hover Fade Overlay");
        Add(SettingKey.MotionPhotoBadges, t.ShowMotionPhotoBadges,
            t.MotionPhoto, "Badge Live Photo");
        Add(SettingKey.DockedGalleryItemSize, t.DockedGalleryItemSize,
            "Size Height Thumbnail");
        Add(SettingKey.ExpandedGalleryItemSize, t.ExpandedGalleryItemSize,
            "Size Height Thumbnail");
        Add(SettingKey.GalleryItemSpacing, t.ItemSpacing,
            "Margin Padding Gap");
        Add(SettingKey.GalleryLineSpacing, t.LineSpacing,
            "Margin Padding Gap");
        Add(SettingKey.GalleryDisplayMode, t.GalleryDisplayMode,
            t.Grid, t.Masonry, t.Rows, "Justified Waterfall Mosaic Tiles Layout");
        Add(SettingKey.GridThumbnailStretch, t.GridThumbnailStretch,
            t.Grid, t.Uniform, t.UniformToFill, t.Square, t.FillSquare);
        Add(SettingKey.DockedGalleryThumbnailStretch, t.DockedGalleryThumbnailStretch,
            t.Uniform, t.UniformToFill, t.Square, t.FillSquare);
        Add(SettingKey.GalleryMouseBehavior, t.GalleryMouseBehavior,
            t.ClickToDragImage, t.NoImageDragging, t.DragToScrollGallery, t.Mouse, t.MouseDrag, t.DoubleClick,
            "Drag Drop Pan Swipe Flick Click Scrollbar");
        Add(SettingKey.GalleryMouseWheel, t.GalleryMouseWheel,
            t.Mouse, t.MouseWheel, t.Scroll);

        // Navigation
        StartCategory(SettingsCategory.Navigation, t.Navigation);
        Add(SettingKey.SearchSubdirectory, t.SearchSubdirectory,
            t.Folder, "Subfolder Recursive");
        Add(SettingKey.Looping, t.Looping,
            t.ToggleLooping, t.LoopingEnabled, t.LoopingDisabled, "Loop Wrap");
        Add(SettingKey.TaskbarProgress, t.ToggleTaskbarProgress,
            "Taskbar Progress");
        Add(SettingKey.ArchiveFolderStructure, t.RespectArchiveFolderStructure,
            "Archive Extract Zip Uncompress Order");
        Add(SettingKey.NavigateByClicking, t.NavigateByClicking,
            "Clicking Mouse");
        Add(SettingKey.NavigationSpeed, t.AdjustNavSpeed,
            "Time Delay Repeat");

        // Zoom
        StartCategory(SettingsCategory.Zoom, t.Zoom);
        Add(SettingKey.ZoomToFit, t.ZoomToFit,
            t.Stretch, t.Scale, "Enlarge Upscale");
        Add(SettingKey.ResetZoom, t.ResetZoomOnChange,
            "Reset");
        Add(SettingKey.AllowZoomOut, t.AllowZoomOut,
            "Out Minimum");
        Add(SettingKey.UnrestrictedPanning, t.UnrestrictedPanning,
            t.Pan, "Free Canvas Edge Clamp Viewport Move Drag");
        Add(SettingKey.AnimatedZoom, t.UseAnimatedZoom,
            "Animation Smooth");
        Add(SettingKey.ZoomPercentagePopup, t.ShowZoomPercentagePopup,
            "Percentage Popup");
        Add(SettingKey.ZoomPreviewer, t.ShowZoomPreviewer,
            "Preview Minimap Popup pop-up");
        Add(SettingKey.ZoomSpeed, t.AdjustTimingForZoom,
            "Time Duration");

        StartCategory(SettingsCategory.Crop, t.Crop);
        Add(SettingKey.ShowCropWindow, t.ShowCropWindow, "Crop tool window");
        Add(SettingKey.ShowSizePreview, t.ShowSizePreview, "Crop size preview");
        Add(SettingKey.HideSizePreviewWhenWindowIsOpen, t.HideSizePreviewWhenWindowIsOpen, "Hide crop size preview");

        // Mouse
        StartCategory(SettingsCategory.Mouse, t.Mouse);
        Add(SettingKey.DoubleClick, t.DoubleClick,
            t.ResetZoom, t.ToggleFullscreen, t.ToggleZoomTo100, t.None, "Click 100% 1:1 Actual size");
        Add(SettingKey.Touchpad, t.ScrollToChangeImages,
            t.ScrollToChangeImagesInfo, "Touchpad Trackpad Mouse Wheel Navigate");

        // A category that is one row has no setting of its own: the category leads to it
        StartCategory(SettingsCategory.Language, t.Language, "Translate Translation Locale");
        StartCategory(SettingsCategory.Keybindings, t.ApplicationShortcuts, "Key Keybindings Hotkeys Keyboard");
        StartCategory(SettingsCategory.FileAssociations, t.FileAssociations, "Extension Default Program");

        return list;

        void StartCategory(SettingsCategory next, string? name, string keywords = "")
        {
            category = next;
            categoryName = name;
            if (name is not null)
            {
                list.Add(new SettingsSearchItem(next, null, name, string.Empty, keywords));
            }
        }

        void Add(SettingKey key, string? name, params ReadOnlySpan<string?> keywords)
        {
            if (name is null)
            {
                return;
            }

            // Some labels end in a colon, which reads oddly in a list
            list.Add(new SettingsSearchItem(category, key, name.TrimEnd(':', ' '), categoryName ?? string.Empty,
                string.Join(' ', keywords)));
        }
    }

    /// <summary>
    /// The suggestions that have every word of <paramref name="query"/>, in any order and ignoring case. A category
    /// is found by its name and keywords; a setting by its name, its keywords and its category's name. Categories
    /// come first, then settings whose name has every word, then the rest, each in the order they were built.
    /// </summary>
    public static List<SettingsSearchItem> Search(IReadOnlyList<SettingsSearchItem> items, string? query)
    {
        var found = new List<SettingsSearchItem>();
        if (string.IsNullOrWhiteSpace(query))
        {
            return found;
        }

        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var nameMatches = new List<SettingsSearchItem>();
        var keywordMatches = new List<SettingsSearchItem>();

        foreach (var item in items)
        {
            var inName = true;
            var inAny = true;
            foreach (var word in words)
            {
                if (Has(item.Name, word))
                {
                    continue;
                }

                inName = false;
                if (!Has(item.Keywords, word) && !Has(item.CategoryName, word))
                {
                    inAny = false;
                    break;
                }
            }

            if (!inAny)
            {
                continue;
            }

            if (item.IsCategory)
            {
                found.Add(item);
            }
            else if (inName)
            {
                nameMatches.Add(item);
            }
            else
            {
                keywordMatches.Add(item);
            }
        }

        found.AddRange(nameMatches);
        found.AddRange(keywordMatches);
        return found;
    }

    private static bool Has(string text, string word)
    {
        return text.Contains(word, StringComparison.InvariantCultureIgnoreCase);
    }
}
