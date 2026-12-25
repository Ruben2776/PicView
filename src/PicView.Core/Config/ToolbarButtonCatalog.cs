using PicView.Core.Keybindings;

namespace PicView.Core.Config;

/// <summary>
/// Every toolbar button, each described once. The bottom bar, the picker, the overflow menu and the drag ghost are
/// built from it.
/// </summary>
public static class ToolbarButtonCatalog
{
    /// <summary>In the order the toolbar button picker lists them.</summary>
    // Reads only constants of ToolbarButtonIds, whose All is made from these entries
    public static readonly ToolbarButtonEntry[] Entries =
    [
        new(ToolbarButtonIds.Open, Actions.Open, "OpenFolderImage",
                static t => t.Open, ToolbarMenu.File)
        {
            IconWidth = 20,
            IconHeight = 17,
            ToolTip = static t => t.OpenFileDialog
        },
        
        new(ToolbarButtonIds.ZoomOut, Actions.ZoomOut, "ZoomOutImage",
                static t => t.ZoomOut, ToolbarMenu.Rotation)
        {
            IconSize = 17
        },
        
        new(ToolbarButtonIds.ZoomIn, Actions.ZoomIn, "ZoomInImage",
                static t => t.ZoomIn, ToolbarMenu.Rotation)
        {
            IconSize = 17
        },
        
        new("ResetZoom", Actions.ResetZoomAndRotations, "RefreshCcwOff",
                static t => t.ResetZoom, ToolbarMenu.Rotation)
        {
            IconSize = 17
        },
        
        new("OneToOne", static t => $"{t.Zoom ?? "Zoom"} 100%", ToolbarMenu.Rotation),
        
        new(ToolbarButtonIds.Zoom, static t => t.Zoom, ToolbarMenu.Rotation),
        
        new(ToolbarButtonIds.SmallPrevious, Actions.Prev, "FilledArrowLeftGeometry", 
                static t => t.PrevImage, ToolbarMenu.Navigation)
        {
            IconWidth = 14.45,
            IconHeight = 17,
            IsNavigationArrow = true,
            IsIconDirectional = true
        },
        
        new(ToolbarButtonIds.Previous, Actions.Prev, "FilledArrowLeftGeometry",
                static t => t.PrevImage, ToolbarMenu.Navigation)
        {
            IconWidth = 18.82,
            Width = 80,
            IsNavigationArrow = true,
            IsIconDirectional = true
        },
        
        new(ToolbarButtonIds.Next, Actions.Next, "FilledArrowRightGeometry",
                static t => t.NextImage, ToolbarMenu.Navigation)
        {
            IconWidth = 18.82,
            Width = 80,
            IsNavigationArrow = true,
            IsIconDirectional = true
        },
        
        new(ToolbarButtonIds.SmallNext, Actions.Next, "FilledArrowRightGeometry",
                static t => t.NextImage, ToolbarMenu.Navigation)
        {
            IconWidth = 14.45,
            IconHeight = 17,
            IsNavigationArrow = true,
            IsIconDirectional = true
        },
        
        new("Previous10", Actions.Prev10, "FilledArrowLeftGeometry",
                static t => t.GoBackBy10Images, ToolbarMenu.Navigation)
        {
            IconWidth = 12.35,
            IconHeight = 15,
            Width = 65,
            Text = "-10",
            IsIconDirectional = true
        },
        
        new("Next10", Actions.Next10, "FilledArrowRightGeometry", 
                static t => t.AdvanceBy10Images, ToolbarMenu.Navigation)
        {
            IconWidth = 12.35,
            IconHeight = 15,
            Width = 65,
            Text = "+10",
            IsIconDirectional = true
        },
        
        new("Previous100", Actions.Prev100, "FilledArrowLeftGeometry",
                static t => t.GoBackBy100Images, ToolbarMenu.Navigation)
        {
            IconWidth = 12.35,
            IconHeight = 15,
            Width = 75,
            Text = "-100",
            IsIconDirectional = true
        },
        
        new(ToolbarButtonIds.Next100, Actions.Next100, "FilledArrowRightGeometry", 
                static t => t.AdvanceBy100Images, ToolbarMenu.Navigation)
        {
            IconWidth = 12.35,
            IconHeight = 15,
            Width = 75,
            Text = "+100",
            IsIconDirectional = true
        },
        
        new("First", Actions.First, "FirstImage",
            static t => t.FirstImage, ToolbarMenu.Navigation)
        {
            IsIconDirectional = true
        },
        
        new("Last", Actions.Last, "LastImage",
            static t => t.LastImage, ToolbarMenu.Navigation)
        {
            IsIconDirectional = true
        },
        
        new(ToolbarButtonIds.PreviousArchive, Actions.PrevArchive, "ArchiveFile",
                static t => t.PrevArchive, ToolbarMenu.Navigation)
        {
            IconSize = 17,
            Width = 65,
            Text = "-1"
        },
        
        new(ToolbarButtonIds.NextArchive, Actions.NextArchive, "ArchiveFile",
                static t => t.NextArchive, ToolbarMenu.Navigation)
        {
            IconSize = 17,
            Width = 65,
            Text = "+1"
        },
        
        new(ToolbarButtonIds.RotateLeft, Actions.RotateLeft, "RotateCcwImage",
            static t => t.RotateLeft, ToolbarMenu.Rotation),
        
        new(ToolbarButtonIds.RotateRight, Actions.RotateRight, "RotateCwImage",
            static t => t.RotateRight, ToolbarMenu.Rotation),
        
        new(ToolbarButtonIds.Flip, Actions.Flip, "RepeatImage",
            static t => t.Flip, ToolbarMenu.Rotation)
        {
            IsMirroredWithImage = true,
            LiveToolTip = static vm => vm.WindowTabs.ActiveTab.CurrentValue.Orientation.FlipLabel
        },
        
        new(ToolbarButtonIds.Settings, Actions.SettingsWindow, "CogImage",
                static t => t.Settings, ToolbarMenu.Settings)
        {
            IconSize = 18,
            PickerToolTip = static t => t.ShowAllSettingsWindow
        },
        
        new("TopMost", Actions.SetTopMost, "PinImage",
                static t => t.StayTopMost, ToolbarMenu.Settings)
        {
            OnIcon = "UnPinImage",
            IsOn = static vm => vm.WindowSettings.IsTopMost
        },
        
        new("AutoFit", Actions.AutoFitWindow, "ScalingImage",
                static t => t.AutoFitWindow, ToolbarMenu.Settings)
        {
            IsOn = static vm => vm.IsAutoFit
        },
        
        new("Looping", Actions.ToggleLooping, "InfinityImage", 
            static t => t.Looping, ToolbarMenu.Settings)
        {
            IconSize = 21,
            IsOn = static vm => vm.WindowSettings.IsLooping,
            LiveToolTip = static vm => vm.WindowSettings.LoopingText
        },
        
        new("Scroll", Actions.ToggleScroll, "ScrollImage",
            static t => t.ToggleScroll, ToolbarMenu.Settings)
        {
            IconSize = 18,
            IsOn = static vm => vm.WindowSettings.IsScrollingEnabled,
            LiveToolTip = static vm => vm.WindowSettings.ScrollingText
        },
        
        new("SideBySide", Actions.SideBySide, "Columns2Image", 
            static t => t.SideBySide, ToolbarMenu.Settings)
        {
            IsOn = static vm => vm.WindowSettings.IsSideBySide,
            ToolTip = static t => t.SideBySideTooltip
        },
        
        new("GoogleMaps", Actions.OpenInGoogleMaps, "GoogleGeometry", 
            static t => t.OpenInGoogleMaps, ToolbarMenu.Settings)
        {
            RepeatsWhileHeld = false
        },
        new("BingMaps", Actions.OpenInBingMaps, "BingGeometry", 
            static t => t.OpenInBingMaps, ToolbarMenu.Settings)
        {
            RepeatsWhileHeld = false
        },
        
        new(ToolbarButtonIds.Print, Actions.Print, "PrintGeometry",
            static t => t.Print, ToolbarMenu.File),
        
        new("Gallery", Actions.ToggleGallery, "GalleryImage",
            static t => t.ShowImageGallery, ToolbarMenu.Settings),
        
        new("ImageInfo", Actions.ImageInfoWindow, "ImageInfoGeometry",
            static t => t.ImageInfo, ToolbarMenu.Settings),
        
        new("Resize", Actions.ResizeWindow, "UpscaleImage",
            static t => t.ResizeImage, ToolbarMenu.Settings),
        
        new("Batch", Actions.BatchResizeWindow, "BatchResizeImage",
            static t => t.BatchResize, ToolbarMenu.Settings),
        
        new(ToolbarButtonIds.Crop, Actions.Crop, "CropImage",
            static t => t.Crop, ToolbarMenu.Settings),
        
        new("Panorama", Actions.Panorama, "PanoramaImage", 
            static t => t.Panorama, ToolbarMenu.Settings),
        
        new("Compare", Actions.Comparison, "ContrastImage",
            static t => t.Comparison, ToolbarMenu.Settings),
        
        new("Effects", Actions.EffectsWindow, "SparklesImage",
            static t => t.Effects, ToolbarMenu.Settings),
        
        new(ToolbarButtonIds.CopyFile, Actions.CopyFile, "CopyGeometry",
            static t => t.CopyFile, ToolbarMenu.File),
        
        new("CopyImage", Actions.CopyImage, "CopyGeometry", 
            static t => t.CopyImage, ToolbarMenu.File),
        
        new("DuplicateFile", Actions.DuplicateFile, "CopyGeometry", 
            static t => t.DuplicateFile, ToolbarMenu.File),
        
        new("ShowInFolder", Actions.OpenInExplorer, "ShowInFolderGeometry", 
            static t => t.ShowInFolder, ToolbarMenu.File),
        
        new("Save", Actions.Save, "SaveGeometry", 
                static t => t.Save, ToolbarMenu.File)
        {
            IconWidth = 20,
            IconHeight = 17
        },
        
        new("SaveAs", Actions.SaveAs, "SaveGeometry", 
            static t => t.SaveAs, ToolbarMenu.File)
        {
            IconWidth = 20,
            IconHeight = 17
        },
        
        new("SaveAsPdf", Actions.SaveAsPDF, "SaveGeometry", 
                static t => t.SaveAsPdf, ToolbarMenu.File)
        {
            IconWidth = 20,
            IconHeight = 17
        },
        
        new("Recycle", Actions.DeleteFile, "RecycleGeometry", 
                static t => t.DeleteFile, ToolbarMenu.File)
        {
            IsDestructive = true
        },

        new("DeletePermanently", Actions.DeleteFilePermanently, "RecycleGeometry", 
                static t => t.PermanentlyDelete, ToolbarMenu.File)
        {
            IsDestructive = true
        },

        new(ToolbarButtonIds.Divider, static t => t.Divider, ToolbarMenu.None)
        {
            PickerToolTip = static t => t.DividerHint
        }
    ];

    /// <returns>Null when no button is saved by <paramref name="id" />.</returns>
    public static ToolbarButtonEntry? Find(string id)
    {
        foreach (var entry in Entries)
        {
            if (string.Equals(entry.Id, id, StringComparison.Ordinal))
            {
                return entry;
            }
        }

        return null;
    }
}