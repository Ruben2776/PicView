using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.DragAndDrop;
using PicView.Avalonia.ImageHandling;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Linux.Views;
using PicView.Avalonia.Linux.WindowImpl;
using PicView.Avalonia.StartUp;
using PicView.Core.DebugTools;
using PicView.Core.DragAndDrop;
using PicView.Core.FileAssociations;
using PicView.Core.FileSorting;
using PicView.Core.IPlatform;
using PicView.Core.Linux;
using PicView.Core.Linux.Cursor;
using PicView.Core.Linux.DragAndDrop;
using PicView.Core.Linux.FileAssociations;
using PicView.Core.Linux.FileFunctions;
using PicView.Core.Linux.FileHandling;
using PicView.Core.Linux.Imaging;
using PicView.Core.Linux.Wallpaper;
using PicView.Core.Linux.Windows;
using PicView.Core.ProcessHandling;
using PicView.Core.ViewModels;
using SkiaSharp;

#pragma warning disable CS0618 // Type or member is obsolete

namespace PicView.Avalonia.Linux;


public class App : Application, IPlatformSpecificService, IWindowActivator, IWindowShifter, IGalleryItemDragger
{
    private static CoreViewModel? _coreViewModel;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

#if DEBUG
        this.AttachDeveloperTools();
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        var settingsExists = Program.SettingsExist ?? LoadSettings();
        if (!settingsExists)
        {
            LinuxFirstStart.ForgetPosition(Settings);
        }

        _coreViewModel = new CoreViewModel(this, static (file, core) => GetImageModel.GetImageModelSync(file, core: core));
        DataContext = _coreViewModel;

