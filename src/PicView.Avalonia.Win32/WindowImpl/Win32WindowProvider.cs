using Avalonia.Controls;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Printing;
using PicView.Avalonia.Views.Main;
using PicView.Avalonia.Win32.PlatformUpdate;
using PicView.Avalonia.Win32.Views;
using PicView.Avalonia.Win32.Printing;
using PicView.Core.Update;
using PicView.Core.ViewModels;
using PicView.Core.Config;

namespace PicView.Avalonia.Win32.WindowImpl;

public class Win32WindowProvider : IWindowProvider
{
    public MainWindow CreateMainWindow(TabViewModel? firstTab = null, WindowSettings? windowSettings = null) => new WinMainWindow(firstTab, windowSettings);

    public IWindowModeAdapter CreateWindowModeAdapter() => new Win32WindowModeAdapter();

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

    public ISystemPrinters CreateSystemPrinters() => new Win32Printers();

    public async Task HandlePlatformUpdate(UpdateInfo updateInfo, string tempPath) =>
        await WinUpdateHelper.HandleWindowsUpdate(updateInfo, tempPath).ConfigureAwait(false);
}
