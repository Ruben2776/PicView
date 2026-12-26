using Avalonia.Controls;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.FileSystem;
using PicView.Avalonia.Input;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Printing;
using PicView.Avalonia.UI;
using PicView.Avalonia.Views.Components;
using PicView.Avalonia.Views.Main;
using PicView.Core.Config;
using PicView.Core.DebugTools;
using PicView.Core.Extensions;
using PicView.Core.FileAssociations;
using PicView.Core.ImageEffects;
using PicView.Core.IPlatform;
using PicView.Core.Localization;
using PicView.Core.Printing;
using PicView.Core.Sizing;
using PicView.Core.ToolWindows;
using PicView.Core.Update;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Services;

/// <summary>
/// Opens a Main Window's Tool Windows, which belong to it, and the App Windows, which belong to the whole app.
/// </summary>
/// <param name="mainWindow">The Main Window whose Tool Windows this opens.</param>
public class WindowInitializer(IWindowProvider provider, MainWindow mainWindow) : IPlatformSpecificUpdate
{
    private readonly SecondaryWindowOpener _toolWindows = new(() => mainWindow, provider, () => mainWindow);

    /// <summary>
    /// Shows this Main Window's Tool Windows that have a Tool Window State: Windowed, Floating or Docked.
    /// </summary>
    public ToolWindows ToolWindows => field ??= new ToolWindows(mainWindow, _toolWindows);

    /// <summary>
    /// Opens the App Windows, shared by every Main Window. A window opened outside the lifecycle, as in some tests,
    /// opens them as its own.
    /// </summary>
    private SecondaryWindowOpener AppWindows => mainWindow.Lifecycle?.AppWindows ?? _toolWindows;

    /// <summary>
    /// Opens Batch Resize, the Tool Window that belongs to the whole app. A window opened outside the lifecycle opens
    /// it as its own.
    /// </summary>
    private SecondaryWindowOpener BatchResizeWindows => mainWindow.Lifecycle?.AppToolWindows ?? _toolWindows;

    /// <summary>
    /// The Tool Window this main window opened most recently that is still open, else the newest App Window.
    /// </summary>
    public Window? NewestOpenWindow =>
        _toolWindows.NewestOpenWindow ?? BatchResizeWindows.NewestOpenWindow ?? AppWindows.NewestOpenWindow;

    /// <summary>
    /// Closes this window's Tool Windows, as it closes.
    /// </summary>
    public void CloseToolWindows()
    {
        _toolWindows.CloseAll();
        ToolWindows.CloseDocked();
    }

    public async Task HandlePlatformUpdate(UpdateInfo updateInfo, string tempPath)
    {
        await provider.HandlePlatformUpdate(updateInfo, tempPath).ConfigureAwait(false);
    }

    public void ShowAboutWindow()
    {
        if (CurrentCore() is not { } core)
        {
            return;
        }

        core.AboutView ??= new AboutViewModel(this);
        _ = AppWindows.OpenAsync(SecondaryWindowKind.About, new SecondaryWindowSpec(
            factory => factory.CreateAboutWindow())
        {
            Title = AboutTitle(),
            Placement = new SecondaryWindowPlacement.CenterScreen(),
            Configure = window => window.DataContext = core
        });
    }

    /// <summary>
    /// The About window's title, combined with the app name unless the language already names it.
    /// </summary>
    private static string AboutTitle()
    {
        var language = Settings.UIProperties?.UserLanguage;
        if (language?.StartsWith("ja", StringComparison.OrdinalIgnoreCase) is true ||
            language?.StartsWith("vi", StringComparison.OrdinalIgnoreCase) is true)
        {
            // Japanese and Vietnamese already contain PicView in translation
            return TranslationManager.Translation.About ?? string.Empty;
        }

        return StringExtensions.CombineWithAppName(TranslationManager.Translation.About);
    }

    // Docked, Image Info has no splitter. It takes the Unused Space beside the image, down to the least width of its
    // window. Beside an AutoFit window it is at most wide enough for its two columns, which its rows wrap into from a
    // 960 wide view; with no image to go by it takes that width too, so it keeps its width as the image comes and goes
    internal static readonly DockedWidth ImageInfoDockedWidth = new(
        Preferred: SizeDefaults.DockedAutoFitMaximumWidth,
        Minimum: 400,
        AutoFitMaximum: SizeDefaults.DockedAutoFitMaximumWidth);