        _ = new AppLifecycle(_coreViewModel, new LinuxWindowProvider(), SingleProcess.Listener)
            .StartAsync(settingsExists, Environment.GetCommandLineArgs());
    }

    #region Interface Implementations

    public async Task<bool> CutFile(string path)
    {
        var fullPath = Path.GetFullPath(path);
        return File.Exists(fullPath) && await Dispatcher.UIThread.InvokeAsync(() => CutToClipboardAsync(fullPath));
    }

    // Puts the file on the clipboard with the marks that make a file manager move it when pasting
    private async Task<bool> CutToClipboardAsync(string path)
    {
        if (ActiveMainWindow is not { Clipboard: { } clipboard } window)
        {
            return false;
        }

#pragma warning disable MA0004
        // The clipboard is used on the UI thread
        if (await window.StorageProvider.TryGetFileFromPathAsync(path) is not { } file)
        {
            return false;
        }

        var item = new DataTransferItem();
        item.SetFile(file);
        item.Set(DataFormat.CreateBytesPlatformFormat(CutFileMarks.GnomeFormat), CutFileMarks.Gnome(path));
        item.Set(DataFormat.CreateBytesPlatformFormat(CutFileMarks.KdeFormat), CutFileMarks.Kde());
        var transfer = new DataTransfer();
        transfer.Add(item);
        await clipboard.SetDataAsync(transfer);
#pragma warning restore MA0004
        return true;
    }

    private static Window? ActiveMainWindow =>
        (Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows
        .FirstOrDefault(static window => window is MainWindow &&
                                         ReferenceEquals(window.DataContext, _coreViewModel?.MainWindows.ActiveWindow.CurrentValue));

    public Task<bool> DeleteFile(string path, bool recycle) =>
        Task.Run(() => LinuxFileHelper.DeleteFile(path, recycle));

    public bool CanMoveToRecycleBin(string path) => LinuxFileHelper.CanMoveToRecycleBin(path);

    public void SetTaskbarProgress(ulong progress, ulong maximum)
    {
        // No freedesktop standard for taskbar progress; intentionally a no-op
    }

    public void StopTaskbarProgress()
    {
        // No freedesktop standard for taskbar progress; intentionally a no-op
    }

    public void SetCursorPos(int x, int y)
    {
        LinuxCursor.SetCursorPos(x, y);
    }

    public bool PlacesWindows => UsedWindowSystem.IsX11;

    public bool GivesBackdrops => false;

    // On a desktop too old to offer it (a surface before version 5), the window keeps its top left corner
    public void Shift(Window window, int x, int y) => WaylandSurface.Use(window, surface =>
    {
        if (surface.IsOffsetAvailable)
        {
            surface.Offset(x, y);
        }
    }, withNextFrame: true);

    // Wayland takes an image made for a whole scaling, and makes it smaller itself
    public double ImageScalingFor(Window window) =>
        UsedWindowSystem.IsX11 ? window.RenderScaling : Math.Ceiling(window.RenderScaling);

    public async Task<bool> TryDragAsync(Window window, PointerPressedEventArgs press, string path, DragImage? image)
    {
        if (image is null)
        {
            return false;
        }

        if (!UsedWindowSystem.IsX11)
        {
            return await WaylandFileDrag.TryRunAsync(window, press, path, image).ConfigureAwait(true);
        }

        using var shown = X11DragImage.Show(image);
        await GalleryItemDrag.DragWithoutImageAsync(window, press, path).ConfigureAwait(true);
        return true;
    }

    public void Activate(Window window, string? token)
    {
        if (!UsedWindowSystem.IsX11)
        {
            WaylandActivation.Activate(window, token);
        }
        else if (window.TryGetPlatformHandle() is not { } handle || !X11WindowActivation.TryActivate(handle.Handle))
        {
            window.Activate();
        }
    }

    public bool OffersWindowSystem => UsedWindowSystem.IsOffered;

    public int CompareStrings(string str1, string str2)
    {
        return NaturalStringComparer.Compare(str1, str2);
    }

    public void OpenWith(string path)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var openWithView = new OpenWithView(path)
            {
                DataContext = _coreViewModel?.MainWindows.ActiveWindow.CurrentValue
            };
            openWithView.Show();
        }, DispatcherPriority.Input);
    }

    public void LocateOnDisk(string path)
    {
        // Waits on the file manager's D-Bus reply, and some callers are on the UI thread
        _ = Task.Run(() => FileExplorer.OpenFolderAndSelectFile(path));
    }

    public void ShowFileProperties(string path)
    {
        FileProperties.Show(path);
    }

    public async Task SetAsWallpaper(string path, WallpaperStyle style)
    {
        await WallpaperHelper.SetWallpaper(path, style).ConfigureAwait(false);
    }

    public Task<bool> SetAsLockScreen(string path)
    {
        return Task.Run(() => LinuxWallpaper.SetLockScreen(path));
    }

    public Task<bool> ExtractWithLocalSoftwareAsync(string path, string tempDirectory)
    {
        return ArchiveExtractionHelper.ExtractWithLocalSoftwareAsync(path, tempDirectory);
    }

    public string DefaultJsonKeyMap()
    {
        return LinuxKeybindings.DefaultKeybindings;
    }

    public void InitiateFileAssociationService() =>
        FileAssociationManager.Initialize(new LinuxFileAssociationService());
    /// <summary>
    ///     Returns the desktop's cached thumbnail of the file as BGRA premultiplied pixels, read from the
    ///     freedesktop.org thumbnail cache. Thumbnails are never generated here, so null is returned when
    ///     the desktop has none for the file yet.
    /// </summary>
    public byte[]? GetShellThumbnail(string path, int width, int height, out int pixelWidth, out int pixelHeight)
    {
        pixelWidth = 0;
        pixelHeight = 0;
        try
        {
            var thumbnailPath = FreedesktopThumbnailCache.FindThumbnail(path, Math.Max(width, height));
            if (thumbnailPath is null)
            {
                return null;
            }

            using var codec = SKCodec.Create(thumbnailPath);
            if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0)
            {
                return null;
            }

            var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888,
                SKAlphaType.Premul);
            using var bitmap = new SKBitmap(info);
            var result = codec.GetPixels(info, bitmap.GetPixels());
            if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
            {
                return null;
            }

            var pixels = new byte[info.RowBytes * info.Height];
            Marshal.Copy(bitmap.GetPixels(), pixels, 0, pixels.Length);
            pixelWidth = info.Width;
            pixelHeight = info.Height;
            return pixels;
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(App), nameof(GetShellThumbnail), e);
            pixelWidth = 0;
            pixelHeight = 0;
            return null;
        }
    }

    public byte[]? GetPixelsFromNativeImagingComponent(string path, out int pixelWidth, out int pixelHeight)
    {
        pixelWidth = 0;
        pixelHeight = 0;
        return null;
    }

    #endregion
}