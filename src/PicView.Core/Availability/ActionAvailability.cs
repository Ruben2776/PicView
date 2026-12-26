using PicView.Core.DebugTools;
using PicView.Core.Svg;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Core.Availability;

/// <summary>
/// Whether each Action can run for a Main Window's active Tab (ADR-0054): one answer per <see cref="ActionRule"/>,
/// derived from the Tab's inputs, the window's settings and the global ones. Nothing outside it writes the answers.
/// </summary>
/// <remarks>
/// It follows the active Tab the way the Tab follows its own navigation inputs (ADR-0017): every input it subscribes
/// to calls one <see cref="Derive"/>, which reads the current values and writes each answer. R3 does not notify an
/// equal value, so a navigation step that changes no answer notifies nothing.
/// <para>
/// One thread at a time writes the answers, and it holds no lock while it does, so a subscriber is notified with
/// nothing held. A <see cref="Derive"/> call marks the answers stale; if another call is writing them, it returns, and
/// that call derives again from the inputs as they are then. So an input changed by a subscriber, or on another thread
/// at the same moment, still ends with the last values' answers once the loop settles. Until then a subscriber can see
/// an answer from inputs that have since changed, written earlier in the same pass.
/// </para>
/// <para>
/// A thread whose input change another thread's loop picks up returns before the answers reflect it. So an answer
/// read right after changing an input reflects that change only if no other thread was writing the answers.
/// </para>
/// </remarks>
public sealed class ActionAvailability : IDisposable
{
    private readonly MainWindowViewModel _window;
    // Guards the Tab's subscriptions only; never held while the answers are written
    private readonly Lock _gate = new();
    private readonly IDisposable _windowInputs;
    private IDisposable? _tabInputs;
    private volatile bool _isDisposed;

    // 1 while one call writes the answers; whoever disposes them takes it and keeps it
    private int _deriving;

    // 1 when an input changed since the answers were last derived
    private int _isStale;

    private int _deriveCount;

    private readonly BindableReactiveProperty<bool> _hasFile = new();
    private readonly BindableReactiveProperty<bool> _hasImage = new();
    private readonly BindableReactiveProperty<bool> _canSave = new();
    private readonly BindableReactiveProperty<bool> _canCopyImage = new();
    private readonly BindableReactiveProperty<bool> _canSort = new();
    private readonly BindableReactiveProperty<bool> _canZoom = new();
    private readonly BindableReactiveProperty<bool> _canResetZoom = new();
    private readonly BindableReactiveProperty<bool> _canTransform = new();
    private readonly BindableReactiveProperty<bool> _canCrop = new();
    private readonly BindableReactiveProperty<bool> _canPanorama = new();
    private readonly BindableReactiveProperty<bool> _canPrint = new();
    private readonly BindableReactiveProperty<bool> _canResize = new();
    private readonly BindableReactiveProperty<bool> _canOptimize = new();
    private readonly BindableReactiveProperty<bool> _showsCloseImage = new();

    /// <summary>
    /// Follows <paramref name="window"/>'s active Tab, its settings and the global settings. Created by the window
    /// once its tabs and settings exist.
    /// </summary>
    internal ActionAvailability(MainWindowViewModel window)
    {
        _window = window;
        var settings = window.WindowSettings;
        var logDerive = DebugHelper.LogError<ActionAvailability>(nameof(ActionAvailability), nameof(Derive));
        // Each subscription derives once with the current value as it subscribes, so the answers start current
        _windowInputs = Disposable.Combine(
            window.WindowTabs.ActiveTab.Subscribe(this, static (tab, self) => self.FollowTab(tab),
                DebugHelper.LogError<ActionAvailability>(nameof(ActionAvailability), nameof(FollowTab))),
            settings.IsScrollingEnabled.Subscribe(this, static (_, self) => self.Derive(), logDerive),
            settings.IsSideBySide.Subscribe(this, static (_, self) => self.Derive(), logDerive),
            window.IsEditableTitlebarOpen.Subscribe(this, static (_, self) => self.Derive(), logDerive),
            // Null for a window built with null collaborators (tests), which counts as not following
            window.AppSettings?.WhenActive(this, static (global, self) =>
                global.IsFollowingSystemSorting.Skip(1).Subscribe(self, static (_, self) => self.Derive(),
                    DebugHelper.LogError<ActionAvailability>(nameof(ActionAvailability), nameof(Derive))))
            ?? Disposable.Empty);
    }

