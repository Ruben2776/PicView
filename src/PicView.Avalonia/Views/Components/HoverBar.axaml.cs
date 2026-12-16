using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Avalonia.UI;
using PicView.Core.DebugTools;
using PicView.Core.Keybindings;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.Views.Components;

public partial class HoverBar : UserControl, IDisposable
{
    /// <summary>Transparent room above the bar that fades it in, over a docked gallery; 45 px keeps it reachable.</summary>
    private const double DockedDetectionMargin = 45;
    /// <summary>Gap between the bar and a docked gallery below it.</summary>
    private const double DockedGap = 6;
    /// <summary>Room above and below the bar without a docked gallery; 160 px in all.</summary>
    private const double UndockedMargin = 61.5;
    /// <summary>Gap between the bar and the gallery shortcut below it.</summary>
    private const double ShortcutGap = 6;

    private DisposableBag _disposables;

    /// <summary>
    /// Height of the gallery shortcut at the bottom of the view, which the bar keeps above, or 0 while it is hidden.
    /// </summary>
    internal double ShortcutBelow { get; private set; }

    /// <summary>
    /// Keeps the bar just above a gallery shortcut <paramref name="height"/> tall, or lets it down with 0.
    /// </summary>
    internal void SetShortcutBelow(double height)
    {
        if (ShortcutBelow.Equals(height))
        {
            return;
        }

        ShortcutBelow = height;
        ApplyPlacement();
    }
    public HoverBar()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (TopLevel.GetTopLevel(this) is not MainWindow mainWindow)
            {
                return;
            }

            AddHandler(PointerPressedEvent, ManagePointerPressed, RoutingStrategies.Direct | RoutingStrategies.Tunnel);
            // A window without its main view, as in a headless test, has nothing to follow the size of
            if (mainWindow.UIHelper.GetMainView is { } mainView)
            {
                mainView.SizeChanged += (_, args) => ApplyResponsiveResize(args.NewSize.Width);
            }

            ApplyResponsiveResize(Bounds.Width);

            if (Settings.Theme.GlassTheme)
            {
                GlassThemeUpdates();
            }

            if (mainWindow.ViewModel is not { } vm)
            {
                return;
            }

            // The detection area around the bar has no background, so it doesn't take presses (e.g., panning) from
            // the viewer beneath; the pointer is instead tracked over the parent to show the bar nearby
            _disposables.Add(Parent is Control parent
                ? new HoverFadeButtonHandler(this, BottomBorder, parent)
                : new HoverFadeButtonHandler(this, BottomBorder));

            Observable.FromEventHandler<RoutedEventArgs>(h => NextButton.Click += h,
                    h => NextButton.Click -= h)
                .SubscribeAwait(async (_, c) =>
                {
                    vm.ClickedButton = ClickedButton.HoverbarNext;
                    await vm.ActionRunner.Run(Actions.Next).ConfigureAwait(false);
                }, static result =>
                {
#if DEBUG
                    if (result is { IsFailure: true, Exception: not null })
                    {
                        DebugHelper.LogDebug(nameof(HoverBar), nameof(OnLoaded), result.Exception);
                    }
#endif
                })
                .AddTo(ref _disposables);
            Observable.FromEventHandler<RoutedEventArgs>(h => PreviousButton.Click += h,
                    h => PreviousButton.Click -= h)
                .SubscribeAwait(async (_, c) =>
                {
                    vm.ClickedButton = ClickedButton.HoverbarPrevious;
                    await vm.ActionRunner.Run(Actions.Prev).ConfigureAwait(false);
                }, static result =>
                {
#if DEBUG
                    if (result is { IsFailure: true, Exception: not null })
                    {
                        DebugHelper.LogDebug(nameof(HoverBar), nameof(OnLoaded), result.Exception);
                    }
#endif
                })
                .AddTo(ref _disposables);

