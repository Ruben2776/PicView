using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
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
public class GalleryAnimationControl : UserControl, IDisposable
{
    #region Fields and Properties

    private TabViewModel? TabViewModel => DataContext as TabViewModel;
    private Control? _parentControl;

    private DisposableBag _disposables;
    private NavigateAbleItemsViewer? _viewer;
    private VirtualizingGallery? _itemsPanel;

    /// <summary>
    /// The appearance this control shows. It starts closed, which is all a default record says.
    /// </summary>
    private GalleryAppearance _applied;

    /// <summary>The look actually on screen. When contracting, the gallery stays expanded until the tween ends.</summary>
    internal event Action<GalleryAppearance>? AppearanceApplied;

    public bool IsInAnimation { get; private set; }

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
        var scrollBar = expanded.HidesScrollBar
            ? 0
            : LayoutHelper.RoundLayoutSizeUp(new Size(SizeDefaults.VerticalScrollbarSize, 0), scale).Width;
        return Math.Max(0,
            _parentControl.Bounds.Width - border.Left - border.Right - scrollBar - margin.Left - margin.Right);
    }

    #endregion

    #region Constructors, Subscriptions & Setup

    protected GalleryAnimationControl()
    {
        Loaded += OnControlLoaded;
    }

    /// <summary>
    /// Follows the parent's size while the control is shown. The control is kept and attached again each time its tab
    /// is selected, unlike the set-up in <see cref="OnControlLoaded"/>, which is done once. Attached comes before the
    /// layout, so the parent reports the size it has by then, and before Loaded, so a tab already expanded when its
    /// view loads fills the parent.
    /// </summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        _parentControl = Parent as Control;
        _parentControl?.SizeChanged += ParentSizeChanged;
    }

    private void OnControlLoaded(object? sender, RoutedEventArgs e)
    {
        // The subscriptions last while the control is detached, so they are made on the first load only
        Loaded -= OnControlLoaded;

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
        Width = Height = 0; // Make sure it has no size before animation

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
                static async (change, self, ct) => await self.OnGalleryModeChanged(change, ct).ConfigureAwait(true),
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
    /// <param name="ct">Canceled when the control is disposed, which ends an animation where it is.</param>
    private async ValueTask OnGalleryModeChanged(GalleryModeChange change, CancellationToken ct)
    {
        while (true)
        {
            if (ct.IsCancellationRequested || IsInAnimation || TabViewModel is not { } tab)
            {
                return;
            }

            var from = _applied;
            var to = tab.Gallery.Appearance.Value;
            try
            {
                IsInAnimation = true;
                // A hidden overlay has no opening or closing slide. Expanding it still uses the normal transition.
                var togglingOverlay = from.IsOverlay && !to.IsShown || !from.IsShown && to.IsOverlay;
                if (!togglingOverlay && change.Animate && !Settings.Animation!.DisableGalleryAnimation &&
                    GalleryTransition.For(from.Mode, to.Mode) is { } transition)
                {
                    await Animate(from, to, transition, ct).ConfigureAwait(true);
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

        Apply(appearance);
        SetExtent(appearance);
        _itemsPanel?.InvalidateMeasure();
        _viewer?.ScrollToCenterOfCurrentItem();
    }

    private void ShowWithoutAnimation(GalleryAppearance appearance)
    {
        Apply(appearance);
        SetExtent(appearance);
        if (appearance.Mode is GalleryMode.Docked)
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
            IsVisible = false;
            _applied = appearance;
            AppearanceApplied?.Invoke(appearance);
            return;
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
        BorderThickness = ToThickness(appearance.Border);
        DockPanel.SetDock(this, GalleryDockPanel.GalleryDock(appearance.Dock));

        if (appearance.ScrollsHorizontally)
        {
            _viewer?.SetHorizontalScrolling(appearance.HidesScrollBar);
        }
        else
        {
            _viewer?.SetVerticalScrolling(appearance.HidesScrollBar);
        }

        IsVisible = true;
        _applied = appearance;
        AppearanceApplied?.Invoke(appearance);
    }

    /// <summary>
    /// Sizes the control for <paramref name="appearance"/>: its extent along the dock axis when docked, the parent's
    /// bounds on the axis that doesn't stretch when expanded, and nothing when closed.
    /// </summary>
    private void SetExtent(GalleryAppearance appearance)
    {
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
    private async Task Animate(GalleryAppearance from, GalleryAppearance to, GalleryTransition transition,
        CancellationToken ct)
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
                AnimationsHelper.WidthAnimation(startWidth, endWidth, transition.Speed).RunAsync(this, ct),
                AnimationsHelper.HeightAnimation(startHeight, endHeight, transition.Speed).RunAsync(this, ct));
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
                ? AnimationsHelper.HeightAnimation(startHeight, endHeight, transition.Speed).RunAsync(this, ct)
                : AnimationsHelper.WidthAnimation(startWidth, endWidth, transition.Speed).RunAsync(this, ct);
        }

        await tween.ConfigureAwait(true);
        if (ct.IsCancellationRequested)
        {
            return;
        }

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

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        _parentControl?.SizeChanged -= ParentSizeChanged;
    }

    /// <summary>
    /// Stops following the tab's gallery, which outlives this control. A control disposed before it loads never starts.
    /// </summary>
    public virtual void Dispose()
    {
        Loaded -= OnControlLoaded;
        _disposables.Dispose();
        GC.SuppressFinalize(this);
    }

    #endregion
}
