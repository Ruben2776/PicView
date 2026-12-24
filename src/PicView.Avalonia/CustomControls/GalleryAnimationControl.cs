using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using PicView.Avalonia.Animations;
using PicView.Avalonia.Gallery;
using PicView.Core.DebugTools;
using PicView.Core.Gallery;
using PicView.Core.Sizing;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.CustomControls;

/// <summary>
/// Shows the Gallery Appearance of its tab's gallery, and animates from one to the next when the tab's switcher says
/// to. It works out nothing about the look itself: <see cref="GalleryViewModel.Appearance"/> does.
/// </summary>
public class GalleryAnimationControl : UserControl
{
    #region Fields and Properties

    private TabViewModel? TabViewModel => DataContext as TabViewModel;
    private Control? _parentControl;

    private DisposableBag _disposables;
    private NavigateAbleItemsViewer? _viewer;
    private VirtualizingGallery? _itemsPanel;

    private const double OverlaySlideDistance = 24;
    private const double OverlayAnimationSeconds = 0.18;

    /// <summary>
    /// The appearance this control shows. It starts closed, which is all a default record says.
    /// </summary>
    private GalleryAppearance _applied;

    /// <summary>
    /// Whether an Auto-hide overlay gallery is currently revealed on screen. Starts hidden until hover activates it.
    /// </summary>
    private bool _isOverlayRevealed;

    private CancellationTokenSource? _overlayAnimCts;

    public bool IsInAnimation { get; private set; }

    /// <summary>
    /// Whether this control is currently operating in Auto-hide overlay mode.
    /// </summary>
    public bool IsOverlayActive => _applied is { IsShown: true, IsOverlay: true };

    /// <summary>
    /// Whether the Auto-hide overlay gallery is currently revealed and interactive.
    /// </summary>
    public bool IsOverlayRevealed => IsOverlayActive && _isOverlayRevealed;

    /// <summary>
    /// The dock edge of the currently applied appearance, used by <see cref="GalleryAutoHideHandler"/>.
    /// </summary>
    internal GalleryDockPosition ActiveOverlayDock => _applied.Dock;

    /// <summary>
    /// The width the panel gets once the Expanded Gallery fills the parent, for locking the wrap while the gallery
    /// grows or shrinks. Layout rounds the scroll bar up, and each margin on its own, to whole device pixels, so each
    /// part is rounded the same way here: rounding their sum is a device pixel off at 125% and 150%, and one pixel of
    /// width reshuffles a masonry.
    /// </summary>
    internal double GetExpandedWrapWidth(GalleryAppearance expanded)
    {
        if (_parentControl is null)
        {
            return double.NaN;
        }

        var scale = LayoutHelper.GetLayoutScale(this);
        var margin = LayoutHelper.RoundLayoutThickness(ToThickness(expanded.Margin), scale);
        var border = LayoutHelper.RoundLayoutThickness(ToThickness(expanded.Border), scale);
        var scrollBar = LayoutHelper.RoundLayoutSizeUp(new Size(SizeDefaults.VerticalScrollbarSize, 0), scale).Width;
        return Math.Max(0,
            _parentControl.Bounds.Width - border.Left - border.Right - scrollBar - margin.Left - margin.Right);
    }

    #endregion

    #region Constructors, Subscriptions & Setup

    protected GalleryAnimationControl()
    {
        Loaded += OnControlLoaded;
    }

    private void OnControlLoaded(object? sender, RoutedEventArgs e)
    {
        _viewer = this.FindControl<NavigateAbleItemsViewer>("GalleryItemsControl");

        if (_viewer?.ItemsPanelRoot is VirtualizingGallery panel)
        {
            _itemsPanel = panel;
        }
        else
        {
            DebugHelper.LogDebug(nameof(GalleryAnimationControl), nameof(OnControlLoaded), "Could not find ItemsControl.ItemsPanelRoot");
        }

        IsVisible = false; // Don't take up space initially
        IsHitTestVisible = false;
        Width = Height = 0; // Make sure it has no size before animation

        // Before the subscriptions, so a tab already expanded when its view loads fills the parent
        _parentControl = Parent as Control;
        _parentControl.SizeChanged += ParentSizeChanged;

        SetupSubscriptions();
    }

