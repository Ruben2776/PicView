using Avalonia;
using Avalonia.Threading;
using PicView.Avalonia.Animations;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Navigation;
using PicView.Avalonia.UI;
using PicView.Avalonia.Views.UC.PopUps;
using PicView.Core.DebugTools;
using PicView.Core.FileHandling;
using PicView.Core.IPlatform;
using PicView.Core.Localization;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.FileSystem;

public static class FileManager
{
    /// <summary>
    /// Deletes a specified file with an optional confirmation dialog based on the recycle flag.
    /// </summary>
    /// <param name="recycle">A flag indicating whether to recycle the file (if true) or delete it permanently (if false).</param>
    /// <param name="path">The fully qualified path to the file to be deleted.</param>
    /// <param name="platformService">The platform-specific service responsible for performing the file deletion operation.</param>
    /// <param name="mainWindow">The main window of the application.</param>
    public static async Task DeleteFileWithOptionalDialog(bool recycle, string path,
        IPlatformSpecificService platformService, MainWindow mainWindow)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            // Without a recycle bin the file would be gone for good, so treat it as a permanent deletion
            if (recycle && !platformService.CanMoveToRecycleBin(path))
            {
                recycle = false;
            }

            if (recycle && Settings.UIProperties.ShowRecycleConfirmation ||
                !recycle && Settings.UIProperties.ShowPermanentDeletionConfirmation)
            {
               await Dispatcher.UIThread.InvokeAsync(ShowDeleteDialog);
            }
            else
            {
                await DeleteAndReportAsync(recycle, path, platformService, mainWindow).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(FileManager), nameof(DeleteFileWithOptionalDialog), ex);
        }

        return;

        void ShowDeleteDialog()
        {
            var prompt = recycle
                ? TranslationManager.Translation.DeleteFile
                : TranslationManager.Translation.DeleteFilePermanently;
            // The dialog deletes on Confirm, and reports it as a deletion without the dialog would
            var deleteDialog = new DeleteDialog(prompt, path, recycle,
                () => DeleteAndReportAsync(recycle, path, platformService, mainWindow));
            mainWindow.UIHelper.GetMainView.MainPanel.Children.Add(deleteDialog);
        }
    }

    /// <summary>
    /// Deletes <paramref name="path"/> and says so in a tooltip, or that it failed.
    /// </summary>
    private static async Task DeleteAndReportAsync(bool recycle, string path,
        IPlatformSpecificService platformService, MainWindow mainWindow)
    {
        try
        {
            var success = await platformService.DeleteFile(path, recycle).ConfigureAwait(false);

            if (success)
            {
                var msg = recycle
                    ? TranslationManager.Translation.SentFileToRecycleBin
                    : TranslationManager.Translation.DeletedFile;
                TooltipHelper.ShowTooltipMessage(mainWindow.ViewModel!, msg + Environment.NewLine +
                    LeftToRightText.Isolate(Path.GetFileName(path)));
            }
            else if (File.Exists(path))
            {
                TooltipHelper.ShowTooltipMessage(mainWindow.ViewModel!, TranslationManager.Translation.UnexpectedError, true);
            }
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(FileManager), nameof(DeleteAndReportAsync), ex);
            TooltipHelper.ShowTooltipMessage(mainWindow.ViewModel!, TranslationManager.Translation.UnexpectedError, true);
        }
    }

    /// <summary>
    /// Displays the properties of a specified file using the platform-specific service.
    /// </summary>
    /// <param name="path">The fully qualified path to the file whose properties need to be displayed.</param>
    public static void ShowFileProperties(string path)
    {
        var core = Dispatcher.UIThread.Invoke(() => Application.Current.DataContext as CoreViewModel);
        if (core is null)
        {
            return;
        }
        try
        {
            core.PlatformService.ShowFileProperties(path);
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(FileManager), nameof(ShowFileProperties), ex);
        }
    }

    /// <summary>
    /// Locates the specified file or directory on the disk by highlighting it in the native file explorer.
    /// </summary>
    /// <param name="path">The path of the file or directory to be located on the disk.</param>
    public static async Task LocateOnDisk(string path)
    {
        if (Application.Current.DataContext is not CoreViewModel core)
        {
            return;
        }

        try
        {
            await Task.Run(() => core.PlatformService.LocateOnDisk(path)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(FileManager), nameof(LocateOnDisk), ex);
        }
    }

    /// <summary>
    /// Opens the file located at the specified path with an application chosen by the user.
    /// </summary>
    /// <param name="path">The full file path of the file to be opened.</param>
    public static async Task OpenWith(string path)
    {
        if (Application.Current.DataContext is not CoreViewModel core)
        {
            return;
        }
        try
        {
            await Task.Run(() => core.PlatformService!.OpenWith(path)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(FileManager), nameof(OpenWith), ex);
        }
    }

    /// <summary>
    /// Duplicates a file and loads it into the active tab if it matches the current file.
    /// </summary>
    public static async Task DuplicateFileAsync(string? sourcePath, string? currentActiveFilePath, MainWindowViewModel vm, MainWindow? mainWindow)
    {
        var targetPath = string.IsNullOrWhiteSpace(sourcePath) ? currentActiveFilePath : sourcePath;

        if (string.IsNullOrWhiteSpace(targetPath))
        {
            return;
        }

        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        using var busy = tab.ClaimBusy();
        try
        {
            if (string.Equals(targetPath, currentActiveFilePath, StringComparison.Ordinal))
            {
                var duplicatedPath = await FileHelper.DuplicateAndReturnFileNameAsync(targetPath).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(duplicatedPath) && File.Exists(duplicatedPath))
                {
                    _ = AnimationsHelper.CopyAnimation(mainWindow);
                    if (mainWindow is null)
                    {
                        await tab.Load.LoadAsync(duplicatedPath).ConfigureAwait(false);
                    }
                    else
                    {
                        await SourceOpener.OpenAsync(mainWindow, vm.Core, duplicatedPath, tab: tab).ConfigureAwait(false);
                    }
                }
            }
            else
            {
                var duplicatedPath = await FileHelper.DuplicateAndReturnFileNameAsync(targetPath).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(duplicatedPath))
                {
                    await AnimationsHelper.CopyAnimation(mainWindow).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(FileManager), nameof(DuplicateFileAsync), ex);
            TooltipHelper.ShowTooltipMessage(vm, TranslationManager.Translation?.UnexpectedError);
        }
    }
}
