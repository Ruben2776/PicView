using Avalonia.Controls;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Linux.PlatformUpdate;
using PicView.Avalonia.Linux.Printing;
using PicView.Avalonia.Linux.Views;
using PicView.Avalonia.Printing;
using PicView.Avalonia.Views.Main;
using PicView.Core.Config;
using PicView.Core.Update;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Linux.WindowImpl;

public class LinuxWindowProvider : IWindowProvider
{
    public MainWindow CreateMainWindow(TabViewModel? firstTab = null, WindowSettings? windowSettings = null) => new LinuxMainWindow(firstTab, windowSettings);

    public IWindowModeAdapter CreateWindowModeAdapter() => new LinuxWindowModeAdapter();

    public Window CreateAboutWindow() => new AboutWindow();

    public Window CreateBatchResizeWindow() => new BatchResizeWindow();
    
    public Window CreateFileAssociationsWindow() => new FileAssociationWindow();


    public Window CreateCropWindow(MainWindowViewModel vm) => new CropWindow(vm);

    public Window CreateEffectsWindow(MainWindowViewModel vm) => new EffectsWindow(vm);

    public Window CreateImageInfoWindow(MainWindowViewModel vm) => new ImageInfoWindow(vm);

    public Window CreateKeybindingsWindow() => new KeybindingsWindow();

    public Window CreateSettingsWindow(SettingsWindowConfig config) => new SettingsWindow(config);

    public Window CreateSingleImageResizeWindow(MainWindowViewModel vm) => new SingleImageResizeWindow(vm);

    public Window CreatePrintPreviewWindow() => new PrintPreviewWindow();

    public ISystemPrinters CreateSystemPrinters() => new LinuxPrinters();

    public async Task HandlePlatformUpdate(UpdateInfo updateInfo, string tempPath)
    {
        await LinuxUpdateHelper.HandleLinuxUpdate(updateInfo, tempPath).ConfigureAwait(false);
    }
}