    private void SetupSubscriptions()
    {
        if (TabViewModel is not { } tab)
        {
            return;
        }

        // Follow the tab's switcher. A Single Image can hide the gallery from a background thread, and a change during
        // an animation is dropped, since the animation catches up when it ends
        tab.Gallery.Switcher.Changes
            .ObserveOnUIThreadDispatcher()
            .SubscribeAwait(this,
                static async (change, self, _) => await self.OnGalleryModeChanged(change).ConfigureAwait(true),
                DebugHelper.LogError<GalleryAnimationControl>(
                    nameof(GalleryAnimationControl), nameof(OnGalleryModeChanged)),
                AwaitOperation.Drop)
            .AddTo(ref _disposables);

        // The size sliders, the stretch combos, the dock edge and the item spacing, in the mode already shown
        tab.Gallery.Appearance.AsObservable()
            .Skip(1)
            .ObserveOnUIThreadDispatcher()
            .Subscribe(OnAppearanceChanged, DebugHelper.LogError(nameof(GalleryAnimationControl), nameof(OnAppearanceChanged)))
            .AddTo(ref _disposables);

        // Show what the switcher already shows, such as a gallery started docked (ADR-0005), without animation. It is
        // read after subscribing, so a change made from a background thread meanwhile is either read here or followed
        if (tab.Gallery.Appearance.Value is { IsShown: true } shown)
        {
            ShowWithoutAnimation(shown);
        }
    }

    #endregion

    #region Logic & Layout

    /// <summary>
    /// Shows a change the tab's switcher published, animated or not as it says. A change that arrives during an
    /// animation is caught up without animation once the animation ends, as is any other change to the appearance.
    /// </summary>
    private async ValueTask OnGalleryModeChanged(GalleryModeChange change)
    {
        while (true)
        {
            if (IsInAnimation || TabViewModel is not { } tab)
            {
                return;
            }

            var from = _applied;
            var to = tab.Gallery.Appearance.Value;
            try
            {
                IsInAnimation = true;
                if (to.IsOverlay)
                {
                    // Auto-hide overlay starts hidden until hover reveals it; when returning from Expanded, shrink
                    // straight to hidden over the full content panel instead of docking into layout space
                    _isOverlayRevealed = false;
                    if (change.Animate && from.Mode is GalleryMode.Expanded &&
                        !Settings.Animation!.DisableGalleryAnimation &&
                        GalleryTransition.For(GalleryMode.Expanded, GalleryMode.Closed) is { } closeTransition)
                    {
                        GalleryOverlayDockPanel.SetIsOverlay(this, true);
                        await Animate(from, to with { IsShown = false, Mode = GalleryMode.Closed, Extent = 0 },
                            closeTransition).ConfigureAwait(true);
                    }

                    ShowWithoutAnimation(to);
                }
                else if (change.Animate && !Settings.Animation!.DisableGalleryAnimation &&
                    GalleryTransition.For(from.Mode, to.Mode) is { } transition)
                {
                    await Animate(from, to, transition).ConfigureAwait(true);
                }
                else
                {
                    ShowWithoutAnimation(to);
                    if (change.Animate && to.IsShown && Settings.Animation!.DisableGalleryAnimation)
                    {
                        // Animation is off: end where the animation would, with the current item in view
                        _viewer?.ScrollToCenterOfCurrentItem();
                    }
                }
            }
            catch (Exception ex)
            {
                // Fallback
                _itemsPanel?.WrapWidthOverride = double.NaN;
                Apply(to);
                SetExtent(to);
                DebugHelper.LogDebug(nameof(GalleryAnimationControl), nameof(OnGalleryModeChanged), ex);
            }
            finally
            {
                IsInAnimation = false;
            }

            if (_applied != tab.Gallery.Appearance.Value)
            {
                change = new GalleryModeChange(_applied.Mode, tab.Gallery.Appearance.Value.Mode, false);
                continue;
            }

            break;
        }
    }