            // Stay above the active tab's Docked Gallery while it shows
            vm.WindowTabs.ActiveTab
                .Select(static tab => tab.Gallery.IsDockedGalleryVisible.AsObservable())
                .Switch()
                .Skip(1)
                .Subscribe(_ =>
                {
                    // A Single Image can hide the gallery from a background thread
                    Dispatcher.UIThread.Post(() => ApplyResponsiveResize(Bounds.Width));
                }, static result =>
                {
#if DEBUG
                    if (result is { IsFailure: true, Exception: not null })
                    {
                        DebugHelper.LogDebug(nameof(HoverBar), nameof(OnLoaded), result.Exception);
                    }
#endif
                })
                .AddTo(ref _disposables);
        }, priority: DispatcherPriority.ContextIdle);
    }

    #region Theming

    private void ChangeHoverClasses()
    {
        FileMenuButton.Classes.Remove("noBorderHover");
        FileMenuButton.Classes.Add("hover");

        ZoomOutMenuButton.Classes.Remove("noBorderHover");
        ZoomOutMenuButton.Classes.Add("hover");

        ZoomInMenuButton.Classes.Remove("noBorderHover");
        ZoomInMenuButton.Classes.Add("hover");

        RotateLeftButton.Classes.Remove("noBorderHover");
        RotateLeftButton.Classes.Add("hover");

        RotateRightButton.Classes.Remove("noBorderHover");
        RotateRightButton.Classes.Add("hover");

        FlipButton.Classes.Remove("noBorderHover");
        FlipButton.Classes.Add("hover");

        ImageMenuButton.Classes.Remove("noBorderHover");
        ImageMenuButton.Classes.Add("hover");

        SettingsMenuButton.Classes.Remove("noBorderHover");
        SettingsMenuButton.Classes.Add("hover");
    }

    private void GlassThemeUpdates()
    {
        var brush = new SolidColorBrush(Color.Parse("#D1333333"));
        NextButton.Background = brush;
        PreviousButton.Background = brush;

        var noThickness = new Thickness(0);
        FileMenuButton.BorderThickness = noThickness;
        ZoomOutMenuButton.BorderThickness = noThickness;
        ZoomInMenuButton.BorderThickness = noThickness;
        RotateLeftButton.BorderThickness = noThickness;
        RotateRightButton.BorderThickness = noThickness;
        FlipButton.BorderThickness = noThickness;
        ImageMenuButton.BorderThickness = noThickness;
        SettingsMenuButton.BorderThickness = noThickness;
        NextButton.BorderThickness = noThickness;
        PreviousButton.BorderThickness = noThickness;
    }
    
    #endregion
    
    internal void ApplyResponsiveResize(double width)
    {
        const int firstBreakpoint = 475;
        const int secondBreakpoint = 550;
        const int thirdBreakpoint = 800;

        switch (width)
        {
            case < SizeDefaults.SecondaryWindowMinWidth:
                // Too small to fit; the window's record owns IsVisible (ADR-0021)
                BottomBorder.IsVisible = false;
                break;
            case <= firstBreakpoint:
                ApplyLayout(
                    70,
                    false,
                    false);
                break;

            case <= secondBreakpoint:
                ApplyLayout(
                    75,
                    false,
                    false);
                break;

            case < thirdBreakpoint:
                ApplyLayout(
                    72,
                    false,
                    true);
                break;

            default:
                ApplyLayout(
                    75,
                    true,
                    true);
                break;
        }
    }

    private void ApplyLayout(double buttonWidth, bool showRotateLeft, bool showAdvancedButtons)
    {
        NextButton.Width = PreviousButton.Width = buttonWidth;
        RotateLeftButton.IsVisible = showRotateLeft;
        RotateRightButton.IsVisible =
            FlipButton.IsVisible =
                ZoomInMenuButton.IsVisible =
                    ZoomOutMenuButton.IsVisible = showAdvancedButtons;

        BottomBorder.IsVisible = true;
        ApplyPlacement();
    }

    /// <summary>
    ///     Places the bar above a docked gallery and the gallery shortcut, by the main view's height.
    /// </summary>
    private void ApplyPlacement()
    {
        // A window without its main view, as in a headless test, has no size to place the bar by
        if (TopLevel.GetTopLevel(this) is not MainWindow { UIHelper.GetMainView: { } mainView } mainWindow)
        {
            return;
        }

        // Make sure hover bar is above the bottom gallery if needed
        var isDockedGalleryShown = mainWindow.ViewModel is { } vm &&
                                   vm.WindowTabs.ActiveTab.CurrentValue.Gallery.IsDockedGalleryVisible.CurrentValue;
        if (mainView.Bounds.Height > SizeDefaults.WindowMinSize)
        {
            ApplyDetectionArea(isDockedGalleryShown);
        }
        else
        {
            BottomBorder.Margin = new Thickness(0, 0, 0, AboveShortcut(0));
            Height = double.NaN;
        }
    }

    /// <summary>
    ///     Sizes the transparent area the pointer enters to fade the bar in: the bar sits at the bottom with a gap
    ///     below it, and the room above it is what the pointer has to reach.
    /// </summary>
    internal void ApplyDetectionArea(bool isDockedGalleryShown)
    {
        var above = isDockedGalleryShown ? DockedDetectionMargin : UndockedMargin;
        var below = AboveShortcut(isDockedGalleryShown ? DockedGap : UndockedMargin);
        BottomBorder.Margin = new Thickness(0, 0, 0, below);
        Height = above + BottomBorder.Height + below;
    }

    /// <summary>
    ///     The gap below the bar: <paramref name="gap"/>, raised so the bar sits just above a shown gallery shortcut.
    /// </summary>
    private double AboveShortcut(double gap) =>
        ShortcutBelow > 0 ? Math.Max(gap, ShortcutBelow + ShortcutGap) : gap;


    private async Task ManagePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not MainWindow { ViewModel: { } vm } mainWindow)
        {
            return;
        }
        
        var props = e.Properties;

        if (NextButton.IsPointerOver)
        {
            if (props.IsRightButtonPressed)
            {
                mainWindow.AddNavigationDialog();
            }
            else if (props.IsLeftButtonPressed)
            {
                UIHelper.SetButtonInterval((IconButton?)NextButton);
            }
        }
        else if (PreviousButton.IsPointerOver)
        {
            if (props.IsRightButtonPressed)
            {
                mainWindow.AddNavigationDialog();
            }
            else if (props.IsLeftButtonPressed)
            {
                UIHelper.SetButtonInterval((IconButton?)PreviousButton);
            }
        }
        else if (SettingsMenuButton.IsPointerOver)
        {
            if (props.IsRightButtonPressed)
            {
                mainWindow.AddQuickSettingsDialog();
            }
            else if (props.IsLeftButtonPressed)
            {
                await vm.ActionRunner.Run(Actions.SettingsWindow).ConfigureAwait(true);
            }
        }
        else if (ImageMenuButton.IsPointerOver)
        {
            if (props.IsRightButtonPressed || props.IsLeftButtonPressed)
            {
                mainWindow.AddQuickEditingDialog();
            }
        }
        else if (RotateLeftButton.IsPointerOver)
        {
            if (props.IsLeftButtonPressed)
            {
                vm.ClickedButton = ClickedButton.HoverbarRotateLeft;
            }
        }
        else if (RotateRightButton.IsPointerOver)
        {
            if (props.IsLeftButtonPressed)
            {
                vm.ClickedButton = ClickedButton.HoverbarRotateRight;
            }
        }
        else if (ProgressBar.IsPointerOver)
        {
            if (props.IsRightButtonPressed)
            {
                mainWindow.AddFileSearchDialog();

                // Wait for animation to finish to properly close tooltip
                await Task.Delay(TimeSpan.FromSeconds(0.3)).ConfigureAwait(true);
                Dispatcher.UIThread.Post(() => { ToolTip.SetIsOpen(ProgressBar, false); },
                    DispatcherPriority.Background);
            }
        }
    }

    public void Dispose()
    {
        Loaded -= OnLoaded;
        RemoveHandler(PointerPressedEvent, ManagePointerPressed);
        _disposables.Dispose();
        GC.SuppressFinalize(this);
    }
}
