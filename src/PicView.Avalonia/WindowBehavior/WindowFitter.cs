using System.Collections.Specialized;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using PicView.Avalonia.CustomControls;
using PicView.Core.DebugTools;
using PicView.Core.Gallery;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using R3;
using StartUpMenu = PicView.Avalonia.Views.Components.StartUpMenu;

namespace PicView.Avalonia.WindowBehavior;

/// <summary>
/// Fits one window to what its active tab shows, against the screen the window is on: the image's Fit, the window
/// size its Window Mode and AutoFit give it, and where an AutoFit window sits. The window follows its Fit inputs
/// (<see cref="Follow"/>) and publishes its Fits; App Start fits before showing (<see cref="FitBeforeShowing"/>,
/// <see cref="FitStartUpMenu"/>).
/// </summary>
/// <param name="readContentSize">Reads the size of the window's content as it is now; the main view's by default.</param>
/// <param name="readScreen">Reads the screen the window is on now; the one Avalonia reports by default.</param>
/// <param name="contentBounds">Publishes the size of the window's content each time it is laid out at another size;
/// the main view's bounds by default.</param>
/// <param name="screenChanges">Publishes each time the window's scaling or position changes, which may mean it is on
/// another screen; the window's own events by default.</param>
/// <param name="desktopMoveTime">How long after a change of the window's size a move counts as the desktop's, in a window
/// with <see cref="MainWindow.DesktopMovesWindows"/>; <see cref="DefaultDesktopMoveTime"/> by default.</param>
public sealed class WindowFitter(MainWindow window, Func<Size>? readContentSize = null,
    Func<ScreenSize>? readScreen = null, Observable<Size>? contentBounds = null,
    Observable<Unit>? screenChanges = null, TimeSpan? desktopMoveTime = null) : IDisposable
{
    /// <summary>
    /// A desktop answers a change of size within a few milliseconds; the rest is for a busy one.
    /// </summary>
    public static readonly TimeSpan DefaultDesktopMoveTime = TimeSpan.FromMilliseconds(500);

    // Used when the window is not on any screen yet
    private static readonly ScreenSize NoScreen = new()
    {
        WorkingAreaWidth = 1920, WorkingAreaHeight = 1050, Width = 1920, Height = 1080, Scaling = 1
    };

    private readonly Func<Size> _readContentSize =
        readContentSize ?? (() => window.UIHelper.GetMainView?.Bounds.Size ?? default);

    private readonly Func<ScreenSize> _readScreen = readScreen ?? (() =>
        ScreenOf(window, window.UsableArea));

    private readonly Subject<Fitted> _fits = new();
    private readonly Subject<Size> _placed = new();

    private ScreenSize? _fittedScreen;
    private int _isFitBeforeFramePending;
    private int _isFitAfterLayoutPending;
    private int _isFitForNewImagePending;

    // Set on Dispose; read by Fits posted earlier, which may run on a tab that is disposed by then
    private volatile bool _isDisposed;

    // Whether the window has opened: shown, and past the size it takes as it shows. Read and written on the UI thread
    private bool _hasOpened;

    // The window's size before the first change of its size that the pending placement is for, or null when none is
    // pending. Read and written on the UI thread
    private Size? _sizeBeforePlacement;

    // The window's center in physical pixels the last time it was settled in Normal, natively too, or null before it
    // was. Kept here since the Window Settings' bounds miss a maximize by the operating system, as Win+Up does, which
    // leaves Normal before the switcher could store them. Where the desktop moves windows on its own, only the user and
    // PicView settle an AutoFit window. Read and written on the UI thread
    private (double X, double Y)? _normalCenter;

    // Whether a pending job will record _normalCenter. Read and written on the UI thread
    private bool _isNormalCenterPending;

    // The size the window last had in Normal, natively too, or null before it was: the desktop places a Normal window by
    // it. Only kept where the desktop places windows. Read and written on the UI thread
    private Size? _normalSize;

    // The Fits whose layout, which gives the window its new size, has yet to be done, for telling PicView's sizes from
    // the desktop's. Only counted where the desktop places windows. Read and written on the UI thread
    private int _fitsBeforeLayout;

    // How far the desktop is to move the window with the next frame. Null when that frame has no shift yet
    private (int X, int Y)? _nextShift;

    private readonly TimeSpan _desktopMoveTime = desktopMoveTime ?? DefaultDesktopMoveTime;

    // When PicView last asked for another size or the window last changed its size, for telling the desktop's moves from
    // the user's. Read and written on the UI thread
    private long _resizedAt;

    // Where the window was moved to after its last change of size and has yet to be, or null when it is there. Read and
    // written on the UI thread
    private PixelPoint? _awaitedPosition;

    // Whether the user started to drag the window after its last change of size. Read and written on the UI thread
    private bool _isDraggedByUser;

    // The active tab whose new image the pending Fit is for; written on the thread that showed it, taken by the Fit
    private TabViewModel? _tabWithNewImage;

    // The tabs that show a new image no applied Fit has followed yet: the active tab until its Fit applies, and a tab
    // that showed it in the background until it is shown and fitted. Each tab keeps its own viewer, which resets on the
    // NewImage Fit, so the debt is per tab. Read and written on the UI thread
    private readonly HashSet<TabViewModel> _tabsOwingNewImageFit = [];

    // The window size the last image's Fit gave, or the start-up menu's before any, which a tab without an image keeps
    private Size? _fittedWindowSize;

    /// <summary>
    /// Each Fit the window applied, with its cause, published on the UI thread after the tab's Fit Scale, the view
    /// model's sizes and the window's sizing were set. A Fit that could not be made publishes nothing.
    /// </summary>
    public Observable<Fitted> Fits => _fits;

    /// <summary>
    /// The window's new client size each time it was moved after a change of its size, published on the UI thread
    /// once it sits where its Placement puts it.
    /// </summary>
    public Observable<Size> Placed => _placed;

    /// <summary>
    /// Whether <paramref name="tab"/> showed a new image that no applied Fit has followed yet. Read on the UI thread.
    /// </summary>
    internal bool IsNewImageFitOwed(TabViewModel tab) => _tabsOwingNewImageFit.Contains(tab);

    /// <summary>
    /// Ends <see cref="Fits"/> and <see cref="Placed"/>, and stops the Fits already posted, which may run after the
    /// window tore down its tabs.
    /// </summary>
    public void Dispose()
    {
        _isDisposed = true;
        _fits.Dispose();
        _placed.Dispose();
    }

    /// <summary>
    /// The screen the window is on now. Read on the UI thread.
    /// </summary>
    public ScreenSize Screen => _readScreen();

    /// <summary>
    /// Whether the window is on another screen than the one it was last fitted against, as after it was dragged to
    /// another monitor or its scaling changed. False before it is first fitted.
    /// </summary>
    public bool IsOnAnotherScreen() => _fittedScreen is { } fitted && _readScreen() != fitted;

    /// <summary>
    /// Centers the window in the work area of its screen, from its current size. Call on the UI thread.
    /// </summary>
    /// <param name="top">Keeps it at the top of the work area instead of centering it vertically.</param>
    public void Center(bool top = false)
    {
        var screen = _readScreen();
        var size = window.ClientSize;
        MoveAndSettle(screen, WindowPlacement.Centered(screen, size.Width, size.Height, top), size);
    }

    // Where PicView puts the window is its new center, which the desktop's answer would not tell: that move counts as the
    // desktop's own. Elsewhere the move itself records it
    private void MoveAndSettle(ScreenSize screen, PixelPosition position, Size size)
    {
        if (window.DesktopMovesWindows && window.WindowModeState.Mode is WindowMode.Normal)
        {
            _normalCenter = CenterOf(screen, position, size);
        }

        window.Position = new PixelPoint(position.X, position.Y);
    }

    private static (double X, double Y) CenterOf(ScreenSize screen, PixelPosition position, Size size)
    {
        var scaling = ScalingOf(screen);
        return (position.X + size.Width * scaling / 2, position.Y + size.Height * scaling / 2);
    }

    /// <summary>
    /// Takes the moves that follow, until the window changes its size again, as the user's own. Call on the UI thread as
    /// the user starts to drag the window.
    /// </summary>
    public void OnDraggedByUser() => _isDraggedByUser = true;

    private void OnResized()
    {
        _resizedAt = Stopwatch.GetTimestamp();
        _isDraggedByUser = false;
        _awaitedPosition = null;
    }

    // Whether where the window is now may be the desktop's doing: it moves a window as it changes its size, and reports
    // that before or shortly after the new size
    private bool IsMaybeMovedByDesktop(MainWindowViewModel vm) =>
        window.DesktopMovesWindows && vm.WindowModeState.CurrentValue.AutoFit && _normalCenter is not null &&
        !_isDraggedByUser && Stopwatch.GetElapsedTime(_resizedAt) < _desktopMoveTime;

    /// <summary>
    /// Moves the window to the origin of its screen, where a fullscreen window sits. Call on the UI thread.
    /// </summary>
    public void MoveToScreenOrigin()
    {
        var position = WindowPlacement.ScreenOrigin(_readScreen());
        window.Position = new PixelPoint(position.X, position.Y);
    }

    // An AutoFit window is placed after each change of its size, a Fit included. A window that has not opened is not:
    // while hidden, or while it shows and takes the size it was given, its opener has placed it, or App Start centers
    // it as it shows. Nor is one that is not Normal, keeps its size or is between Window Modes. Normal also natively:
    // the operating system maximizes a window, as Win+Up does, before its Window Mode follows. Decided one dispatcher
    // turn after the change, since Windows sets the new size before the native state for one WM_SIZE, and a drag of
    // the border turns AutoFit off only once its size is set. At Send, so no frame shows the window unplaced. Changes
    // until then give one placement, from the size before the first to the size after the last
    private void PlaceAfterResizeSoon(MainWindowViewModel vm, Size oldSize)
    {
        // A change before the window opened is its opener's, even when the decision runs once it has
        if (!_hasOpened || _sizeBeforePlacement is not null)
        {
            return;
        }

        _sizeBeforePlacement = oldSize;
        Dispatcher.UIThread.Post(() =>
        {
            var sizeBefore = _sizeBeforePlacement.GetValueOrDefault();
            _sizeBeforePlacement = null;
            var state = vm.WindowModeState.CurrentValue;
            // Where the desktop moves windows, it also tells a window its Normal size late, after it was placed at the
            // one it had in fullscreen, so it is placed again
            if (_isDisposed || !_hasOpened || state.Mode is not WindowMode.Normal ||
                window.WindowState is not WindowState.Normal || !state.AutoFit ||
                window.IsChangingWindowState && !window.DesktopMovesWindows || _placed.IsDisposed)
            {
                return;
            }

            if (PlaceAfterResize(vm, sizeBefore, window.ClientSize) is { } position)
            {
                PublishPlacedOnceAt(position);
            }
        }, DispatcherPriority.Send);
    }

    // A desktop that moves windows also carries out PicView's own moves, and tells a window only then where it is
    private void PublishPlacedOnceAt(PixelPoint position)
    {
        if (window.DesktopMovesWindows && window.Position != position)
        {
            _awaitedPosition = position;
            return;
        }

        _placed.OnNext(window.ClientSize);
    }

    // Not when it gets there long after: the desktop left it where it was, and someone else moved it
    private void PublishPlacedWhenThere()
    {
        if (_isDisposed || _placed.IsDisposed || window.Position != _awaitedPosition)
        {
            return;
        }

        _awaitedPosition = null;
        if (Stopwatch.GetElapsedTime(_resizedAt) < _desktopMoveTime)
        {
            _placed.OnNext(window.ClientSize);
        }
    }

    // Where the desktop places windows, it keeps the top left corner of one that changes its size, and tells no one where
    // that is. An AutoFit window that takes the size of a Fit is moved from there as far as its center went, so its
    // center stays put. Not one the desktop gave another size, as half of the screen: that size came with its place.
    // Decided as the size changes, not after: the layout that changes it sends the frame that shows it, and the shift
    // has to go with that. The desktop's new state is known by then, as Wayland tells it before the size
    private void ShiftAfterResize(MainWindowViewModel vm)
    {
        var state = vm.WindowModeState.CurrentValue;
        if (_isDisposed || !_hasOpened || state.Mode is not WindowMode.Normal ||
            window.WindowState is not WindowState.Normal || _placed.IsDisposed ||
            window.ClientSize is not { Width: > 0, Height: > 0 } newSize)
        {
            return;
        }

        var oldSize = _normalSize ?? newSize;
        _normalSize = newSize;
        if (!state.AutoFit)
        {
            return;
        }

        if (_fitsBeforeLayout > 0)
        {
            // Each half is rounded on its own, so that the way there and the way back are the same
            var x = (int)(oldSize.Width / 2) - (int)(newSize.Width / 2);
            var y = (int)(oldSize.Height / 2) - (int)(newSize.Height / 2);
            if (x is not 0 || y is not 0)
            {
                ShiftWithNextFrame(x, y);
            }
        }

        _placed.OnNext(newSize);
    }

    // Several sizes can come before one frame, as when the desktop repeats the one it knows while the window is fitted to
    // the next image. Of the shifts a frame is told only the last one counts, so they are added up until it leaves
    private void ShiftWithNextFrame(int x, int y)
    {
        if (_nextShift is { } earlier)
        {
            _nextShift = (earlier.X + x, earlier.Y + y);
            return;
        }

        if (ElementComposition.GetElementVisual(window) is not { } visual)
        {
            return;
        }

        _nextShift = (x, y);
        visual.Compositor.RequestCompositionUpdate(() =>
        {
            var shift = _nextShift.GetValueOrDefault();
            _nextShift = null;
            if (!_isDisposed && shift is not (0, 0))
            {
                WindowFunctions.Shift(window, shift.X, shift.Y);
            }
        });
    }

    // Centered in its work area with Stay Centered, else on its own center. Returns where it was moved to, or null when it
    // was not: when it is there, or either size is empty
    private PixelPoint? PlaceAfterResize(MainWindowViewModel vm, Size oldSize, Size newSize)
    {
        if (oldSize.Width is 0 || oldSize.Height is 0 || newSize.Width is 0 || newSize.Height is 0)
        {
            return null;
        }

        var screen = _readScreen();
        var isStayingCentered = vm.WindowSettings.IsStayingCentered.Value;
        var prevPos = window.Position;
        if (window.DesktopMovesWindows && !isStayingCentered && _normalCenter is { } center)
        {
            // Its position may be where the desktop pushed it as it grew, so it goes back around where it was settled,
            // which stays the center also when the window has to sit beside it to fit on the screen
            var around = WindowPlacement.Around(screen, center.X, center.Y, newSize.Width, newSize.Height);
            // The desktop may have moved it there already
            return window.Position = new PixelPoint(around.X, around.Y);
        }

        var position = WindowPlacement.AfterResize(screen, new PixelPosition(prevPos.X, prevPos.Y),
            oldSize.Width, oldSize.Height, newSize.Width, newSize.Height, isStayingCentered);
        MoveAndSettle(screen, position, newSize);
        return window.DesktopMovesWindows || window.Position != prevPos
            ? new PixelPoint(position.X, position.Y)
            : null;
    }

    /// <summary>
    /// Fits the window again whenever one of the Fit inputs it watches changes: the active tab shows a new image,
    /// another tab becomes active, the active tab is turned or flipped, the tab strip or a bar shows or hides, the
    /// Window Mode changes, zoom to fit, scrolling or side by side turns on or off, Zoom Resizes Window turns on or off
    /// or, with it on in an AutoFit window, the active tab's Zoom Factor changes, the active tab's gallery changes
    /// its mode, dock, size or stretch, or whether its Expanded Gallery returns to docked, a Tool Window docks,
    /// leaves its edge or changes its docked size, the active tab changes its
    /// Tab View, as a crop opens or closes, or, in a Fixed Window, its content is laid out at another size, or the
    /// window's scaling or position puts it on another screen than the one it was last fitted against. A new image is
    /// fitted at the highest priority and published with the cause <see cref="FitCause.NewImage"/>; a tab that shows
    /// one in the background owes that cause to the first Fit for it once it is active. Other changes that come together give one Fit, before the next
    /// frame is drawn, so the window never shows them at the old size. Without AutoFit the Fit reads the laid-out
    /// view, so it is fitted once more after layout. An opened AutoFit window in Normal is also placed after each change
    /// of its size, a Fit included, and published as <see cref="Placed"/> when that moved it, which places it when
    /// AutoFit turns on too. When AutoFit takes the window over, as it turns on or as the window returns to Normal from
    /// fullscreen or maximized with it, the window keeps its horizontal center and is centered vertically in the work
    /// area of its screen, or centered in it with Stay Centered.
    /// </summary>
    /// <returns>What stops following the inputs.</returns>
    public IDisposable Follow()
    {
        if (window.DataContext is not MainWindowViewModel vm)
        {
            return Disposable.Empty;
        }

        // A window followed once it is shown has opened already
        if (window.IsVisible)
        {
            OnOpened();
        }

        var state = (Fitter: this, Vm: vm);
        var logFit = DebugHelper.LogError<WindowFitter>(nameof(WindowFitter), nameof(FitSoon));
        var logFollow = DebugHelper.LogError<(WindowFitter Fitter, MainWindowViewModel Vm)>(
            nameof(WindowFitter), nameof(Follow));
        return Disposable.Combine(
            Observable.FromEventHandler(h => window.Opened += h, h => window.Opened -= h)
                .Subscribe(this, static (_, fitter) => fitter.OnOpened(),
                    DebugHelper.LogError<WindowFitter>(nameof(WindowFitter), nameof(Follow))),
            FollowEveryTabsImages(vm),
            vm.WindowTabs.ActiveTab.Skip(1).Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            // Only the shown tab's Orientation, so turning a tab in the background fits nothing
            vm.WindowTabs.ActiveTab.Select(static tab => tab.Orientation.Current.Skip(1)).Switch()
                .Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            vm.WindowTabs.IsTabStripShown.Skip(1).Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            vm.Interface.AsObservable().Skip(1).Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            vm.WindowModeState.Skip(1).Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            vm.WindowModeState.Pairwise().Subscribe(state, static (pair, s) =>
                s.Fitter.PlaceWhenAutoFitTakesOver(s.Vm, pair.Previous, pair.Current), logFollow),
            // The window's own Zoom to Fit and scrolling; another window's toggle fits nothing here
            vm.WindowSettings.IsZoomedToFit.Skip(1).Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            vm.WindowSettings.IsScrollingEnabled.Skip(1)
                .Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            // Zoom Resizes Window (ADR-0047): the setting, and only the shown tab's Zoom Factor while the window
            // follows it, so a zoom step in any other window fits nothing. The tab may reset its factor off the UI
            // thread as it shows another image, which FitSoon allows
            vm.WindowSettings.IsZoomResizingWindow.Skip(1)
                .Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            vm.WindowTabs.ActiveTab.Select(static tab => tab.Zoom.FactorValue.Skip(1)).Switch()
                .Subscribe(state, static (_, s) =>
                {
                    if (s.Vm.WindowSettings.IsZoomResizingWindow.CurrentValue &&
                        s.Vm.WindowModeState.CurrentValue.FitMode is FitMode.AutoFit)
                    {
                        s.Fitter.FitSoon();
                    }
                }, logFollow),
            // Only the shown tab's pair
            vm.WindowTabs.ActiveTab.Select(static t => t.IsShowingPair.Skip(1)).Switch()
                .Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            // Whether the shown tab's comparison lays its pair out beside each other: a comparison made or dropped
            // changes the kind, and the synced mode puts the pair side by side
            vm.WindowTabs.ActiveTab.Select(static t => t.ViewKind.AsObservable()
                    .Select(_ => t.Comparison?.IsSynced.AsObservable() ?? Observable.Return(false)).Switch())
                .Switch().Skip(1)
                .Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            // Only the shown tab's docked compare bar: its thickness and its side change the Reserved Space
            vm.WindowTabs.ActiveTab.Select(static t => t.ViewKind.AsObservable()
                    .Select(_ => t.Comparison is { } c
                        ? c.BarExtent.CombineLatest(c.BarPosition, static (_, _) => Unit.Default)
                        : Observable.Return(Unit.Default)).Switch())
                .Switch().Skip(1)
                .Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            // Once the settings are published; until then every Fit reads the stored margin, which they start from,
            // so publishing them fits nothing again
            vm.AppSettings.WhenActive(this, static (settings, fitter) =>
                settings.WindowMargin.Skip(1).Subscribe(fitter, static (_, f) => f.FitSoon(),
                    DebugHelper.LogError<WindowFitter>(nameof(WindowFitter), nameof(FitSoon)))),
            // Only the shown tab's gallery, so a gallery docking in a background tab fits nothing. It may change off the
            // UI thread, as FitSoon allows
            vm.WindowTabs.ActiveTab.Select(static tab => tab.Gallery.Appearance.AsObservable().Skip(1)).Switch()
                .Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            // An Expanded Gallery reserves the docked thickness it returns to, so choosing whether it returns to docked
            // changes the Reserved Space without changing its appearance
            vm.WindowTabs.ActiveTab.Select(static tab => tab.Gallery.Switcher.IsDocked.Skip(1)).Switch()
                .Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            // Only the shown tab's Tab View. A crop hides the docked gallery, so it changes the Reserved Space. The kind
            // may change off the UI thread, as a load does, which FitSoon allows. The Fit posts at Normal, before the
            // crop control lays out at Render, so the control meets its size
            vm.WindowTabs.ActiveTab.Select(static tab => tab.ViewKind.AsObservable().Skip(1)).Switch()
                .Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit),
            FollowContentBounds(vm),
            // A Tool Window docks, leaves its edge or is resized by its splitter, which changes the Reserved Space
            window.SharedToolDock?.ReservedWidth.Skip(1)
                .Subscribe(this, static (_, fitter) => fitter.FitSoon(), logFit) ?? Disposable.Empty,
            // Only this window's size, as it changes on the UI thread
            window.GetPropertyChangedObservable(Window.ClientSizeProperty).ToObservable()
                .Subscribe(state, static (change, s) =>
                {
                    s.Fitter.OnResized();
                    if (!WindowFunctions.PlacesWindows)
                    {
                        s.Fitter.ShiftAfterResize(s.Vm);
                        return;
                    }

                    s.Fitter.PlaceAfterResizeSoon(s.Vm, ((AvaloniaPropertyChangedEventArgs<Size>)change).OldValue
                        .GetValueOrDefault());
                }, logFollow),
            // Where it was last settled in Normal, which AutoFit gives back as it returns to Normal
            Observable.Merge(
                    window.GetPropertyChangedObservable(Window.ClientSizeProperty).ToObservable()
                        .Select(static _ => Unit.Default),
                    Observable.FromEventHandler<PixelPointEventArgs>(h => window.PositionChanged += h,
                        h => window.PositionChanged -= h).Select(static _ => Unit.Default))
                .Subscribe(state, static (_, s) => s.Fitter.RememberNormalCenterSoon(s.Vm), logFollow),
            Observable.FromEventHandler<PixelPointEventArgs>(h => window.PositionChanged += h,
                    h => window.PositionChanged -= h)
                .Subscribe(this, static (_, fitter) => fitter.PublishPlacedWhenThere(),
                    DebugHelper.LogError<WindowFitter>(nameof(WindowFitter), nameof(PublishPlacedWhenThere))),
            // A move within the same screen fits nothing; a drag to another monitor or a scaling change does
            (screenChanges ?? ScreenChanges()).Subscribe(this, static (_, fitter) =>
            {
                if (fitter.IsOnAnotherScreen() && !fitter.IsHeldByScreen())
                {
                    fitter.FitSoon();
                }
            }, logFit));
    }

    private void OnOpened()
    {
        _hasOpened = true;
        if (window.WindowState is WindowState.Normal && window.ClientSize is { Width: > 0, Height: > 0 } size)
        {
            _normalSize = size;
        }
    }

    // When AutoFit takes a window over, as it turns on in Normal or as the window returns to Normal from fullscreen or
    // maximized with it, the window keeps its horizontal center and is centered vertically in the work area of its
    // screen, so a window that grows or shrinks never hangs off its top or bottom edge; with Stay Centered it is
    // centered. The center is read as the change happens: a returning window is still fullscreen or maximized then,
    // so it is the center of its last Normal bounds, which the switcher stored as it left Normal. The operating
    // system's restore moves it while it is between Window Modes, which the after-resize rule leaves alone. Posted by
    // the change itself, not by the Fit that follows it, since a window showing the start-up menu fits no image. At
    // Loaded, below Render, so it reads the window's size after the layout that follows that Fit, and comes after the
    // after-resize rule, which runs at Send
    private void PlaceWhenAutoFitTakesOver(MainWindowViewModel vm, WindowModeState previous, WindowModeState next)
    {
        if (next is not { Mode: WindowMode.Normal, AutoFit: true })
        {
            return;
        }

        double? centerX;
        if (previous.Mode is WindowMode.Fullscreen or WindowMode.Maximized)
        {
            // Where it was last settled in Normal; else, for a window that started maximized or fullscreen, its
            // Window Settings' bounds
            var scaling = ScalingOf(_readScreen());
            var bounds = vm.WindowSettings.Bounds;
            centerX = _normalCenter is { } settled ? settled.X / scaling
                : bounds.Width > 0 ? bounds.Left / scaling + bounds.Width / 2
                : null;
        }
        else if (previous is { Mode: WindowMode.Normal, AutoFit: false })
        {
            centerX = CurrentCenterX();
        }
        else
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (_isDisposed || !window.IsVisible || window.WindowState is not WindowState.Normal ||
                vm.WindowModeState.CurrentValue is not { Mode: WindowMode.Normal, AutoFit: true })
            {
                return;
            }

            if (vm.WindowSettings.IsStayingCentered.Value)
            {
                Center();
                return;
            }

            var screen = _readScreen();
            var center = centerX ?? CurrentCenterX();
            var position = WindowPlacement.CenteredVertically(screen, center, window.ClientSize.Width,
                window.ClientSize.Height);
            MoveAndSettle(screen, position, window.ClientSize);
            if (window.DesktopMovesWindows && _normalCenter is { } placed)
            {
                // Its own center, also when it has to sit beside it to fit on the screen
                _normalCenter = placed with { X = center * ScalingOf(screen) };
            }
        }, DispatcherPriority.Loaded);
    }

    // Records where the window is once it has settled in Normal, natively too. Decided one dispatcher turn after its
    // size or position changed, since Windows sets the new size before the native state as it maximizes, and not
    // while it is between Window Modes, as the operating system's restore moves it then. At Send, so the record is
    // made before a Window Mode change the user can trigger next
    private void RememberNormalCenterSoon(MainWindowViewModel vm)
    {
        if (_isNormalCenterPending)
        {
            return;
        }

        _isNormalCenterPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _isNormalCenterPending = false;
            if (_isDisposed || !window.IsVisible || window.WindowState is not WindowState.Normal ||
                window.IsChangingWindowState || vm.WindowModeState.CurrentValue.Mode is not WindowMode.Normal ||
                window.ClientSize.Width is 0 || IsMaybeMovedByDesktop(vm))
            {
                return;
            }

            _normalCenter = CenterOf(_readScreen(), new PixelPosition(window.Position.X, window.Position.Y),
                window.ClientSize);
        }, DispatcherPriority.Send);
    }

    // The window's horizontal center, in device-independent pixels
    private double CurrentCenterX() => window.Position.X / ScalingOf(_readScreen()) + window.ClientSize.Width / 2;

    private static double ScalingOf(ScreenSize screen) => screen.Scaling > 0 ? screen.Scaling : 1;

    // Whether an AutoFit window that the desktop places keeps its size on a screen that is not smaller. One that grew for
    // it may come to lie mostly on the smaller screen beside it, take its scaling and shrink for it, be back on the
    // larger one, and grow again without end. The next image fits it to the screen
    private bool IsHeldByScreen()
    {
        if (WindowFunctions.PlacesWindows || window.WindowModeState.FitMode is not FitMode.AutoFit ||
            _fittedScreen is not { } fitted)
        {
            return false;
        }

        var screen = _readScreen();
        return screen.WorkingAreaWidth * screen.WorkingAreaHeight >= fitted.WorkingAreaWidth * fitted.WorkingAreaHeight;
    }

    private Observable<Unit> ScreenChanges() =>
        Observable.Merge(
            Observable.FromEvent<EventHandler, Unit>(onNext => (_, _) => onNext(Unit.Default),
                h => window.ScalingChanged += h, h => window.ScalingChanged -= h),
            Observable.FromEventHandler<PixelPointEventArgs>(h => window.PositionChanged += h,
                h => window.PositionChanged -= h).Select(static _ => Unit.Default),
            // Wayland does not tell a window that it moved, and names its new screen only after its scaling and size
            // have changed, which Avalonia raises no event for. Not for an AutoFit window: it reaches onto the screen
            // beside it as it grows, and is not on that one for it
            WindowFunctions.PlacesWindows
                ? Observable.Empty<Unit>()
                : Observable.EveryValueChanged(this, static fitter => fitter._readScreen(), window.FrameProvider)
                    .Where(window, static (_, w) => w.WindowModeState.FitMode is not FitMode.AutoFit)
                    .Select(static _ => Unit.Default));

    // A Fixed Window fits its image to the room its content has, so it fits again when the content is laid out at
    // another size. An AutoFit window's content follows the window it sized itself, so it never listens
    private IDisposable FollowContentBounds(MainWindowViewModel vm)
    {
        var state = (Fitter: this, Vm: vm);
        var logFit = DebugHelper.LogError<(WindowFitter Fitter, MainWindowViewModel Vm)>(
            nameof(WindowFitter), nameof(FitIfFixedWindow));

        if (contentBounds is not null)
        {
            return contentBounds.Subscribe(state, static (_, s) => s.Fitter.FitIfFixedWindow(s.Vm), logFit);
        }

        var subscription = new SerialDisposable();
        void ObserveMainView()
        {
            if (window.UIHelper.GetMainView is { } view)
            {
                subscription.Disposable = view.GetObservable(Visual.BoundsProperty).ToObservable()
                    .Subscribe(state, static (_, s) => s.Fitter.FitIfFixedWindow(s.Vm), logFit);
            }
        }

        if (window.UIHelper.GetMainView is not null)
        {
            ObserveMainView();
            return subscription;
        }

        // The main view is created when the window opens
        void OnOpened(object? sender, EventArgs e)
        {
            window.Opened -= OnOpened;
            ObserveMainView();
        }

        window.Opened += OnOpened;
        return Disposable.Combine(subscription, Disposable.Create(() => window.Opened -= OnOpened));
    }

    private void FitIfFixedWindow(MainWindowViewModel vm)
    {
        if (vm.WindowModeState.CurrentValue.FitMode is FitMode.FixedWindow)
        {
            FitSoon();
        }
    }

    // Every tab of the window, not only the active one: a tab that shows a new image in the background, as when the
    // folder watcher replaces its shown file, reset its Zoom Factor, so its viewer must reset when it is shown again.
    // Tabs come and go on the UI thread, as the tab strip shows them
    private IDisposable FollowEveryTabsImages(MainWindowViewModel vm)
    {
        var tabs = vm.WindowTabs.Tabs.Value;
        var watched = new Dictionary<TabViewModel, IDisposable>();

        void Watch(TabViewModel tab)
        {
            if (watched.ContainsKey(tab))
            {
                return;
            }

            watched[tab] = tab.Shown.Subscribe((Fitter: this, Vm: vm, Tab: tab), static (change, s) =>
            {
                if (change is ShownChange.Image)
                {
                    s.Fitter.OnNewImage(s.Vm, s.Tab);
                }
            }, DebugHelper.LogError<(WindowFitter Fitter, MainWindowViewModel Vm, TabViewModel Tab)>(
                nameof(WindowFitter), nameof(OnNewImage)));
        }

        // Later, not as the tab is removed: a reorder removes a tab and inserts it again, and keeps what it owes
        void ForgetTabsThatLeft()
        {
            List<TabViewModel>? left = null;
            foreach (var tab in watched.Keys)
            {
                if (!tabs.Contains(tab))
                {
                    (left ??= []).Add(tab);
                }
            }

            if (left is null)
            {
                return;
            }

            foreach (var tab in left)
            {
                watched.Remove(tab, out var subscription);
                subscription?.Dispose();
                _tabsOwingNewImageFit.Remove(tab);
            }
        }

        void OnTabsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action is NotifyCollectionChangedAction.Reset)
            {
                foreach (var tab in tabs)
                {
                    Watch(tab);
                }
            }
            else if (e.NewItems is { } added)
            {
                foreach (TabViewModel tab in added)
                {
                    Watch(tab);
                }
            }

            if (e.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace
                or NotifyCollectionChangedAction.Reset)
            {
                Dispatcher.UIThread.Post(ForgetTabsThatLeft);
            }
        }

        foreach (var tab in tabs)
        {
            Watch(tab);
        }

        tabs.CollectionChanged += OnTabsChanged;
        return Disposable.Create(() =>
        {
            tabs.CollectionChanged -= OnTabsChanged;
            foreach (var subscription in watched.Values)
            {
                subscription.Dispose();
            }

            watched.Clear();
            _tabsOwingNewImageFit.Clear();
        });
    }

    // The tab may show its image on a thread-pool thread, as a Load does. Posted, never invoked, so that thread does
    // not wait for the window, and at the highest priority, so the Fit runs before work posted after the image showed
    private void OnNewImage(MainWindowViewModel vm, TabViewModel tab)
    {
        if (!ReferenceEquals(tab, vm.WindowTabs.ActiveTab.CurrentValue))
        {
            // Rare, and fits nothing: the tab is only marked as owing its Fit
            Dispatcher.UIThread.Post(() => FitNewImage(tab), DispatcherPriority.Send);
            return;
        }

        // Many images of the active tab, as a held key shows them, give one Fit
        var previous = Interlocked.Exchange(ref _tabWithNewImage, tab);
        if (previous is not null && !ReferenceEquals(previous, tab))
        {
            // Another tab's image whose Fit has not run yet, as when the user switched tabs meanwhile: it still owes it
            Dispatcher.UIThread.Post(() => FitNewImage(previous), DispatcherPriority.Send);
        }

        if (Interlocked.Exchange(ref _isFitForNewImagePending, 1) is not 0)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref _isFitForNewImagePending, 0);
            FitNewImage(Interlocked.Exchange(ref _tabWithNewImage, null));
        }, DispatcherPriority.Send);
    }

    private void FitNewImage(TabViewModel? tab)
    {
        if (_isDisposed || window.DataContext is not MainWindowViewModel vm || tab is null)
        {
            return;
        }

        // Owed until a Fit for the tab applies: the tab already reset its Zoom Factor, so its viewer must still reset
        // its control to meet it, also when this Fit cannot be made, or the tab is not shown, and a later Fit is the
        // first that applies for it. A tab closed or moved out meanwhile owes nothing
        if (!vm.WindowTabs.Tabs.Value.Contains(tab))
        {
            return;
        }

        _tabsOwingNewImageFit.Add(tab);
        if (!ReferenceEquals(tab, vm.WindowTabs.ActiveTab.CurrentValue) ||
            vm.WindowModeState.CurrentValue.Mode is WindowMode.Minimized ||
            window.WindowModeSwitcher.IsBetweenModes ||
            PixelSizes.Of(tab, vm.WindowTabs.SharedCache, ShowsPairBeside(tab, vm.WindowSettings)) is not { } sizes)
        {
            return;
        }

        Fit(vm, sizes);
    }

    /// <summary>
    /// Whether the window fits <paramref name="tab"/>'s pair beside each other, passing the second size: side-by-side
    /// does, and a comparison only in its synced mode, as the others stack the pair, so the window fits one image.
    /// Side-by-side is read from the window's <paramref name="settings"/> as they publish it, or the record's without
    /// them.
    /// </summary>
    internal static bool ShowsPairBeside(TabViewModel tab, WindowSettings? settings) =>
        tab.Comparison is { } c
            ? c.IsSynced.Value
            : settings?.IsSideBySide.CurrentValue ?? WindowSettings.IsSideBySideWithoutWindow(Settings);

    /// <summary>
    /// Fits the window to what it shows, once before the next frame however often it is asked.
    /// </summary>
    internal void FitSoon()
    {
        if (Interlocked.Exchange(ref _isFitBeforeFramePending, 1) is 0)
        {
            Dispatcher.UIThread.Post(() =>
            {
                Interlocked.Exchange(ref _isFitBeforeFramePending, 0);
                FitWhatIsShown(afterLayout: false);
            }, DispatcherPriority.Normal);
        }

        if (Interlocked.Exchange(ref _isFitAfterLayoutPending, 1) is 0)
        {
            Dispatcher.UIThread.Post(() =>
            {
                Interlocked.Exchange(ref _isFitAfterLayoutPending, 0);
                FitWhatIsShown(afterLayout: true);
            }, DispatcherPriority.Background);
        }
    }

    private void FitWhatIsShown(bool afterLayout)
    {
        if (_isDisposed || window.DataContext is not MainWindowViewModel { WindowTabs.ActiveTab.CurrentValue: { } tab } vm)
        {
            return;
        }

        var state = vm.WindowModeState.CurrentValue;
        // Nothing is resized while the window is minimized, and only a Fit that reads the laid-out view needs layout
        if (state.Mode is WindowMode.Minimized || window.WindowModeSwitcher.IsBetweenModes ||
            afterLayout && state.FitMode is not FitMode.FixedWindow)
        {
            return;
        }

        if (PixelSizes.Of(tab, vm.WindowTabs.SharedCache, ShowsPairBeside(tab, vm.WindowSettings)) is { } sizes)
        {
            Fit(vm, sizes);
        }
        else if (tab.CurrentView.Value is StartUpMenu menu)
        {
            TellDockTheUnusedSpace(double.NaN, double.NaN);
            FitStartUpMenu(menu);
        }
    }

    /// <summary>
    /// Sizes a tab's start-up menu so the window keeps its size: in an AutoFit window it fills the size the last
    /// image gave the window, less the Reserved Space as it is now, so the tab strip it shows takes room from the
    /// menu. An AutoFit window that is not shown yet and has fitted no image opens at the start-up menu's own size.
    /// Otherwise it stretches to fill the window. Call on the UI thread, before the menu is laid out, as when it
    /// is created.
    /// </summary>
    public void FitStartUpMenu(StartUpMenu menu)
    {
        if (window.DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (vm.WindowModeState.CurrentValue.FitMode is not FitMode.AutoFit)
        {
            menu.Width = menu.Height = double.NaN;
            return;
        }

        if (_fittedWindowSize is null && !window.IsVisible)
        {
            var (startUpWidth, startUpHeight) = ImageFitter.StartUpMenuWindowSize(_readScreen());
            _fittedWindowSize = new Size(startUpWidth, startUpHeight);
        }

        // Not the window's size as it is: it follows its content, so it may already have shrunk to an unsized menu
        var windowSize = _fittedWindowSize ?? window.ClientSize;
        if (windowSize.Width <= 0 || windowSize.Height <= 0)
        {
            return;
        }

        var (width, height) = ImageFitter.WindowAvailableArea(windowSize.Width, windowSize.Height,
            GetReservedSpace(vm, DockedTools()));
        menu.Width = width;
        menu.Height = height;
    }

    /// <summary>
    /// Fits the window to <paramref name="sizes"/> before it is shown, so it never appears at the wrong size.
    /// Call on the UI thread.
    /// </summary>
    /// <returns>Whether the window could be fitted.</returns>
    public bool FitBeforeShowing(PixelSizes sizes) =>
        window.DataContext is MainWindowViewModel vm && Fit(vm, sizes);

    /// <summary>
    /// Lets the window follow its content when AutoFit is on for it, also when there is no image to fit.
    /// </summary>
    public void FollowContent()
    {
        if (window.DataContext is MainWindowViewModel { WindowModeState.CurrentValue.AutoFit: true })
        {
            window.SizeToContent = SizeToContent.WidthAndHeight;
        }
    }

    /// <summary>
    /// Stops the window from following its content, before it becomes fullscreen or maximized, or turns AutoFit off.
    /// </summary>
    public void KeepSize()
    {
        window.SizeToContent = SizeToContent.Manual;
        if (window.DataContext is MainWindowViewModel vm)
        {
            vm.WindowMaxWidth.Value = vm.WindowMaxHeight.Value = double.NaN;
        }
    }

    // Published with the cause NewImage when it is the first Fit that applies for the active tab since that tab showed a
    // new image, whatever asked for it, as the switch to a tab that showed it in the background; else with Input
    private bool Fit(MainWindowViewModel vm, PixelSizes sizes)
    {
        var state = vm.WindowModeState.CurrentValue;
        var contentSize = _readContentSize();
        var screen = _readScreen();
        var input = new FitInput
        {
            ImageWidth = sizes.Width,
            ImageHeight = sizes.Height,
            SecondImageWidth = sizes.SecondWidth,
            SecondImageHeight = sizes.SecondHeight,
            QuarterTurns = sizes.QuarterTurns,
            Mode = state.FitMode,
            // The window's own values as published; nothing writes them to the record until the window closes
            ZoomToFit = vm.WindowSettings.IsZoomedToFit.CurrentValue,
            ScrollEnabled = vm.WindowSettings.IsScrollingEnabled.CurrentValue,
            WindowZoomFactor = WindowZoomFactor(vm),
            Screen = screen,
            ScreenMargin = vm.AppSettings.WindowMargin,
            WindowContentWidth = contentSize.Width,
            WindowContentHeight = contentSize.Height,
            ReservedSpace = GetReservedSpace(vm, DockedTools())
        };
        // A docked tool takes the Unused Space: the screen's beside an AutoFit window, else the window's beside the
        // image. Neither depends on the tools' width, so the dock takes its new width first, and the image is fitted
        // once, beside it
        if (state.FitMode is FitMode.AutoFit)
        {
            TellDockTheUnusedSpace(double.NaN, ImageFitter.UnusedScreenWidth(input));
        }
        else
        {
            TellDockTheUnusedSpace(ImageFitter.UsedWidth(input), double.NaN);
        }

        var tools = DockedTools();
        input = input with
        {
            // The content is laid out beside the width the tools took at the last layout until the next one
            WindowContentWidth = Math.Max(0,
                input.WindowContentWidth - (tools - (window.SharedToolDock?.LaidOutReservedWidth ?? tools))),
            ReservedSpace = input.ReservedSpace with { ToolWidth = tools }
        };
        var fit = ImageFitter.Fit(input);
        if (fit.WindowWidth is 0 || fit.WindowHeight is 0)
        {
            return false;
        }

        // A docked tool's least width holds the window wider than a very narrow image needs
        if (window.SharedToolDock?.LeastDockWidth.CurrentValue is { } least && fit.WindowWidth < least)
        {
            fit = fit with { WindowWidth = least };
        }

        _fittedScreen = screen;
        _fittedWindowSize = new Size(fit.WindowWidth, fit.WindowHeight);
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        tab.Zoom.SetFitScale(fit.Scale);
        vm.ScrollViewerWidth.Value = fit.ScrollViewerWidth;
        vm.ScrollViewerHeight.Value = fit.ScrollViewerHeight;
        vm.ImageWidth.Value = fit.Width;
        vm.ImageHeight.Value = fit.Height;
        vm.ViewportWidth.Value = fit.ViewportWidth > 0 ? fit.ViewportWidth : double.NaN;
        vm.ViewportHeight.Value = fit.ViewportHeight > 0 ? fit.ViewportHeight : double.NaN;
        vm.WindowGrowthLimit.Value = fit.WindowGrowthLimit;

        if (Math.Abs(fit.WindowWidth - window.ClientSize.Width) >= 1 ||
            Math.Abs(fit.WindowHeight - window.ClientSize.Height) >= 1)
        {
            OnResized();
        }

        if (!WindowFunctions.PlacesWindows)
        {
            _fitsBeforeLayout++;
            // Below the layout and what a Fit leaves for after it
            Dispatcher.UIThread.Post(() => _fitsBeforeLayout--, DispatcherPriority.Background);
        }

        Apply(vm, WindowSizingPlan.For(state.Mode, state.AutoFit, window.IsVisible, fit, screen,
            window.WindowModeSwitcher.WaitsForNativeState));
        var cause = _tabsOwingNewImageFit.Remove(tab) ? FitCause.NewImage : FitCause.Input;
        // A Fit posted before the window disposed its fitter still runs, and must not throw
        if (_fits.IsDisposed)
        {
            return true;
        }

        _fits.OnNext(new Fitted(fit, cause));
        return true;
    }

    // The Zoom Factor the window takes its size at, or 0 when zoom does not resize it (ADR-0047): only the image
    // viewer's zoom does, since the crop and the comparison zoom inside the window through controls of their own
    private static double WindowZoomFactor(MainWindowViewModel vm)
    {
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        return vm.WindowSettings.IsZoomResizingWindow.CurrentValue && tab.ViewKind.Value is TabViewKind.ImageViewer
            ? tab.Zoom.Factor
            : 0;
    }

    private void Apply(MainWindowViewModel vm, WindowSizingPlan plan)
    {
        window.SizeToContent = plan.SizeToContent;
        vm.WindowMaxWidth.Value = plan.MaxWidth;
        vm.WindowMaxHeight.Value = plan.MaxHeight;
        if (plan.Width is { } width)
        {
            window.Width = width;
        }
        if (plan.Height is { } height)
        {
            window.Height = height;
        }

        if (!plan.SettleToContentAfterRender)
        {
            return;
        }
        Dispatcher.UIThread.Post(() =>
        {
            window.SizeToContent = SizeToContent.WidthAndHeight;
            // Fixes weird window size bug where the window width is at a fixed value
            if (!double.IsNaN(window.Width))
            {
                window.Width = window.Height = double.NaN;
            }
        }, DispatcherPriority.Render);
    }

    private static ScreenSize ScreenOf(Window window, Size? usableArea)
    {
        if (window.Screens?.ScreenFromWindow(window) is not { } screen)
        {
            return usableArea is { } known && ScreenSize.IsRealSize(known.Width, known.Height)
                ? ScreenSize.OfArea(known.Width, known.Height)
                : NoScreen;
        }

        var scaling = screen.Scaling;
        var size = new ScreenSize
        {
            X = screen.Bounds.X / scaling,
            Y = screen.Bounds.Y / scaling,
            Width = screen.Bounds.Width / scaling,
            Height = screen.Bounds.Height / scaling,
            WorkingAreaX = screen.WorkingArea.X / scaling,
            WorkingAreaY = screen.WorkingArea.Y / scaling,
            WorkingAreaWidth = screen.WorkingArea.Width / scaling,
            WorkingAreaHeight = screen.WorkingArea.Height / scaling,
            Scaling = scaling
        };
        return usableArea is { } area ? size.LimitedTo(area.Width, area.Height) : size;
    }

    private void TellDockTheUnusedSpace(double imageUsedWidth, double unusedScreenWidth)
    {
        window.SharedToolDock?.SetUnusedSpace(imageUsedWidth, unusedScreenWidth);
    }

    // The room this window's Docked Tool Windows take, which is none in a window without a dock
    private double DockedTools() => window.SharedToolDock?.ReservedWidth.CurrentValue ?? 0;

    /// <param name="dockedToolsWidth">The width the window's Docked Tool Windows take.</param>
    internal static ReservedSpace GetReservedSpace(MainWindowViewModel vm, double dockedToolsWidth = 0)
    {
        var tab = vm.WindowTabs.ActiveTab.CurrentValue;
        var gallery = tab.Gallery;
        var (galleryWidth, galleryHeight) =
            GalleryDocking.ReservedBy(gallery.Appearance.Value, gallery.Switcher.IsDocked.CurrentValue);
        // A comparison's bar docks inside the gallery, at an edge of the view, so it takes room from the image too
        if (tab.ViewKind.Value is TabViewKind.Comparison && tab.Comparison is { } comparison)
        {
            var (barWidth, barHeight) =
                ComparisonBarDocking.ReservedBy(comparison.BarPosition.Value, comparison.BarExtent.Value);
            galleryWidth += barWidth;
            galleryHeight += barHeight;
        }

        // What the window shows, not the settings: hiding the interface hides the bottom bar but keeps its setting
        return ReservedSpace.For(vm.WindowTabs.Tabs.CurrentValue.Count, vm.Interface.Value, galleryWidth,
            galleryHeight) with { ToolWidth = dockedToolsWidth };
    }
}