    /// <summary>
    /// Shows a new appearance in the mode already shown. One in another mode waits for its mode change, and one during
    /// an animation is caught up once it ends.
    /// </summary>
    private void OnAppearanceChanged(GalleryAppearance appearance)
    {
        if (IsInAnimation || appearance.Mode != _applied.Mode || appearance == _applied)
        {
            return;
        }

        if (!appearance.IsShown)
        {
            Apply(appearance);
            return;
        }

        if (appearance.IsOverlay != _applied.IsOverlay)
        {
            CancelOverlayAnimation();
            ResetOverlayVisualState();
            _isOverlayRevealed = false;
        }

        Apply(appearance);
        SetExtent(appearance);
        _itemsPanel?.InvalidateMeasure();
        if (!appearance.IsOverlay || _isOverlayRevealed)
        {
            _viewer?.ScrollToCenterOfCurrentItem();
        }
    }

    /// <summary>
    /// Shows or hides an Auto-hide overlay gallery without changing its <see cref="GalleryMode"/> or touching sibling
    /// layout bounds. Animates smoothly with slide and fade unless <see cref="Core.Config.AnimationSettings.DisableGalleryAnimation"/>
    /// is enabled. Does nothing when the gallery is not in overlay mode.
    /// </summary>
    public void SetOverlayRevealed(bool revealed)
    {
        if (!IsOverlayActive || _isOverlayRevealed == revealed)
        {
            return;
        }

        _isOverlayRevealed = revealed;
        CancelOverlayAnimation();

        if (Settings.Animation?.DisableGalleryAnimation == true)
        {
            ApplyOverlayStateImmediately(revealed);
            return;
        }

        var cts = new CancellationTokenSource();
        _overlayAnimCts = cts;
        _ = AnimateOverlayAsync(revealed, cts);
    }