    /// <inheritdoc cref="ActionRule.HasFile"/>
    public IReadOnlyBindableReactiveProperty<bool> HasFile => _hasFile;

    /// <inheritdoc cref="ActionRule.HasImage"/>
    public IReadOnlyBindableReactiveProperty<bool> HasImage => _hasImage;

    /// <inheritdoc cref="ActionRule.CanSave"/>
    public IReadOnlyBindableReactiveProperty<bool> CanSave => _canSave;

    /// <inheritdoc cref="ActionRule.CanCopyImage"/>
    public IReadOnlyBindableReactiveProperty<bool> CanCopyImage => _canCopyImage;

    /// <inheritdoc cref="ActionRule.CanSort"/>
    public IReadOnlyBindableReactiveProperty<bool> CanSort => _canSort;

    /// <inheritdoc cref="ActionRule.CanZoom"/>
    public IReadOnlyBindableReactiveProperty<bool> CanZoom => _canZoom;

    /// <inheritdoc cref="ActionRule.CanResetZoom"/>
    public IReadOnlyBindableReactiveProperty<bool> CanResetZoom => _canResetZoom;

    /// <inheritdoc cref="ActionRule.CanTransform"/>
    public IReadOnlyBindableReactiveProperty<bool> CanTransform => _canTransform;

    /// <inheritdoc cref="ActionRule.CanCrop"/>
    public IReadOnlyBindableReactiveProperty<bool> CanCrop => _canCrop;

    /// <inheritdoc cref="ActionRule.CanPanorama"/>
    public IReadOnlyBindableReactiveProperty<bool> CanPanorama => _canPanorama;

    /// <inheritdoc cref="ActionRule.CanPrint"/>
    public IReadOnlyBindableReactiveProperty<bool> CanPrint => _canPrint;

    /// <inheritdoc cref="ActionRule.CanResize"/>
    public IReadOnlyBindableReactiveProperty<bool> CanResize => _canResize;

    /// <inheritdoc cref="ActionRule.CanOptimize"/>
    public IReadOnlyBindableReactiveProperty<bool> CanOptimize => _canOptimize;

    /// <inheritdoc cref="ActionRule.ShowsCloseImage"/>
    public IReadOnlyBindableReactiveProperty<bool> ShowsCloseImage => _showsCloseImage;

    /// <summary>
    /// How many times an input asked for the answers to be derived, even after Dispose: a test seam for what the module
    /// still follows.
    /// </summary>
    internal int DeriveCount => Volatile.Read(ref _deriveCount);

    /// <summary>
    /// Whether <paramref name="action"/>, one of <see cref="Keybindings.Actions"/>, can run now: the current answer of
    /// its rule, the active Tab's own flag for the navigation Actions, false while there is no open Tab, and true for an
    /// Action with no rule.
    /// </summary>
    public bool Allows(string action) =>
        ActionRules.RuleOf(action) switch
        {
            ActionRule.Always => true,
            ActionRule.CanNavigateForwards => _window.WindowTabs.ActiveTab.CurrentValue is { IsDisposed: false } tab &&
                                              tab.CanNavigateForwards.Value,
            ActionRule.CanNavigateBackwards => _window.WindowTabs.ActiveTab.CurrentValue is { IsDisposed: false } tab &&
                                               tab.CanNavigateBackwards.Value,
            var rule => AnswerOf(rule).CurrentValue
        };

    /// <summary>
    /// The answer <see cref="Allows"/> gives for <paramref name="action"/>, now and after each change, across tab
    /// switches.
    /// </summary>
    public Observable<bool> Watch(string action)
    {
        var rule = ActionRules.RuleOf(action);
        if (rule is ActionRule.Always)
        {
            return Observable.Return(true);
        }

        return ActionRules.IsNavigation(rule)
            ? WatchActiveTab(rule, NavigationFlag).DistinctUntilChanged()
            : AnswerOf(rule);
    }

    // What watch gives for the active Tab, switching with it; false while there is none, as while a window closes
    internal Observable<bool> WatchActiveTab<TState>(TState state, Func<TabViewModel, TState, Observable<bool>> watch) =>
        _window.WindowTabs.ActiveTab
            .Select((state, watch), static (tab, x) =>
                tab is null || tab.IsDisposed ? Observable.Return(false) : x.watch(tab, x.state))
            .Switch();

