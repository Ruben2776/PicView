using Avalonia;
using Avalonia.Markup.Xaml;
using PicView.Avalonia.ImageHandling;
using PicView.Avalonia.StartUp;
using PicView.Avalonia.Win32.WindowImpl;
using PicView.Core.FileAssociations;
using PicView.Core.FileSorting;
using PicView.Core.IPlatform;
using PicView.Core.ProcessHandling;
using PicView.Core.ViewModels;
using PicView.Core.WindowsNT;
using PicView.Core.WindowsNT.Color;
using PicView.Core.WindowsNT.FileAssociation;
using PicView.Core.WindowsNT.FileHandling;
using PicView.Core.WindowsNT.Imaging;
using PicView.Core.WindowsNT.Lockscreen;
using PicView.Core.WindowsNT.Taskbar;
using PicView.Core.WindowsNT.Wallpaper;

namespace PicView.Avalonia.Win32;

public class App : Application, IPlatformSpecificService
{
    private static CoreViewModel? _coreViewModel;
    private TaskbarProgress? _taskbarProgress;
    private IntPtr _taskbarProgressHandle;
     
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
#if DEBUG
        // If this cannot be resolved, run dotnet restore PicView.Avalonia.Win32.csproj --force
        this.AttachDeveloperTools();
#endif
    }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        var settingsExists = LoadSettings();
        _coreViewModel = new CoreViewModel(this, static (file, core) => GetImageModel.GetImageModelSync(file, core: core),
            isSrgbEquivalent: ColorTargets.IsSrgbEquivalent);
        DataContext = _coreViewModel;

        _ = new AppLifecycle(_coreViewModel, new Win32WindowProvider(), SingleProcess.Listener)
            .StartAsync(settingsExists, Environment.GetCommandLineArgs());
    }

    /// <summary>
    /// The taskbar button of the Main Window the user activated last.
    /// </summary>
    private static IntPtr ActiveMainWindowHandle() =>
        AppLifecycle.Current.MainWindows.MostRecentlyActive?.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

    #region Interface Implementations
    
    public async Task<bool> CutFile(string filePath) =>
        await Task.Run(() => Win32Clipboard.CutFile(filePath)).ConfigureAwait(false);
    
    public Task<bool> DeleteFile(string path, bool recycle) =>
        Task.Run(() => WinFileHelper.DeleteFile(path, recycle));

    public bool CanMoveToRecycleBin(string path) => WinFileHelper.HasRecycleBin(path);

    public Task<bool> RecycleQuietlyAsync(string path) => Task.Run(() => WinFileHelper.RecycleQuietly(path));

    public void SetTaskbarProgress(ulong progress, ulong maximum)
    {
        Dispatcher.Invoke(() =>
        {
            var handle = ActiveMainWindowHandle();

            // Ensure the handle is valid before proceeding
            if (handle == IntPtr.Zero)
            {
                return;
            }

            if (_taskbarProgress is null || _taskbarProgressHandle != handle)
            {
                _taskbarProgress?.StopProgress();
                _taskbarProgress = new TaskbarProgress(handle);
                _taskbarProgressHandle = handle;
            }
            _taskbarProgress.SetProgress(progress, maximum);
        });
    }

    public void StopTaskbarProgress()
    {
        // Ensure the handle is valid before proceeding
        if (ActiveMainWindowHandle() == IntPtr.Zero)
        {
            return;
        }

        _taskbarProgress?.StopProgress();

        _taskbarProgress = null;
    }

    public void SetCursorPos(int x, int y)
    {
        NativeMethods.SetCursorPos(x, y);
    }

    /// <summary>
    /// How Windows Explorer's open windows show a folder (ADR-0050).
    /// </summary>
    public IFolderOrderSource FolderOrders { get; } = new PicView.Core.WindowsNT.FileSorting.ExplorerFolderOrder();

    /// <summary>
    /// The date Windows Explorer shows for a file in its Date column (ADR-0051).
    /// </summary>
    public IFileDateSource FileDates { get; } = new PicView.Core.WindowsNT.FileSorting.ShellFileDates();

    public int CompareStrings(string str1, string str2)
    {
        return NativeMethods.StrCmpLogicalW(str1, str2);
    }

    public void OpenWith(string path)
    {
        ProcessHelper.OpenWith(path);
    }

    public void LocateOnDisk(string path)
    {
        var folder = Path.GetDirectoryName(path);
        FileExplorer.OpenFolderAndSelectFile(folder, path);
    }

    public void ShowFileProperties(string path)
    {
        FileExplorer.ShowFileProperties(path);
    }

    public async Task SetAsWallpaper(string path, WallpaperStyle style)
    {
        await Task.Run(() => WallpaperHelper.SetDesktopWallpaper(path, style)).ConfigureAwait(false);
    }

    public async Task<bool> SetAsLockScreen(string path)
    {
        return await LockscreenHelper.SetLockScreenImageAsync(path).ConfigureAwait(false);
    }

    public async Task<bool> ExtractWithLocalSoftwareAsync(string path, string tempDirectory)
    {
        return await ArchiveExtractionHelper.ExtractWithLocalSoftwareAsync(path, tempDirectory).ConfigureAwait(false);
    }

    public string DefaultJsonKeyMap()
    {
        return WindowsKeybindings.DefaultKeybindings;
    }

    public void InitiateFileAssociationService()
    {
        var iIFileAssociationService = new WindowsFileAssociationService();
        FileAssociationManager.Initialize(iIFileAssociationService);
    }

    public byte[]? GetShellThumbnail(string path, int width, int height, out int pixelWidth, out int pixelHeight)
    {
        return ShellThumbnailNative.GetShellThumbnailBytes(path, width, height, cacheOnly: false, out pixelWidth,
            out pixelHeight);
    }

    public byte[]? GetCachedShellThumbnail(string path, int width, int height, out int pixelWidth,
        out int pixelHeight)
    {
        return ShellThumbnailNative.GetShellThumbnailBytes(path, width, height, cacheOnly: true, out pixelWidth,
            out pixelHeight);
    }

    public byte[]? GetPixelsFromNativeImagingComponent(string path, out int pixelWidth, out int pixelHeight)
    {
        return Win32Image.GetPixelsFromNativeImagingComponent(path, out pixelWidth, out pixelHeight);
    }

    public byte[]? GetDisplayColorProfile(nint windowHandle) => DisplayColorProfile.Read(windowHandle);

    public bool IsSystemColorManaged(nint windowHandle) => DisplayColorProfile.IsSystemColorManaged(windowHandle);

    #endregion

}