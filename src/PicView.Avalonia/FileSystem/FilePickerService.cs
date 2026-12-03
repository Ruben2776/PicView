using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Navigation;
using PicView.Avalonia.UI;
using PicView.Core.DebugTools;
using PicView.Core.Extensions;
using PicView.Core.Localization;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.FileSystem;

public class FilePickerService(IStorageProvider? storageProvider = null) : ISavePathPicker
{
    public async Task SelectAndLoadFile(MainWindow mainWindow, MainWindowViewModel vm)
    {
        if (vm is null)
        {
            return;
        }

        var file = await SelectFile().ConfigureAwait(false);
        if (file is null)
        {
            return;
        }
        var core = await Dispatcher.UIThread.InvokeAsync(() => Application.Current.DataContext as CoreViewModel);
        if (core is null)
        {
            return;
        }
        UIHelper.CloseMenus(vm);
        await SourceOpener.OpenAsync(mainWindow, core, file).ConfigureAwait(false);
    }

    public async Task<string?> SelectFile()
    {
        var files = await SelectIStorageFiles(allowMultiple: false).ConfigureAwait(false);
        return files.Count >= 1 ? files[0].Path.LocalPath : null;
    }

    /// <summary>Asks the user for an ICC profile; null when the picker is cancelled.</summary>
    public async Task<string?> SelectIccProfile()
    {
        try
        {
            var provider = GetStorageProvider();
            if (provider is null)
            {
                return null;
            }

            var options = new FilePickerOpenOptions
            {
                Title = $"{TranslationManager.Translation.Browse} - PicView",
                AllowMultiple = false,
                FileTypeFilter = [GetFilePickerFileTypes.IccProfileFileType]
            };

            var files = await ExecuteOnUIThread(() => provider.OpenFilePickerAsync(options)).ConfigureAwait(false);
            return files is { Count: > 0 } ? files[0].Path.LocalPath : null;
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(FilePickerService), nameof(SelectIccProfile), e);
        }

        return null;
    }

    /// <summary>Asks the user for one or more files; empty when the picker is cancelled.</summary>
    public async Task<IReadOnlyList<string>> SelectFiles()
    {
        var files = await SelectIStorageFiles(allowMultiple: true).ConfigureAwait(false);
        if (files.Count == 0)
        {
            return [];
        }

        var paths = new string[files.Count];
        for (var i = 0; i < files.Count; i++)
        {
            paths[i] = files[i].Path.LocalPath;
        }
        return paths;
    }

    private async Task<IReadOnlyList<IStorageFile>> SelectIStorageFiles(bool allowMultiple)
    {
        try
        {
            var provider = GetStorageProvider();
            if (provider is null) return [];

            var options = new FilePickerOpenOptions
            {
                Title = $"{TranslationManager.Translation.OpenFileDialog} - PicView",
                AllowMultiple = allowMultiple,
                FileTypeFilter = [
                    GetFilePickerFileTypes.AllFileType,
                    FilePickerFileTypes.ImageAll,
                    GetFilePickerFileTypes.JpegFileType,
                    GetFilePickerFileTypes.PngFileType,
                    GetFilePickerFileTypes.GifFileType,
                    GetFilePickerFileTypes.BmpFileType,
                    GetFilePickerFileTypes.WebpFileType,
                    GetFilePickerFileTypes.TiffFileType,
                    GetFilePickerFileTypes.AvifFileType,
                    GetFilePickerFileTypes.HeicFileType,
                    GetFilePickerFileTypes.HeifFileType,
                    GetFilePickerFileTypes.SvgFileType,
                    GetFilePickerFileTypes.ArchiveFileType]
            };

            var files = await ExecuteOnUIThread(() => provider.OpenFilePickerAsync(options)).ConfigureAwait(false);
            return files ?? [];
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(FilePickerService), nameof(SelectIStorageFiles), e);
        }

        return [];
    }

    /// <inheritdoc />
    public Task<string?> PickSavePathAsync(string? suggestedName, string? ext = null) =>
        PickFileForSavingAsync(suggestedName, ext);

    public async Task<string?> PickFileForSavingAsync(string? fileName, string? ext = null)
    {
        try
        {
            var provider = GetStorageProvider();
            if (provider is null)
            {
                return null;
            }
        
            var suggestedFileName = GetSuggestedFileName(fileName, ext);

            var options = new FilePickerSaveOptions
            {
                Title = StringExtensions.CombineWithAppName(TranslationManager.Translation.SaveAs),
                FileTypeChoices = [
                    FilePickerFileTypes.ImageAll,
                    GetFilePickerFileTypes.JpegFileType,
                    GetFilePickerFileTypes.PngFileType,
                    GetFilePickerFileTypes.GifFileType,
                    GetFilePickerFileTypes.BmpFileType,
                    GetFilePickerFileTypes.WebpFileType,
                    GetFilePickerFileTypes.TiffFileType,
                    GetFilePickerFileTypes.AvifFileType,
                    GetFilePickerFileTypes.HeicFileType,
                    GetFilePickerFileTypes.HeifFileType,
                    GetFilePickerFileTypes.SvgFileType],
                SuggestedFileName = suggestedFileName,
                SuggestedStartLocation = await provider.TryGetFolderFromPathAsync(fileName ?? string.Empty).ConfigureAwait(false)
            };
            
            var file = await ExecuteOnUIThread(() => provider.SaveFilePickerAsync(options)).ConfigureAwait(false);
            return file?.Path.LocalPath;
        }
        catch (Exception e)
        {
            #if DEBUG
            Console.WriteLine(e);
            #endif
            return null;
        }
    }

    public async Task<string> SelectDirectory()
    {
        var provider = GetStorageProvider();
        if (provider is null) return string.Empty;

        var options = new FolderPickerOpenOptions
        {
            Title = StringExtensions.CombineWithAppName(TranslationManager.Translation.Folder),
            AllowMultiple = false
        };
        
        var directories = await ExecuteOnUIThread(() => provider.OpenFolderPickerAsync(options)).ConfigureAwait(false);
        
        if (directories is null || directories.Count <= 0)
        {
            return string.Empty;
        }
        
        return directories[0].Path.LocalPath;
    }
    
    private IStorageProvider? GetStorageProvider()
    {
        if (storageProvider is not null)
        {
            return storageProvider;
        }

        if (Application.Current.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow.StorageProvider: { } provider })
        {
            return provider;
        }
        DebugHelper.LogDebug(nameof(FilePickerService), nameof(GetStorageProvider), "Missing StorageProvider instance.");
        return null;
    }
    
    private static string GetSuggestedFileName(string? fileName, string? ext)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return Path.GetRandomFileName();
        }
        
        return string.IsNullOrWhiteSpace(ext) 
            ? Path.GetFileName(fileName) 
            : Path.GetFileName(Path.ChangeExtension(fileName, ext));
    }
    
    private static async Task<T> ExecuteOnUIThread<T>(Func<Task<T>> action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            return await action().ConfigureAwait(false);
        }
        return await Dispatcher.UIThread.InvokeAsync(action).ConfigureAwait(false);
    }
}