    public void ShowImageInfoWindow(MainWindowViewModel vm)
    {
        var infoVm = vm.InfoWindow ??= new ImageInfoWindowViewModel(vm);
        if (infoVm.ImageInfoWindowConfig?.WindowProperties is null)
        {
            infoVm.ImageInfoWindowConfig = new ImageInfoWindowConfig();
            infoVm.ImageInfoWindowConfig.Load();
        }

        const SecondaryWindowKind kind = SecondaryWindowKind.ImageInfo;
        // A map click may have left the location of a photo no longer shown. An open tool keeps what it shows
        if (!ToolWindows.IsOpen(kind))
        {
            vm.Exif?.UpdateGpsValues(null);
        }

        vm.Exif ??= new ExifViewModel(vm.Translation.LanguageChanged);
        var config = infoVm.ImageInfoWindowConfig;

        // The state the menu asks for, while the tool is open
        IDisposable? stateRequests = null;
        _ = ToolWindows.OpenAsync(new ToolWindowSpec(
            kind,
            () => new ImageInfoView
            {
                CloseRequested = () => _ = ToolWindows.CloseAsync(kind)
            },
            provider => provider.CreateImageInfoWindow(vm),
            config.WindowProperties!,
            config.SaveAsync)
        {
            Title = StringExtensions.CombineWithAppName(TranslationManager.Translation.ImageInfo),
            DataContext = vm,
            DockedWidth = ImageInfoDockedWidth,
            OnStateChanged = state => infoVm.State.Value = state,
            OnDockableEdgesChanged = (left, right) =>
            {
                infoVm.CanDockLeft.Value = left;
                infoVm.CanDockRight.Value = right;
            },
            OnOpened = _ =>
            {
                // Not once it has closed again, which would leave nothing to dispose it
                stateRequests = ToolWindows.IsOpen(kind) ? FollowStateRequests(kind, infoVm.State) : null;
                return Task.CompletedTask;
            },
            OnClosing = _ =>
            {
                stateRequests?.Dispose();
                vm.Exif?.Dispose();
                vm.Exif = null;
                vm.InfoWindow?.Dispose();
                vm.InfoWindow = null;
                return Task.CompletedTask;
            }
        });
    }

    public void ShowKeybindingsWindow()
    {
        if (CurrentCore() is not { } core)
        {
            return;
        }

        // Opening it is an explicit demand, which may publish the settings before the first image (ADR-0034)
        core.AppSettings.Activate();
        if (core.Keybindings is null)
        {
            core.Keybindings = new KeybindingsViewModel();
            Keymaps.Load(core.PlatformService);
        }

        if (core.Keybindings.WindowConfig?.WindowProperties is null)
        {
            core.Keybindings.WindowConfig = new KeybindingWindowConfig();
            core.Keybindings.WindowConfig.Load();
        }

        var config = core.Keybindings.WindowConfig;
        _ = AppWindows.OpenAsync(SecondaryWindowKind.Keybindings, new SecondaryWindowSpec(
            factory => factory.CreateKeybindingsWindow())
        {
            Title = StringExtensions.CombineWithAppName(TranslationManager.Translation.ApplicationShortcuts),
            Placement = new SecondaryWindowPlacement.Remembered(config.WindowProperties!, config.SaveAsync),
            // It records keys, Escape among them
            CloseOnEscape = false,
            Configure = window => window.DataContext = core
        });
    }

    /// <summary>
    /// Opens the Settings window at one of its pages.
    /// </summary>
    private async Task ShowSettingsWindow(SettingsCategory category)
    {
        await ShowSettingsWindow().ConfigureAwait(false);
        // After the window has gone back to the page it was closed on
        await Dispatcher.UIThread.InvokeAsync(
            () => CurrentCore()?.SettingsViewModel?.NavigateToCategoryCommand.Execute(category),
            DispatcherPriority.Background);
    }