    private void ApplyOverlayStateImmediately(bool revealed)
    {
        ResetOverlayVisualState();
        IsVisible = revealed;
        IsHitTestVisible = revealed;
        SetExtent(_applied);
        if (revealed)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _viewer?.ScrollToCenterOfCurrentItem();
            }, DispatcherPriority.Render);
        }
    }

    private async Task AnimateOverlayAsync(bool revealed, CancellationTokenSource cts)
    {
        var token = cts.Token;
        try
        {
            var (hiddenX, hiddenY) = OverlaySlideOffset(_applied.Dock);
            var transform = EnsureOverlayTransform();

            if (revealed)
            {
                var wasVisible = IsVisible;
                SetExtent(_applied);
                if (!wasVisible)
                {
                    Opacity = 0;
                    transform.X = hiddenX;
                    transform.Y = hiddenY;
                }

                IsVisible = true;
                IsHitTestVisible = true;
                Dispatcher.UIThread.Post(() =>
                {
                    _viewer?.ScrollToCenterOfCurrentItem();
                }, DispatcherPriority.Render);

                await Task.WhenAll(
                    AnimationsHelper.OpacityAnimation(Opacity, 1, OverlayAnimationSeconds).RunAsync(this, token),
                    AnimationsHelper.CenteringAnimation(transform.X, transform.Y, 0, 0, OverlayAnimationSeconds)
                        .RunAsync(transform, token)).ConfigureAwait(true);

                if (!token.IsCancellationRequested && _isOverlayRevealed && IsOverlayActive)
                {
                    Opacity = 1;
                    transform.X = 0;
                    transform.Y = 0;
                }
            }
            else
            {
                // Release pointer capture / hit-testing immediately so clicks reach the image while fading out
                IsHitTestVisible = false;

                if (IsVisible)
                {
                    await Task.WhenAll(
                        AnimationsHelper.OpacityAnimation(Opacity, 0, OverlayAnimationSeconds).RunAsync(this, token),
                        AnimationsHelper.CenteringAnimation(transform.X, transform.Y, hiddenX, hiddenY, OverlayAnimationSeconds)
                            .RunAsync(transform, token)).ConfigureAwait(true);
                }

                if (!token.IsCancellationRequested && !_isOverlayRevealed && IsOverlayActive)
                {
                    IsVisible = false;
                    ResetOverlayVisualState();
                    SetExtent(_applied);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by an opposite reveal/hide or mode transition
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(GalleryAnimationControl), nameof(AnimateOverlayAsync), ex);
            if (!token.IsCancellationRequested && IsOverlayActive)
            {
                ApplyOverlayStateImmediately(_isOverlayRevealed);
            }
        }
        finally
        {
            if (ReferenceEquals(_overlayAnimCts, cts))
            {
                _overlayAnimCts = null;
                cts.Dispose();
            }
        }
    }

    private TranslateTransform EnsureOverlayTransform()
    {
        if (RenderTransform is TranslateTransform existing)
        {
            return existing;
        }

        var transform = new TranslateTransform();
        RenderTransform = transform;
        return transform;
    }

    private void ResetOverlayVisualState()
    {
        Opacity = 1;
        if (RenderTransform is TranslateTransform transform)
        {
            transform.X = 0;
            transform.Y = 0;
        }
    }

    private void CancelOverlayAnimation()
    {
        var cts = _overlayAnimCts;
        if (cts is null)
        {
            return;
        }

        _overlayAnimCts = null;
        try
        {
            cts.Cancel();
            cts.Dispose();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed
        }
    }

    private static (double X, double Y) OverlaySlideOffset(GalleryDockPosition dock) => dock switch
    {
        GalleryDockPosition.Top => (0, -OverlaySlideDistance),
        GalleryDockPosition.Left => (-OverlaySlideDistance, 0),
        GalleryDockPosition.Right => (OverlaySlideDistance, 0),
        _ => (0, OverlaySlideDistance)
    };

    private void ShowWithoutAnimation(GalleryAppearance appearance)
    {
        Apply(appearance);
        SetExtent(appearance);
        if (appearance.Mode is GalleryMode.Docked && (!appearance.IsOverlay || _isOverlayRevealed))
        {
            Dispatcher.UIThread.Post(() =>
            {
                _viewer?.ScrollToCenterOfCurrentItem();
            }, DispatcherPriority.Render);
        }
    }

    /// <summary>
    /// Shows <paramref name="appearance"/>, apart from its extent. A closed one only hides the gallery, and leaves the
    /// rest as it was.
    /// </summary>
    private void Apply(GalleryAppearance appearance)
    {
        if (!appearance.IsShown)
        {
            CancelOverlayAnimation();
            ResetOverlayVisualState();
            _isOverlayRevealed = false;
            GalleryOverlayDockPanel.SetIsOverlay(this, false);
            IsVisible = false;
            IsHitTestVisible = false;
            _applied = appearance;
            return;
        }

        if (!appearance.IsOverlay)
        {
            CancelOverlayAnimation();
            ResetOverlayVisualState();
        }

        var expanded = appearance.Mode is GalleryMode.Expanded;
        var showsTiles = GalleryDisplayModes.ShowsTiles(appearance.DisplayMode);

        if (_itemsPanel is { } panel)
        {
            panel.ItemHeight = appearance.ItemHeight;
            panel.ItemWidth = appearance.ItemWidth;
            panel.ItemSpacing = appearance.ItemSpacing;
            panel.Orientation = appearance.Orientation is GalleryOrientation.Horizontal
                ? Orientation.Horizontal
                : Orientation.Vertical;
            panel.IsExpanded = appearance.Wraps;
            panel.Margin = ToThickness(appearance.Margin);
            panel.ThumbnailStretch = GalleryThumbnailStretch.ToStretch(appearance.Stretch);
            panel.DisplayMode = appearance.DisplayMode;
            // The Expanded Gallery scrolls down from the top; a docked strip is centered across its thickness
            panel.VerticalAlignment = expanded ? VerticalAlignment.Top : VerticalAlignment.Center;
        }

        // What the styles in GalleryView.axaml tell the layouts apart by. A Docked or Closed record is in Grid, so
        // the mode is asked too
        Classes.Set("expanded", expanded);
        Classes.Set("tiles", showsTiles);
        Classes.Set("grid", expanded && appearance.DisplayMode is GalleryDisplayMode.Grid);
        // The edge a Docked Gallery is at, for the Gallery Items' tooltips. Bottom, like Grid, needs no class
        var docked = appearance.Mode is GalleryMode.Docked;
        Classes.Set("dockTop", docked && appearance.Dock is GalleryDockPosition.Top);
        Classes.Set("dockLeft", docked && appearance.Dock is GalleryDockPosition.Left);
        Classes.Set("dockRight", docked && appearance.Dock is GalleryDockPosition.Right);
        GalleryOverlayDockPanel.SetIsOverlay(this, appearance.IsOverlay);
        BorderThickness = ToThickness(appearance.Border);
        DockPanel.SetDock(this, appearance.Dock switch
        {
            GalleryDockPosition.Top => Dock.Top,
            GalleryDockPosition.Left => Dock.Left,
            GalleryDockPosition.Right => Dock.Right,
            _ => Dock.Bottom
        });

        if (appearance.ScrollsHorizontally)
        {
            _viewer?.SetHorizontalScrolling();
        }
        else
        {
            _viewer?.SetVerticalScrolling();
        }

        var visible = !appearance.IsOverlay || _isOverlayRevealed;
        IsVisible = visible;
        IsHitTestVisible = visible;
        _applied = appearance;
    }

    /// <summary>
    /// Sizes the control for <paramref name="appearance"/>: its extent along the dock axis when docked, the parent's
    /// bounds on the axis that doesn't stretch when expanded, and nothing when closed.
    /// </summary>
    private void SetExtent(GalleryAppearance appearance)
    {
        if (appearance.IsOverlay && !_isOverlayRevealed)
        {
            Width = Height = 0;
            return;
        }

        var horizontalDock = appearance.Dock is GalleryDockPosition.Top or GalleryDockPosition.Bottom;
        switch (appearance.Mode)
        {
            case GalleryMode.Docked when horizontalDock:
                Width = double.NaN;
                Height = appearance.Extent;
                break;
            case GalleryMode.Docked:
                Width = appearance.Extent;
                Height = double.NaN;
                break;
            case GalleryMode.Expanded when _parentControl is null:
                break;
            case GalleryMode.Expanded when horizontalDock:
                Width = double.NaN;
                Height = _parentControl.Bounds.Height;
                break;
            case GalleryMode.Expanded:
                Width = _parentControl.Bounds.Width;
                Height = double.NaN;
                break;
            default:
                Width = Height = 0;
                break;
        }
    }

    private static Thickness ToThickness(GalleryInsets insets) =>
        new(insets.Left, insets.Top, insets.Right, insets.Bottom);

    private void ParentSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        // Keep the layout correct when the view is resized. An animation sets the final extent itself once its tween
        // ends: closing to Docked keeps Expanded's look until then, and the window fitting itself to the docked gallery
        // as the tween lands would otherwise fill the parent again for a moment
        if (_applied.Mode is GalleryMode.Expanded && !IsInAnimation)
        {
            SetExtent(_applied);
        }
    }

    #endregion

    #region Animations

    /// <summary>
    /// Animates from <paramref name="from"/> to <paramref name="to"/> as <paramref name="transition"/> says.
    /// </summary>
    private async Task Animate(GalleryAppearance from, GalleryAppearance to, GalleryTransition transition)
    {
        // 1. The new look, unless it comes at the end
        if (to.IsShown && !transition.AppliesLookAtEnd)
        {
            Apply(to);
        }

        // 2. Wrap as the Expanded Gallery does once it fills the parent, so it doesn't rewrap while it grows or shrinks
        if (transition.LocksWrap && _itemsPanel is not null)
        {
            _itemsPanel.WrapWidthOverride = GetExpandedWrapWidth(to.Mode is GalleryMode.Expanded ? to : from);
        }

        // The current item, in the new look
        if (to.IsShown && !transition.AppliesLookAtEnd)
        {
            if (from.Mode is GalleryMode.Closed && to.Mode is GalleryMode.Docked)
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    _viewer?.ScrollToCenterOfCurrentItem();
                }, DispatcherPriority.Background);
            }
            else
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _viewer?.ScrollToCenterOfCurrentItem();
                }, DispatcherPriority.Render);
            }
        }

        // 3. The tween, from the current extent to the target's
        var startWidth = from.IsShown ? Bounds.Width : 0;
        var startHeight = from.IsShown ? Bounds.Height : 0;
        var endWidth = TweenTarget(to, horizontal: false);
        var endHeight = TweenTarget(to, horizontal: true);
        Task tween;
        if (transition.TweensBothAxes)
        {
            Width = startWidth;
            Height = startHeight;
            tween = Task.WhenAll(
                AnimationsHelper.WidthAnimation(startWidth, endWidth, transition.Speed).RunAsync(this),
                AnimationsHelper.HeightAnimation(startHeight, endHeight, transition.Speed).RunAsync(this));
        }
        else
        {
            var tweensHeight = to.Dock is GalleryDockPosition.Top or GalleryDockPosition.Bottom;
            if (tweensHeight)
            {
                Width = to.IsShown ? double.NaN : Width;
                Height = startHeight;
            }
            else
            {
                Width = startWidth;
                Height = to.IsShown ? double.NaN : Height;
            }

            tween = tweensHeight
                ? AnimationsHelper.HeightAnimation(startHeight, endHeight, transition.Speed).RunAsync(this)
                : AnimationsHelper.WidthAnimation(startWidth, endWidth, transition.Speed).RunAsync(this);
        }

        await tween.ConfigureAwait(true);

        // 4. The final extent
        SetExtent(to);

        // 5. The new look when it comes at the end, or hidden
        if (!to.IsShown || transition.AppliesLookAtEnd)
        {
            Apply(to);
        }

        // 6. Unlock the wrap and remeasure to match the final bounds
        if (transition.LocksWrap && _itemsPanel is not null)
        {
            _itemsPanel.WrapWidthOverride = double.NaN;
            _itemsPanel.InvalidateMeasure();
        }

        // 7. The current item, where the gallery ended up
        if (to.IsShown)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                _viewer?.ScrollToCenterOfCurrentItem();
            }, DispatcherPriority.Render);
        }
    }

    /// <summary>
    /// Where the tween ends on one axis: the parent's bounds when expanded, the extent when docked, and 0 when closed.
    /// </summary>
    private double TweenTarget(GalleryAppearance to, bool horizontal)
    {
        return to.Mode switch
        {
            GalleryMode.Expanded when horizontal => _parentControl?.Bounds.Height ?? 0,
            GalleryMode.Expanded => _parentControl?.Bounds.Width ?? 0,
            GalleryMode.Docked => to.Extent,
            _ => 0
        };
    }

    #endregion

    #region Cleanup

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        base.OnUnloaded(e);
        CancelOverlayAnimation();

        if (_parentControl != null)
        {
            _parentControl.SizeChanged -= ParentSizeChanged;
        }

        Loaded -= OnControlLoaded;
    }

    #endregion
}