    // The Tab's own flag for one of the two navigation rules
    internal static Observable<bool> NavigationFlag(TabViewModel tab, ActionRule rule) =>
        rule is ActionRule.CanNavigateForwards
            ? tab.CanNavigateForwards.AsObservable()
            : tab.CanNavigateBackwards.AsObservable();

    /// <summary>
    /// Derives every answer again from the inputs as they are now: for an input no subscription follows, such as the
    /// shown model's panorama, read before a view that shows the answers opens.
    /// </summary>
    public void Refresh()
    {
        if (_isDisposed)
        {
            return;
        }

        Derive();
    }

    private BindableReactiveProperty<bool> AnswerOf(ActionRule rule) =>
        rule switch
        {
            ActionRule.HasFile => _hasFile,
            ActionRule.HasImage => _hasImage,
            ActionRule.CanSave => _canSave,
            ActionRule.CanCopyImage => _canCopyImage,
            ActionRule.CanSort => _canSort,
            ActionRule.CanZoom => _canZoom,
            ActionRule.CanResetZoom => _canResetZoom,
            ActionRule.CanTransform => _canTransform,
            ActionRule.CanCrop => _canCrop,
            ActionRule.CanPanorama => _canPanorama,
            ActionRule.CanPrint => _canPrint,
            ActionRule.CanResize => _canResize,
            ActionRule.CanOptimize => _canOptimize,
            ActionRule.ShowsCloseImage => _showsCloseImage,
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, "The rule has no answer here.")
        };

    // Replaces the previous Tab's inputs with this Tab's; a closed Tab has none to follow
    private void FollowTab(TabViewModel? tab)
    {
        if (_isDisposed)
        {
            return;
        }

        var logDerive = DebugHelper.LogError<ActionAvailability>(nameof(ActionAvailability), nameof(Derive));
        // Subscribed outside the gate, since each subscription derives once with the Tab's current value as it
        // subscribes. Image is only the signal: Derive reads the shown model's image, which a Stand-in leaves alone
        var inputs = tab is null || tab.IsDisposed
            ? null
            : Disposable.Combine(
                tab.FileInfo.Subscribe(this, static (_, self) => self.Derive(), logDerive),
                tab.Image.Subscribe(this, static (_, self) => self.Derive(), logDerive),
                tab.ImageType.Subscribe(this, static (_, self) => self.Derive(), logDerive),
                tab.ViewKind.AsObservable().Subscribe(this, static (_, self) => self.Derive(), logDerive),
                tab.IsShowingPair.Subscribe(this, static (_, self) => self.Derive(), logDerive),
                tab.Gallery.IsGalleryExpanded.Subscribe(this, static (_, self) => self.Derive(), logDerive),
                tab.IsPanoramaOpen.AsObservable().Subscribe(this, static (_, self) => self.Derive(), logDerive));

        IDisposable? previous;
        lock (_gate)
        {
            if (_isDisposed)
            {
                previous = inputs;
            }
            else
            {
                previous = _tabInputs;
                _tabInputs = inputs;
            }
        }

        previous?.Dispose();
        if (inputs is null)
        {
            Derive();
        }
    }

    // Reads every input as it is now and writes every answer; reads no disk and allocates nothing (ADR-0017)
    private void Derive()
    {
        // Counted before the disposed check, so a subscription Dispose failed to let go still shows
        Interlocked.Increment(ref _deriveCount);
        Volatile.Write(ref _isStale, 1);
        // Checking stale again after letting go closes the gap where a call marked it while this one was finishing
        while (Volatile.Read(ref _isStale) == 1 && Interlocked.CompareExchange(ref _deriving, 1, 0) == 0)
        {
            try
            {
                while (!_isDisposed && Interlocked.Exchange(ref _isStale, 0) == 1)
                {
                    WriteAnswers(CurrentInputs());
                }
            }
            catch (Exception e)
            {
                // A subscriber's PropertyChanged handler threw (R3 raises it outside its per-observer catch). Logged
                // and not rethrown, and marked stale so the outer loop passes again and writes the answers after the
                // throwing one. R3 raises PropertyChanged before its observers' OnNext, so that answer's R3 observers,
                // and any PropertyChanged handler added after the thrower, miss this change: the next pass writes the
                // answer equal and does not notify again. Bounded for the same reason: the throwing answer already
                // holds its new value, and every pass advances past at least one answer; at most ten extra passes,
                // even if every handler always throws
                DebugHelper.LogDebug(nameof(ActionAvailability), nameof(Derive), e);
                Volatile.Write(ref _isStale, 1);
            }
            finally
            {
                // A full fence, not a volatile write: a volatile write may pass the reads of stale and disposed
                // below, and a call that marks stale or a Dispose that sees this one still writing would leave its
                // change to it. In a finally, so a throw cannot keep it and freeze every later derive
                Interlocked.Exchange(ref _deriving, 0);
            }

            if (_isDisposed)
            {
                DisposeAnswersIfIdle();
                return;
            }
        }
    }

    private void WriteAnswers(AvailabilityInputs inputs)
    {
        _hasFile.Value = ActionRules.Answer(ActionRule.HasFile, inputs);
        _hasImage.Value = ActionRules.Answer(ActionRule.HasImage, inputs);
        _canSave.Value = ActionRules.Answer(ActionRule.CanSave, inputs);
        _canCopyImage.Value = ActionRules.Answer(ActionRule.CanCopyImage, inputs);
        _canSort.Value = ActionRules.Answer(ActionRule.CanSort, inputs);
        _canZoom.Value = ActionRules.Answer(ActionRule.CanZoom, inputs);
        _canResetZoom.Value = ActionRules.Answer(ActionRule.CanResetZoom, inputs);
        _canTransform.Value = ActionRules.Answer(ActionRule.CanTransform, inputs);
        _canCrop.Value = ActionRules.Answer(ActionRule.CanCrop, inputs);
        _canPanorama.Value = ActionRules.Answer(ActionRule.CanPanorama, inputs);
        _canPrint.Value = ActionRules.Answer(ActionRule.CanPrint, inputs);
        _canResize.Value = ActionRules.Answer(ActionRule.CanResize, inputs);
        _canOptimize.Value = ActionRules.Answer(ActionRule.CanOptimize, inputs);
        _showsCloseImage.Value = ActionRules.Answer(ActionRule.ShowsCloseImage, inputs);
    }

    // A closed Tab, or none, shows nothing; the window's and the global inputs still count
    private AvailabilityInputs CurrentInputs()
    {
        var window = _window;
        var settings = window.WindowSettings;
        var inputs = new AvailabilityInputs
        {
            IsScrollingEnabled = settings.IsScrollingEnabled.CurrentValue,
            IsSideBySide = settings.IsSideBySide.CurrentValue,
            IsRenaming = window.IsEditableTitlebarOpen.CurrentValue,
            // Following is in effect only where the platform has a file manager to follow, as DateRule reads it
            IsFollowingSystemSorting = (window.AppSettings?.IsFollowingSystemSorting ?? false) &&
                                       (window.AppSettings?.CanFollowSystemSorting ?? false)
        };

        var tab = window.WindowTabs.ActiveTab.CurrentValue;
        if (tab is null || tab.IsDisposed)
        {
            return inputs;
        }

        // The shown model's image, not the Image property, which holds a Stand-in while the next image loads
        var image = tab.Model.Image;
        return inputs with
        {
            FilePath = tab.FileInfo.CurrentValue?.FullName,
            HasImage = image is not null,
            IsSvgDrawing = image is SvgDrawing,
            HasSvgPath = tab.SvgPath is not null,
            ImageType = tab.ImageType.CurrentValue,
            ViewKind = tab.ViewKind.Value,
            IsShowingPair = tab.IsShowingPair.CurrentValue,
            IsGalleryExpanded = tab.Gallery.IsGalleryExpanded.CurrentValue,
            IsPanorama = tab.Model.Panorama is not null,
            IsPanoramaOpen = tab.IsPanoramaOpen.Value,
            IsSvgWithoutSize = tab.Model.IsSvgWithoutSize
        };
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            _windowInputs.Dispose();
            _tabInputs?.Dispose();
            _tabInputs = null;
        }

        DisposeAnswersIfIdle();
    }

    // Disposes the answers unless a call is writing them, which then disposes them as it finishes. The compare-exchange
    // is a full fence, so Dispose's disposed flag is visible before it reads the writer's flag, as the writer's release
    // in Derive is before it reads disposed: one of the two always sees the other and disposes them
    private void DisposeAnswersIfIdle()
    {
        if (Interlocked.CompareExchange(ref _deriving, 1, 0) != 0)
        {
            return;
        }

        Disposable.Dispose(_hasFile, _hasImage, _canSave, _canCopyImage, _canSort, _canZoom, _canResetZoom,
            _canTransform, _canCrop, _canPanorama, _canPrint, _canResize, _canOptimize, _showsCloseImage);
    }
}