    public async ValueTask ShowSettingsWindow()
    {
        if (CurrentCore() is not { } core)
        {
            return;
        }

        if (core.SettingsViewModel is null)
        {
            // Opening it is an explicit demand, which may publish the settings before the first image (ADR-0034)
            core.SettingsViewModel = new SettingsViewModel(core.Translation, core.AppSettings.Activate());
            core.SettingsViewModel.Initialize(new ThemeService(core.MainWindows), new LanguageService(),
                new ImageSettingsService(core.MainWindows));
        }

        if (core.SettingsViewModel.SettingsWindowConfig is null)
        {
            core.SettingsViewModel.SettingsWindowConfig = new SettingsWindowConfig();
            core.SettingsViewModel.SettingsWindowConfig.Load();
        }

        var config = core.SettingsViewModel.SettingsWindowConfig;
        await AppWindows.OpenAsync(SecondaryWindowKind.Settings, new SecondaryWindowSpec(
            factory => factory.CreateSettingsWindow(config))
        {
            Title = StringExtensions.CombineWithAppName(TranslationManager.Translation.Settings),
            Placement = new SecondaryWindowPlacement.Remembered(config.WindowProperties!, config.SaveAsync),
            Configure = window => window.DataContext = core,
            OnClosing = window =>
            {
                window.Hide();
                config.WindowProperties!.LastTab = core.SettingsViewModel.GetLastTabId();
                config.WindowProperties.ScrollOffset = core.SettingsViewModel.ScrollOffset;
                return Task.CompletedTask;
            }
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// Follows the preference only while this crop is on screen. Closing the tool hides it for the rest of this crop
    /// and leaves the preference alone; turning the preference on again shows it. Unloading the surface (including a
    /// tab switch) leaves the preference alone.
    /// </summary>
    internal IDisposable FollowCropWindow(TabViewModel tab, CropViewModel crop)
    {
        const SecondaryWindowKind kind = SecondaryWindowKind.Crop;
        // A crop is asked for, so the settings may be published for it
        var settings = tab.ParentWindowContext.AppSettings.Activate();
        settings.InitializeExtraSettings();
        var attached = true;
        // Turning the preference on again brings back a tool closed during this crop. Skips the current value, so a
        // tab switch back to this crop keeps it closed
        var reopen = settings.ShowCropWindow.Skip(1).Where(show => show).Subscribe(crop,
            static (_, crop) => crop.WindowClosed.Value = false,
            DebugHelper.LogError<CropViewModel>(nameof(WindowInitializer), nameof(FollowCropWindow)));
        var visibility = settings.ShowCropWindow
            .CombineLatest(crop.WindowClosed, (show, closed) => show && !closed)
            .DistinctUntilChanged()
            .Subscribe(show =>
            {
                if (show)
                {
                    Open();
                }
                else
                {
                    Hide();
                }
            }, DebugHelper.LogError(nameof(WindowInitializer), nameof(FollowCropWindow)));

        return Disposable.Create(() =>
        {
            attached = false;
            reopen.Dispose();
            visibility.Dispose();
            Hide();
        });

        void Hide()
        {
            if (ReferenceEquals(ToolWindows.ViewOf(kind)?.DataContext, tab))
            {
                _ = ToolWindows.CloseAsync(kind);
            }
        }

        void Open()
        {
            var config = new CropWindowConfig();
            config.Load();
            IDisposable? stateRequests = null;
            _ = ToolWindows.OpenAsync(new ToolWindowSpec(kind, () => new CropView(),
                factory => factory.CreateCropWindow(tab.ParentWindowContext), config.WindowProperties!, config.SaveAsync)
            {
                Title = StringExtensions.CombineWithAppName(TranslationManager.Translation.Crop),
                WindowedOwner = WindowOwner.MainWindowExceptMacOS,
                CanResize = false,
                // It opens by itself as a crop starts, so the Main Window keeps the crop's keys
                ShowActivated = false,
                DataContext = tab,
                OnStateChanged = state => crop.State.Value = state,
                OnDockableEdgesChanged = (left, right) =>
                {
                    crop.CanDockLeft.Value = left;
                    crop.CanDockRight.Value = right;
                },
                OnOpened = view =>
                {
                    if (attached && ReferenceEquals(ToolWindows.ViewOf(kind), view))
                    {
                        stateRequests = FollowStateRequests(kind, crop.State);
                    }
                    return Task.CompletedTask;
                },
                OnClosing = _ =>
                {
                    stateRequests?.Dispose();
                    // A Main Window is hidden before its tools close during shutdown.
                    if (attached && mainWindow.IsVisible && ReferenceEquals(tab.Crop, crop))
                    {
                        crop.WindowClosed.Value = true;
                    }
                    return Task.CompletedTask;
                }
            });
        }
    }

    public async Task ShowEffectsWindow()
    {
        if (mainWindow.ViewModel is not { } vm)
        {
            return;
        }

        var effects = vm.Effects ??= new EffectsViewModel(
            vm.WindowTabs.ActiveTab.Select(tab => tab.FileInfo.AsObservable()).Switch(),
            ImageEffectsHelper.ApplyEffects);
        if (effects.WindowConfig is null)
        {
            effects.WindowConfig = new EffectsWindowConfig();
            effects.WindowConfig.Load();
        }

        IDisposable? stateRequests = null;
        var config = effects.WindowConfig;
        await ToolWindows.OpenAsync(new ToolWindowSpec(
            SecondaryWindowKind.Effects,
            () => new EffectsView
            {
                CloseRequested = () => _ = ToolWindows.CloseAsync(SecondaryWindowKind.Effects)
            },
            factory => factory.CreateEffectsWindow(vm),
            config.WindowProperties!,
            config.SaveAsync)
        {
            Title = StringExtensions.CombineWithAppName(TranslationManager.Translation.Effects),
            WindowedOwner = WindowOwner.MainWindowExceptMacOS,
            CanResize = false,
            DataContext = vm,
            OnStateChanged = state => effects.State.Value = state,
            OnDockableEdgesChanged = (left, right) =>
            {
                effects.CanDockLeft.Value = left;
                effects.CanDockRight.Value = right;
            },
            OnOpened = _ =>
            {
                stateRequests = ToolWindows.IsOpen(SecondaryWindowKind.Effects)
                    ? FollowStateRequests(SecondaryWindowKind.Effects, effects.State)
                    : null;
                return Task.CompletedTask;
            },
            OnClosing = view =>
            {
                stateRequests?.Dispose();
                ((EffectsView)view).Teardown();
                return Task.CompletedTask;
            }
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// Shows the Resize tool. To convert, it is set not to resize and Convert To is pulsed, to show where the format is
    /// picked.
    /// </summary>
    public async ValueTask ShowSingleImageResizeWindow(bool toConvert = false)
    {
        if (mainWindow.ViewModel is not { } vm)
        {
            return;
        }

        // Made for the time the tool is open. It follows the tab on the UI thread, as an image is shown on any thread
        var resizeVm = vm.ResizeImageViewModel ??= new ResizeImageViewModel(
            vm.WindowTabs.ActiveTabShown.ObserveOnUIThreadDispatcher(),
            vm.EffectsRenderChanged,
            vm.Core.Writer,
            FilePicker.PickFileForSavingAsync,
            message => TooltipHelper.ShowTooltipMessage(vm, message, true),
            () => _ = ToolWindows.CloseAsync(SecondaryWindowKind.SingleImageResize));
        if (toConvert)
        {
            resizeVm.IsNoResize.Value = true;
        }

        // The state the menu asks for, while the tool is open
        IDisposable? stateRequests = null;

        var config = new ResizeWindowConfig();
        config.Load();
        await ToolWindows.OpenAsync(new ToolWindowSpec(
            SecondaryWindowKind.SingleImageResize,
            () => new SingleImageResizeView
            {
                CloseRequested = () => _ = ToolWindows.CloseAsync(SecondaryWindowKind.SingleImageResize)
            },
            provider => provider.CreateSingleImageResizeWindow(vm),
            config.WindowProperties!,
            config.SaveAsync)
        {
            Title = StringExtensions.CombineWithAppName(TranslationManager.Translation.Resize),
            WindowedOwner = WindowOwner.MainWindowExceptMacOS,
            CanResize = false,
            DataContext = vm,
            OnStateChanged = state => resizeVm.State.Value = state,
            OnDockableEdgesChanged = (left, right) =>
            {
                resizeVm.CanDockLeft.Value = left;
                resizeVm.CanDockRight.Value = right;
            },
            OnOpened = _ =>
            {
                // Not once it has closed again, which would leave nothing to dispose it
                stateRequests = ToolWindows.IsOpen(SecondaryWindowKind.SingleImageResize)
                    ? FollowStateRequests(SecondaryWindowKind.SingleImageResize, resizeVm.State)
                    : null;
                return Task.CompletedTask;
            },
            OnClosing = view =>
            {
                stateRequests?.Dispose();
                ((SingleImageResizeView)view).Teardown();
                resizeVm.Dispose();
                vm.ResizeImageViewModel = null;
                return Task.CompletedTask;
            }
        }).ConfigureAwait(true);

        if (toConvert && ToolWindows.ViewOf(SecondaryWindowKind.SingleImageResize) is SingleImageResizeView view)
        {
            view.PulseConversion();
        }
    }

    // Moves the open tool of this kind each time its menu asks for another state, until disposed. Once the menu has
    // closed, since the change moves the menu's own view to another window. The state the tool is already in is the
    // tool reporting a move, not a request: moving to it later would undo a move made since, whose own report would
    // then undo that one, without end
    private IDisposable FollowStateRequests(SecondaryWindowKind kind, BindableReactiveProperty<ToolWindowState> state) =>
        state.Skip(1).Subscribe((Self: this, Kind: kind, State: state),
            static (requested, s) =>
            {
                if (s.Self.StateOf(s.Kind) != requested)
                {
                    Dispatcher.UIThread.Post(() => _ = s.Self.MoveToolAsync(s.Kind, s.State, requested));
                }
            },
            DebugHelper.LogError<(WindowInitializer Self, SecondaryWindowKind Kind,
                BindableReactiveProperty<ToolWindowState> State)>(
                nameof(WindowInitializer), nameof(FollowStateRequests)));

    // A state the tool cannot take, as a side another Tool Window holds, leaves it where it is, and the menu shows
    // that again
    private async Task MoveToolAsync(SecondaryWindowKind kind, BindableReactiveProperty<ToolWindowState> state,
        ToolWindowState requested)
    {
        var (mode, edge) = ToolWindowDocking.ModeOf(requested);
        if (await ToolWindows.ChangeStateAsync(kind, mode, edge).ConfigureAwait(true) ||
            StateOf(kind) is not { } actual)
        {
            return;
        }

        state.Value = actual;
    }

    // The state the open tool of this kind is in, as its menu shows it, or null when it is not open
    private ToolWindowState? StateOf(SecondaryWindowKind kind) =>
        ToolWindows.ModeOf(kind) is { } mode
            ? ToolWindowDocking.StateOf(mode, ToolWindows.EdgeOf(kind) ?? default)
            : null;

    public async ValueTask ShowBatchResizeWindow()
    {
        if (CurrentCore() is not { } core)
        {
            return;
        }

        var windows = BatchResizeWindows;
        if (windows.IsOpen(SecondaryWindowKind.BatchResize))
        {
            // Brought to the front, keeping the files and settings it is editing. This spec never creates a window, so
            // its title and placement are not used.
            await windows.OpenAsync(SecondaryWindowKind.BatchResize, new SecondaryWindowSpec(_ => null)
            {
                Title = "",
                Placement = new SecondaryWindowPlacement.CenterScreen()
            }).ConfigureAwait(false);
            return;
        }

        var config = new BatchResizeWindowConfig();
        config.Load();
        // CurrentCore found this Main Window's view model above
        var opener = (MainWindowViewModel)mainWindow.DataContext!;
        // Listed as a tab lists the directory it is pointed at (ADR-0053)
        var batch = new BatchResizeViewModel(FilePicker.SelectDirectory, FilePicker.SelectFiles,
            file => ListForBatchResizeAsync(core, file),
            core.PlatformService.LocateOnDisk,
            config.WindowProperties ?? new BatchResizeWindowConfig.BatchResizeWindowProperties());
        // The files around what this Main Window shows, which come while the window opens: listing them may wait on
        // the file manager
        var prefilling = opener.WindowTabs.ActiveTab.CurrentValue is { } tab
            ? batch.PrefillAsync(tab.FileInfo?.CurrentValue, tab.Model.PixelWidth, tab.Model.PixelHeight)
            : Task.CompletedTask;

        core.BatchResize = batch;
        await windows.OpenAsync(SecondaryWindowKind.BatchResize, new SecondaryWindowSpec(
            factory => factory.CreateBatchResizeWindow())
        {
            Title = StringExtensions.CombineWithAppName(TranslationManager.Translation.BatchResize),
            Placement = new SecondaryWindowPlacement.Remembered(config.WindowProperties!, config.SaveAsync),
            Configure = window =>
            {
                window.DataContext = core;
                // After its opener lets go of it, so the last window to close runs App Shutdown
                window.Closed += async (_, _) =>
                {
                    if (mainWindow.Lifecycle is { } lifecycle)
                    {
                        await lifecycle.ShutdownIfNothingIsOpenAsync().ConfigureAwait(true);
                    }
                };
            },
            OnClosing = _ =>
            {
                batch.RememberSettings();
                batch.Dispose();
                if (core.BatchResize == batch)
                {
                    core.BatchResize = null;
                }

                return Task.CompletedTask;
            }
        }).ConfigureAwait(false);
        await prefilling.ConfigureAwait(false);
    }

    // The files around a file, or those of a folder, listed as a tab lists them and off the window's thread, since the
    // file manager may be asked
    private static async ValueTask<IReadOnlyList<FileInfo>> ListForBatchResizeAsync(CoreViewModel core, FileInfo file)
    {
        var listing = core.DirectoryListing;
        var listed = await Task.Run(() => (Directory.Exists(file.FullName)
                ? listing.FolderAsync(file.FullName, PicView.Core.FileSorting.ListingReuse.Any, CancellationToken.None)
                : listing.AroundAsync(file, null, PicView.Core.FileSorting.ListingReuse.Any, CancellationToken.None)).AsTask())
            .ConfigureAwait(false);
        return listed.Files;
    }

    public void ShowFileAssociationsWindow()
    {
        if (CurrentCore() is not { } core)
        {
            return;
        }

        core.PlatformService?.InitiateFileAssociationService();
        if (!FileAssociationManager.IsAvailable)
        {
            // Its settings page says what is missing
            _ = ShowSettingsWindow(SettingsCategory.FileAssociations);
            return;
        }

        // The view model outlives the window, so reopening only creates the window again
        core.AssociationsViewModel ??= new FileAssociationsViewModel(FileAssociationManager.FileTypes);
        _ = AppWindows.OpenAsync(SecondaryWindowKind.FileAssociations, new SecondaryWindowSpec(
            factory => factory.CreateFileAssociationsWindow())
        {
            Title = StringExtensions.CombineWithAppName(TranslationManager.Translation.FileAssociations),
            Placement = new SecondaryWindowPlacement.CenterScreen(),
            Configure = window => window.DataContext = core
        });
    }

    /// <summary>
    /// Opens the Print window on a Print Job of what this Main Window shows. The window shows with its spinner first;
    /// the Print Job then loads off the UI thread.
    /// </summary>
    public async Task ShowPrintWindow(MainWindowViewModel vm)
    {
        // The window opens at its remembered size and place, so this small file is the only thing read before it shows
        var config = new PrintWindowConfig();
        config.Load();

        var preview = new PrintPreviewViewModel { PrintWindowConfig = config };
        await _toolWindows.OpenAsync(SecondaryWindowKind.PrintPreview, new SecondaryWindowSpec(
            factory => factory.CreatePrintPreviewWindow(), WindowOwner.MainWindowExceptMacOS)
        {
            Title = StringExtensions.CombineWithAppName(TranslationManager.Translation.Print),
            Placement = new SecondaryWindowPlacement.Remembered(config.WindowProperties!, config.SaveAsync),
            Configure = window =>
            {
                vm.PrintPreview = preview;
                window.DataContext = vm;
            },
            OnOpened = window =>
            {
                preview.Disposables.Add(PrintJob.Open(vm, preview, provider.CreateSystemPrinters(),
                    new PdfSavePathPicker(window), config.WindowProperties, window.Close));
                return Task.CompletedTask;
            },
            OnClosing = _ =>
            {
                if (preview.PrintSettings.Value is { } ps)
                {
                    RememberedPrintSettings.Remember(ps, config.WindowProperties!);
                }

                preview.Dispose();
                if (vm.PrintPreview == preview)
                {
                    vm.PrintPreview = null;
                }

                return Task.CompletedTask;
            }
        }).ConfigureAwait(false);

        if (vm.PrintPreview != preview)
        {
            // The Print window was open already, with its own Print Job
            preview.Dispose();
        }
    }

    private CoreViewModel? CurrentCore() => (mainWindow.DataContext as MainWindowViewModel)?.Core;
}
