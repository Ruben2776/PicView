using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Threading;
using PicView.Avalonia.Animations;
using PicView.Avalonia.Clipboard;
using PicView.Avalonia.ColorManagement;
using PicView.Avalonia.Crop;
using PicView.Avalonia.DragAndDrop;
using PicView.Avalonia.Input;
using PicView.Avalonia.Interfaces;
using PicView.Avalonia.Printing;
using PicView.Avalonia.Services;
using PicView.Avalonia.StartUp;
using PicView.Avalonia.UI;
using PicView.Avalonia.Views.Gallery;
using PicView.Avalonia.Views.Main;
using PicView.Avalonia.Views.UC.PopUps;
using PicView.Avalonia.WindowBehavior;
using PicView.Core.Config;
using PicView.Core.DebugTools;
using PicView.Core.IPlatform;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using R3;
using R3.Avalonia;
using BottomBar = PicView.Avalonia.Views.Components.BottomBar;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// The main window shared by every platform. It handles its native events and holds its per-window modules, such as
/// its Window Mode, its fitting and its opener of Tool Windows; a platform subclass supplies its
/// <see cref="IWindowProvider"/>.
/// </summary>
public abstract class MainWindow : Window, IMainWindow
{
    /// <summary>
    /// Opens this window's Tool Windows, and the App Windows from it.
    /// </summary>
    public WindowInitializer MainWindowInitializer => field ??= new WindowInitializer(CreateWindowProvider(), this);
    
    /// <summary>
    /// Opened and closes this window, along with every other Main Window.
    /// </summary>
    public MainWindowLifecycle? Lifecycle { get; internal set; }

    public CompositeDisposable Disposables { get; set; } = new();
    /// Flag to prevent window state changes while resizing
    public bool IsChangingWindowState { get; set; }
    public BottomBar? SharedBottomBar { get; set; }
    public MainTitleBar? SharedTitleBar { get; set; }
    public MainView? SharedMainView { get; set; }

    /// <summary>
    /// Holds the main view and this window's Docked Tool Windows around it.
    /// </summary>
    public ToolWindowDock? SharedToolDock { get; set; }
    public AvaloniaRenderingFrameProvider FrameProvider { get; set; }
    public UIControlHelper UIHelper { get; }
    public ClipboardCopyService? ClipboardCopyService { get; internal set; }
    public ClipboardPasteService? ClipboardPasteService { get; private set; }

    /// <summary>
    /// Changes this window's Window Mode.
    /// </summary>
    public WindowModeSwitcher WindowModeSwitcher =>
        field ??= new WindowModeSwitcher(this, CreateWindowProvider().CreateWindowModeAdapter());

    /// <summary>
    /// Turns this window's key presses, mouse buttons and wheel into Actions.
    /// </summary>
    public KeybindRouter KeybindRouter => field ??= new KeybindRouter(this);

    /// <summary>
    /// Fits this window to what its active tab shows.
    /// </summary>
    public WindowFitter WindowFitter => field ??= new WindowFitter(this);

    /// <summary>
    /// Starts this window's Print Jobs, for the Print and Save as PDF Actions.
    /// </summary>
    public PrintJobStarter Printing => field ??= new PrintJobStarter(CreateWindowProvider().CreateSystemPrinters(),
        () => new PdfSavePathPicker(this), PrintJobStarter.ReadRememberedAsync,
        vm => MainWindowInitializer.ShowPrintWindow(vm));

    /// <summary>
    /// This window's Window Mode. Read on the UI thread.
    /// </summary>
    public WindowModeState WindowModeState =>
        (DataContext as MainWindowViewModel)?.WindowModeState.CurrentValue ?? default;

    protected MainWindow()
    {
        UIHelper = new UIControlHelper();
        FrameProvider = new AvaloniaRenderingFrameProvider(GetTopLevel(this));
        OpenPopups.Follow();
        ThemeManager.ApplyBackdrop(this);
        Loaded += OnLoaded;
    }

    private IDisposable? _systemDecorations;

