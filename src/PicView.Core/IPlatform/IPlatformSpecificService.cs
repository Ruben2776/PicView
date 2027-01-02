using PicView.Core.FileSorting;

namespace PicView.Core.IPlatform;

public interface IPlatformSpecificService
{
    void SetTaskbarProgress(ulong progress, ulong maximum);
    void StopTaskbarProgress();
    void SetCursorPos(int x, int y);

    /// <summary>
    /// Whether windows can be placed on the screen and tell where they are, and the pointer can be moved. Not on Wayland,
    /// where only the desktop does so.
    /// </summary>
    bool PlacesWindows => true;

    /// <summary>
    /// Whether a window can rely on the backdrop it asks for, or on being told that it got none. Not on Linux, where a
    /// desktop gives a see-through window instead of a solid one, and of a blurred one when it does not blur.
    /// </summary>
    bool GivesBackdrops => true;

    /// <summary>
    /// Whether the user can choose the window system PicView starts with, as on a Linux desktop with both Wayland and
    /// X11.
    /// </summary>
    bool OffersWindowSystem => false;

    int CompareStrings(string str1, string str2);

    /// <summary>
    /// The order this platform's file manager shows a folder in, as Windows Explorer's open windows do. Null on a
    /// platform whose file manager is not asked.
    /// </summary>
    IFolderOrderSource? FolderOrders => null;

    /// <summary>
    /// Reads the date this platform's file manager shows for a file, as Windows Explorer's Date column. Null on a
    /// platform where the file system's dates are all there is.
    /// </summary>
    IFileDateSource? FileDates => null;

    void OpenWith(string path);

    void LocateOnDisk(string path);
    
    void ShowFileProperties(string path);
    
    Task SetAsWallpaper(string path, WallpaperStyle style);
    
    Task<bool> SetAsLockScreen(string path);
    
    Task<bool> ExtractWithLocalSoftwareAsync(string path, string tempDirectory);

    string DefaultJsonKeyMap();

    void InitiateFileAssociationService();
    
    Task<bool> DeleteFile(string path, bool recycle);

    /// <summary>
    /// Whether <see cref="DeleteFile"/> can move the file to the recycle bin. Drives without one, such as network
    /// shares, get it deleted permanently instead.
    /// </summary>
    bool CanMoveToRecycleBin(string path);

    /// <summary>
    /// Moves a file to the recycle bin without asking or showing an error. When it cannot go there, the user is not
    /// asked whether to delete it permanently. Used for PicView's own copies, which a dialog would only interrupt.
    /// </summary>
    /// <returns>Whether the file is gone.</returns>
    Task<bool> RecycleQuietlyAsync(string path) => DeleteFile(path, recycle: true);

    Task<bool> CutFile(string path);

    /// <summary>
    /// Puts a copied image on the clipboard so that it outlives PicView. Null on a platform where only the clipboard
    /// of the window system is used.
    /// </summary>
    IImageClipboard? ImageClipboard => null;

    /// <summary>
    /// Gets an OS-level thumbnail as raw BGRA pixel data, which the OS makes if it has none yet.
    /// Implemented on Windows, macOS and Linux (the freedesktop.org thumbnail cache, which is only read and never
    /// generated here), returns null on unsupported platforms or on failure.
    /// </summary>
    byte[]? GetShellThumbnail(string path, int width, int height, out int pixelWidth, out int pixelHeight);

    /// <summary>
    /// Like <see cref="GetShellThumbnail"/>, for a caller that can decode the file itself: where the OS making a
    /// thumbnail costs more than that decode, only one it has made already, of at least the size asked for, else null.
    /// On Windows, one in its thumbnail cache. Elsewhere the same as <see cref="GetShellThumbnail"/>, which on
    /// Linux also only reads the thumbnail cache.
    /// </summary>
    byte[]? GetCachedShellThumbnail(string path, int width, int height, out int pixelWidth, out int pixelHeight) =>
        GetShellThumbnail(path, width, height, out pixelWidth, out pixelHeight);
    
    byte[]? GetPixelsFromNativeImagingComponent(string path, out int pixelWidth, out int pixelHeight);
}