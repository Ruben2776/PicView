using Avalonia;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using PicView.Avalonia.ImageHandling;
using PicView.Avalonia.Linux.Views;
using PicView.Avalonia.Linux.WindowImpl;
using PicView.Avalonia.StartUp;
using PicView.Core.FileSorting;
using PicView.Core.IPlatform;
using PicView.Core.Keybindings;
using PicView.Core.Linux;
using PicView.Core.Linux.Cursor;
using PicView.Core.Linux.FileFunctions;
using PicView.Core.Linux.FileHandling;
using PicView.Core.Linux.Wallpaper;
using PicView.Core.ProcessHandling;
using PicView.Core.ViewModels;

#pragma warning disable CS0618 // Type or member is obsolete

namespace PicView.Avalonia.Linux;


public class App : Application, IPlatformSpecificService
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
        var settingsExists = LoadSettings();
        _coreViewModel = new CoreViewModel(this, static (file, core) => GetImageModel.GetImageModelSync(file, core: core));
        DataContext = _coreViewModel;

        _ = new AppLifecycle(_coreViewModel, new LinuxWindowProvider(), SingleProcess.Listener)
            .StartAsync(settingsExists, Environment.GetCommandLineArgs());
    }

    #region Interface Implementations

    async Task<bool> IPlatformSpecificService.CutFile(string path)
    {
        // Cutting isn't supported on Linux, so copy the file instead, matching macOS
        if (_coreViewModel?.MainWindows.ActiveWindow.CurrentValue is { } activeWindow)
        {
            await activeWindow.ActionRunner.Run(Actions.CopyFile).ConfigureAwait(false);
        }

        return true;
    }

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
        await WallpaperHelper.SetWallpaper(path).ConfigureAwait(false);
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

    public void InitiateFileAssociationService()
    {
    }
    // TODO: Implement Linux thumbnail extraction (e.g. via freedesktop thumbnail spec)
    public byte[]? GetShellThumbnail(string path, int width, int height, out int pixelWidth, out int pixelHeight)
    {
        pixelWidth = 0;
        pixelHeight = 0;
        return null;
    }

    public byte[]? GetPixelsFromNativeImagingComponent(string path, out int pixelWidth, out int pixelHeight)
    {
        pixelWidth = 0;
        pixelHeight = 0;
        return null;
    }

    #endregion
}