    /// <summary>
    /// The system decorations follow this window's interface from the moment it has its view model, so a window
    /// whose interface is hidden never shows them.
    /// </summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _systemDecorations?.Dispose();
        _systemDecorations = DataContext is MainWindowViewModel vm ? SystemDecorationsFollower.Follow(this, vm) : null;
    }

    /// <summary>
    /// Keeps the window at least as wide as its dock needs for the Docked Tool Windows, and grows a window narrower than
    /// that, since the platform only holds the least width at its next resize. Followed once a Tool Window is first
    /// shown, so a window that never shows one does no work for it.
    /// </summary>
    internal void KeepDockedToolsLeastWidth(double dockLeastWidth)
    {
        var least = Math.Max(SizeDefaults.WindowMinSize, dockLeastWidth);
        MinWidth = least;
        if (WindowState is WindowState.Normal && SizeToContent is SizeToContent.Manual && Bounds.Width > 0 &&
            Bounds.Width < least)
        {
            Width = least;
        }
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        Resized += WindowSizeChanged;
        
        // Shows or hides the buttons that fit the window's width as it is resized
        ClientSizeProperty.Changed.ToObservable()
            .Skip(1)
            .SubscribeOn(FrameProvider)
            .Subscribe(HandleWindowResize, DebugHelper.LogError(nameof(MainWindow), nameof(HandleWindowResize)))
            .AddTo(Disposables);

        Activated += OnActivated;

        PointerExited += (_, _) => { DragAndDropManager.RemoveDragDropView(this); };

        Deactivated += OnDeactivated;

        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        // The cursor goes back on the button whose click resized the window, once the fitter has placed it
        WindowFitter.Placed
            .Subscribe((Self: this, ViewModel: vm),
                static (_, state) => SetCursorOnButton.AfterResize(state.Self, state.ViewModel),
                DebugHelper.LogError<(MainWindow Self, MainWindowViewModel ViewModel)>(
                    nameof(MainWindow), nameof(WindowFitter.Placed)))
            .AddTo(Disposables);

        // Changes the user makes with the operating system's own window controls
        var windowStates = Observable.EveryValueChanged(this, x => x.WindowState, FrameProvider);
        if (WindowModeSwitcher.SkipsInitialNativeState)
        {
            windowStates = windowStates.Skip(1);
        }
        windowStates
            .Subscribe(this, static (state, self) => self.WindowModeSwitcher.OnNativeStateAsync(state),
                DebugHelper.LogError<MainWindow>(nameof(MainWindow), nameof(WindowState)))
            .AddTo(Disposables);

        // Close the editable title bar and the dropdown menu when clicking outside of them
        PointerPressed += (_, _) =>
        {
            if (vm.IsEditableTitlebarOpen.Value && SharedTitleBar is { IsPointerOver: false })
            {
                SharedTitleBar.SharedEditableTitlebar?.CloseTitlebar();
            }

            if (!UIHelper.GetDropDownMenu?.IsPointerOver ?? false)
            {
                vm.TopTitlebarViewModel.CloseDropDownMenu();
            }
        };
        if (UIHelper.GetMainTabControl is { } tabControl)
        {
            tabControl.TabDraggedOut += OnTabDraggedOut;
            tabControl.TabReordered += OnTabReordered;
        }
    }

    #region Platform adapter

    /// <summary>
    /// The largest size the desktop leaves a window, in device-independent pixels, on a platform that tells it apart
    /// from the screen's work area; null elsewhere. A window never opens larger, and an AutoFit window stays inside it.
    /// </summary>
    public virtual Size? UsableArea => null;

    /// <summary>
    /// Whether the desktop moves this window on its own when it changes size, as X11 window managers push a window that
    /// grows back onto the screen. An AutoFit window then stays around where the user put it, not where it was pushed.
    /// Such a desktop also moves the window for PicView, and its position is the old one until the desktop has.
    /// </summary>
    public virtual bool DesktopMovesWindows => false;

    /// <summary>
    /// Creates the provider for this platform's windows.
    /// </summary>
    protected abstract IWindowProvider CreateWindowProvider();

    /// <summary>
    /// Where this platform's window puts its titlebar; null for a window without one.
    /// </summary>
    protected virtual Decorator? TitleBarHost => null;

    /// <summary>
    /// Creates this platform's titlebar of <paramref name="style"/>; null for a window without one.
    /// </summary>
    protected virtual MainTitleBar? CreateTitleBar(TitlebarStyle style) => null;

    /// <summary>
    /// Minimizes the window, which does not change its Window Mode.
    /// </summary>
    public void Minimize() => WindowState = WindowState.Minimized;

    /// <summary>
    /// This window's view model, set once as the window opens. Unlike <see cref="StyledElement.DataContext"/>, it can
    /// be read from any thread.
    /// </summary>
    public MainWindowViewModel? ViewModel { get; internal set; }

    #endregion

    #region Moving tabs

    private void OnTabReordered(object? sender, TabReorderedEventArgs e)
    {
        if (e.Tab is TabViewModel tab && DataContext is MainWindowViewModel vm)
        {
            vm.WindowTabs.Reorder(tab, e.NewIndex);
        }
    }

    private void OnTabDraggedOut(object? sender, TabDraggedOutEventArgs e)
    {
        if (e.Tab is not TabViewModel tab || DataContext is not MainWindowViewModel parentVm)
        {
            return;
        }

        if (Application.Current.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        // Dropped on another main window: move the tab there
        var targetWindow = desktop.Windows
            .OfType<MainWindow>()
            .FirstOrDefault(window => window != this && window.ContainsScreenPoint(e.ScreenPosition));
        if (targetWindow?.DataContext is MainWindowViewModel targetVm)
        {
            parentVm.WindowTabs.MoveTab(tab, targetVm.WindowTabs, e.TargetIndex);
            return;
        }

        if (targetWindow is not null)
        {
            return;
        }

        // Dropped elsewhere: open a new window with the tab, taken out first so this window lets go of its view
        if (Lifecycle is null || !parentVm.WindowTabs.MoveOut(tab))
        {
            return;
        }

        var lifecycle = Lifecycle;
        // Not Width and Height: an AutoFit window follows its content, so it has no explicit size
        var size = ClientSize;
        _ = Task.Run(() => Dispatcher.UIThread.InvokeAsync(async () =>
        {
            await lifecycle.OpenForMovedTabAsync(tab,
                new PixelPoint(e.ScreenPosition.X - 100, e.ScreenPosition.Y - 50), size.Width, size.Height).ConfigureAwait(true);
        }, DispatcherPriority.Send));
    }

    private bool ContainsScreenPoint(PixelPoint screenPosition)
    {
        var clientPoint = this.PointToClient(screenPosition);
        return new Rect(0, 0, ClientSize.Width, ClientSize.Height).Contains(clientPoint);
    }

    #endregion

    private void SetClipboardServices(IPlatformSpecificService? platformService = null, CoreViewModel? core = null)
    {
        core ??= Application.Current.DataContext as CoreViewModel;
        platformService ??= core?.PlatformService;

        ClipboardCopyService = new ClipboardCopyService(
            Clipboard,
            StorageProvider,
            platformService,
            () => _ = AnimationsHelper.CopyAnimation(this));

        ClipboardPasteService = new ClipboardPasteService(
            Clipboard,
            this,
            core);
    }

    public void SetClipboardCopyService(IPlatformSpecificService? platformService = null) =>
        SetClipboardServices(platformService);

    private static void OnDeactivated(object? sender, EventArgs e)
    {
        if (Application.Current.DataContext is not CoreViewModel core)
        {
            return;
        }
        
        core.SharedCache.ForceDisposalQueue();
    }

    private void OnActivated(object? sender, EventArgs e)
    {
        if (Application.Current!.DataContext is not CoreViewModel core || Application.Current.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }
        if (!BecomeActive(core.MainWindows))
        {
            return;
        }

        desktop.MainWindow = this;
    }

    /// <summary>
    /// Makes this window the Active Main Window, as its activation does, unless its lifecycle says it is closing or
    /// closed: the Settings window edits the Active Main Window, and a closed one's settings are disposed (ADR-0038).
    /// A window with no lifecycle becomes active as it is.
    /// </summary>
    /// <returns>Whether this window is now the Active Main Window.</returns>
    internal bool BecomeActive(MainWindowOverviewViewModel mainWindows)
    {
        if (Lifecycle is not null && !Lifecycle.MayBecomeActive(this))
        {
            return false;
        }

        mainWindows.ActiveWindow.Value = DataContext as MainWindowViewModel;
        return true;
    }
    
    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        try
        {
            if (Lifecycle is not null)
            {
                await Lifecycle.CloseAsync(this, closeNatively: false).ConfigureAwait(true);
            }
            base.OnClosing(e);
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(MainWindow), nameof(OnClosing), ex);
            Environment.Exit(1);
        }
    }
    
    protected override void OnClosed(EventArgs e)
    {
        FrameProvider?.Dispose();
        Resized -= WindowSizeChanged;
        Disposables?.Dispose();
        _systemDecorations?.Dispose();
        Loaded -= OnLoaded;
        Activated -= OnActivated;
        Deactivated -= OnDeactivated;
        SharedBottomBar?.Dispose();
        base.OnClosed(e);
    }

    #region Dialog

    /// <summary>
    /// Handles close action based on current application state
    /// </summary>
    public async Task HandleShouldClosing(MainWindowViewModel vm)
    {
        // Handle cropping mode
        if (CropManager.IsCropping(this))
        {
            CropManager.CloseCropControl(vm);
            return;
        }
        
        // Handle window close
        await Dispatcher.UIThread.InvokeAsync(CloseWithOptionalDialog);
    }

    public void CloseWithOptionalDialog()
    {
        if (Settings.UIProperties.ShowConfirmationOnEsc)
        {
            UIHelper.GetMainView?.MainPanel.Children.Add(new CloseDialog());
        }
        else
        {
            Close();
        }
    }

    public bool ContainsFileSearchDialog() =>
        UIHelper.GetMainView.MainPanel.Children.OfType<FileSearchDialog>().Any();
    
    public bool ContainsNavigationDialog() =>
        UIHelper.GetMainView.MainPanel.Children.OfType<NavigationDialog>().Any();
    
    public bool ContainsRenameDialog() =>
        UIHelper.GetMainView.MainPanel.Children.OfType<RenameDialog>().Any();
    
    public bool ContainsQuickEditingDialog() =>
        UIHelper.GetMainView.MainPanel.Children.OfType<QuickEditingDialog>().Any();
    public bool ContainsQuickSettingsDialog() =>
        UIHelper.GetMainView.MainPanel.Children.OfType<QuickSettingsDialog>().Any();
    public bool ContainsFavoriteDialog() =>
        UIHelper.GetMainView.MainPanel.Children.OfType<FavoriteDialog>().Any();

    public void AddFileSearchDialog()
    {
        if (ContainsFileSearchDialog() || UIHelper.GetMainView.DataContext is not MainWindowViewModel vm)
        {
            return;
        }
        
        vm.TopTitlebarViewModel.CloseDropDownMenu();
        UIHelper.GetMainView.MainPanel.Children.Add(new FileSearchDialog());
    }

    public void AddNavigationDialog()
    {
        if (ContainsNavigationDialog() || UIHelper.GetMainView.DataContext is not MainWindowViewModel vm)
        {
            return;
        }
        
        vm.TopTitlebarViewModel.CloseDropDownMenu();
        UIHelper.GetMainView.MainPanel.Children.Add(new NavigationDialog());
    }
    
    public void AddRenameDialog()
    {
        if (ContainsRenameDialog() || UIHelper.GetMainView.DataContext is not MainWindowViewModel vm)
        {
            return;
        }
        
        vm.TopTitlebarViewModel.CloseDropDownMenu();
        UIHelper.GetMainView.MainPanel.Children.Add(new RenameDialog());
    }
    
    public void AddQuickEditingDialog()
    {
        if (ContainsQuickEditingDialog() || UIHelper.GetMainView.DataContext is not MainWindowViewModel vm)
        {
            return;
        }
        
        vm.TopTitlebarViewModel.CloseDropDownMenu();
        UIHelper.GetMainView.MainPanel.Children.Add(new QuickEditingDialog(vm));
    }
    
    public void AddQuickSettingsDialog()
    {
        if (ContainsQuickSettingsDialog() || UIHelper.GetMainView.DataContext is not MainWindowViewModel vm)
        {
            return;
        }
        
        vm.TopTitlebarViewModel.CloseDropDownMenu();
        UIHelper.GetMainView.MainPanel.Children.Add(new QuickSettingsDialog());
    }
    
    public void AddGalleryItemSizeSlider()
    {
        if (UIHelper.GetMainView.DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.TopTitlebarViewModel.CloseDropDownMenu();
        UIHelper.GetMainView.MainPanel.Children.Add(new GalleryItemSizeSlider(vm.WindowTabs.ActiveTab.CurrentValue.Gallery,
            vm.WindowSettings.Gallery));
    }
    
    public void AddFavoriteDialog(string? initialPath = null)
    {
        if (ContainsFavoriteDialog() || UIHelper.GetMainView.DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.TopTitlebarViewModel.CloseDropDownMenu();
        UIHelper.GetMainView.MainPanel.Children.Add(new FavoriteDialog(initialPath));
    }

    #endregion

    #region Titlebar

    /// <summary>
    /// Shows <paramref name="titleBar"/> in <see cref="TitleBarHost"/> and points <see cref="SharedTitleBar"/> and
    /// <see cref="UIHelper"/> at it.
    /// </summary>
    protected void ShowTitleBar(MainTitleBar titleBar)
    {
        TitleBarHost?.Child = titleBar;
        SharedTitleBar = titleBar;
        UIHelper.SetTitlebar(titleBar);
    }

    /// <summary>
    /// Swaps the titlebar for the one of <paramref name="style"/>, unless it is shown already. An open rename, main
    /// menu or drop-down menu is closed first, and the drop-down menu is made the first time the standard titlebar
    /// is shown.
    /// </summary>
    public void ApplyTitlebarStyle(TitlebarStyle style)
    {
        var isSimple = style == TitlebarStyle.Simple;
        if (TitleBarHost is null || SharedTitleBar?.IsSimple == isSimple)
        {
            return;
        }

        SharedTitleBar?.SharedEditableTitlebar?.CloseTitlebar();
        if (DataContext is MainWindowViewModel vm)
        {
            vm.IsEditableTitlebarOpen.Value = false;
            vm.TopTitlebarViewModel.CloseMenu();
            vm.TopTitlebarViewModel.CloseDropDownMenu();
        }

        if (CreateTitleBar(style) is not { } titleBar)
        {
            return;
        }

        ShowTitleBar(titleBar);
        if (titleBar.IsSimple)
        {
            return;
        }

        UIHelper.AddDropDownMenu(this);
        SetLayoutSizeAndVisibility(Bounds.Width);
    }

    #endregion

    #region Sizing

    public void SetLayoutSizeAndVisibility(double width)
    {
        // The simple titlebar has none of the buttons, and its window no drop-down menu to fit
        if (SharedTitleBar is null or { IsSimple: true })
        {
            return;
        }

        SharedTitleBar.SharedDropDownMenuButton.IsVisible = width > SizeDefaults.MainTitleDropDownBtnBp;
        SharedTitleBar.SharedSearchButton.IsVisible = width > SizeDefaults.MainTitleDropDownBtnBp;
        
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (vm.TopTitlebarViewModel.DropDownMenu.IsFileMenuVisible.CurrentValue)
        {
            switch (width)
            {
                case <= SizeDefaults.BottomMenusBp:
                    vm.TopTitlebarViewModel.DropDownMenu.IsFileMenuVisible.Value = false;
                    AddQuickEditingDialog();
                    break;
            }
        }

        if (!vm.TopTitlebarViewModel.DropDownMenu.IsSettingsMenuVisible.CurrentValue)
        {
            return;
        }

        switch (width)
        {
            case <= SizeDefaults.BottomMenusBp:
                vm.TopTitlebarViewModel.DropDownMenu.IsSettingsMenuVisible.Value = false;
                AddQuickSettingsDialog();
                break;
        }
    }
    
    // Window has been resized
    private void WindowSizeChanged(object? sender, WindowResizedEventArgs e)
    {
        if (SharedBottomBar is null || SharedTitleBar is null)
        {
            return;
        }

        if (e.Reason is not WindowResizeReason.User || IsChangingWindowState)
        {
            return;
        }

        if (SharedTitleBar.IsPointerOver && OperatingSystem.IsMacOS())
        {
            // Traffic light button clicked, don't change window state
            return;
        }

        if (WindowState is WindowState.FullScreen)
        {
            // Don't reset when leaving fullscreen
            return;
        }

        // macOS reports dragging the window to another monitor as a resize by the user, which must not turn AutoFit
        // off: the fitter fits the window to the new monitor and places it instead
        if (WindowFitter.IsOnAnotherScreen())
        {
            return;
        }

        // Resizing by hand turns AutoFit off for this window only
        WindowModeSwitcher.ResizedByHand();
    }
    
    // Window is being resized. The size changes of every window come through here, so only this window's count
    private void HandleWindowResize(AvaloniaPropertyChangedEventArgs<Size> size)
    {
        if (!Equals(size.Sender, this) || IsChangingWindowState || WindowState != WindowState.Normal)
        {
            return;
        }
        
        if (DataContext is not MainWindowViewModel)
        {
            return;
        }

        var newWidth = size.NewValue.Value.Width;
        if (newWidth == Bounds.Width || 
            size.OldValue.Value.Width >= SizeDefaults.FullBtnBp && size.NewValue.Value.Width >= SizeDefaults.FullBtnBp)
        {
            return;
        }
        SetLayoutSizeAndVisibility(newWidth);
    }
    
    #endregion
}
