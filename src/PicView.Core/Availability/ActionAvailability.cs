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
/// equal value, so a navigation step that changes no answer notifies nothing. The derivation runs on whatever thread
/// changed an input, under a lock, so two inputs changing at once on different threads leave the last values' answers.
/// </remarks>
public sealed class ActionAvailability : IDisposable
{
    private readonly MainWindowViewModel _window;
    private readonly Lock _gate = new();
    private readonly IDisposable _windowInputs;
    private IDisposable? _tabInputs;
    private bool _isDisposed;

    private readonly BindableReactiveProperty<bool> _hasFile = new();
    private readonly BindableReactiveProperty<bool> _hasImage = new();
    private readonly BindableReactiveProperty<bool> _canCopyImage = new();
    private readonly BindableReactiveProperty<bool> _canSort = new();
    private readonly BindableReactiveProperty<bool> _canZoom = new();
    private readonly BindableReactiveProperty<bool> _canTransform = new();
    private readonly BindableReactiveProperty<bool> _canCrop = new();
    private readonly BindableReactiveProperty<bool> _canPrint = new();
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
        // Each subscription derives once with the current value as it subscribes, so the answers start current
        _windowInputs = Disposable.Combine(
            window.WindowTabs.ActiveTab.Subscribe(this, static (tab, self) => self.FollowTab(tab)),
            settings.IsScrollingEnabled.Subscribe(this, static (_, self) => self.Derive()),
            settings.IsSideBySide.Subscribe(this, static (_, self) => self.Derive()),
            window.IsEditableTitlebarOpen.Subscribe(this, static (_, self) => self.Derive()),
            // Null for a window built with null collaborators (tests), which counts as not following
            window.GlobalSettings?.IsFollowingSystemSorting.Subscribe(this, static (_, self) => self.Derive())
            ?? Disposable.Empty);
    }

    /// <inheritdoc cref="ActionRule.HasFile"/>
    public IReadOnlyBindableReactiveProperty<bool> HasFile => _hasFile;

    /// <inheritdoc cref="ActionRule.HasImage"/>
    public IReadOnlyBindableReactiveProperty<bool> HasImage => _hasImage;

    /// <inheritdoc cref="ActionRule.CanCopyImage"/>
    public IReadOnlyBindableReactiveProperty<bool> CanCopyImage => _canCopyImage;

    /// <inheritdoc cref="ActionRule.CanSort"/>
    public IReadOnlyBindableReactiveProperty<bool> CanSort => _canSort;

    /// <inheritdoc cref="ActionRule.CanZoom"/>
    public IReadOnlyBindableReactiveProperty<bool> CanZoom => _canZoom;

    /// <inheritdoc cref="ActionRule.CanTransform"/>
    public IReadOnlyBindableReactiveProperty<bool> CanTransform => _canTransform;

    /// <inheritdoc cref="ActionRule.CanCrop"/>
    public IReadOnlyBindableReactiveProperty<bool> CanCrop => _canCrop;

    /// <inheritdoc cref="ActionRule.CanPrint"/>
    public IReadOnlyBindableReactiveProperty<bool> CanPrint => _canPrint;

    /// <inheritdoc cref="ActionRule.CanOptimize"/>
    public IReadOnlyBindableReactiveProperty<bool> CanOptimize => _canOptimize;

    /// <inheritdoc cref="ActionRule.ShowsCloseImage"/>
    public IReadOnlyBindableReactiveProperty<bool> ShowsCloseImage => _showsCloseImage;

    /// <summary>
    /// Whether <paramref name="action"/>, one of <see cref="Keybindings.Actions"/>, can run now: the current answer of
    /// its rule, the active Tab's own flag for the navigation Actions, and true for an Action with no rule.
    /// </summary>
    public bool Allows(string action) =>
        ActionRules.RuleOf(action) switch
        {
            ActionRule.Always => true,
            ActionRule.CanNavigateForwards => _window.WindowTabs.ActiveTab.CurrentValue is { } tab &&
                                              tab.CanNavigateForwards.Value,
            ActionRule.CanNavigateBackwards => _window.WindowTabs.ActiveTab.CurrentValue is { } tab &&
                                               tab.CanNavigateBackwards.Value,
            var rule => AnswerOf(rule).CurrentValue
        };

    private BindableReactiveProperty<bool> AnswerOf(ActionRule rule) =>
        rule switch
        {
            ActionRule.HasFile => _hasFile,
            ActionRule.HasImage => _hasImage,
            ActionRule.CanCopyImage => _canCopyImage,
            ActionRule.CanSort => _canSort,
            ActionRule.CanZoom => _canZoom,
            ActionRule.CanTransform => _canTransform,
            ActionRule.CanCrop => _canCrop,
            ActionRule.CanPrint => _canPrint,
            ActionRule.CanOptimize => _canOptimize,
            ActionRule.ShowsCloseImage => _showsCloseImage,
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, "The rule has no answer here.")
        };

    // Replaces the previous Tab's inputs with this Tab's; a closed Tab has none to follow
    private void FollowTab(TabViewModel? tab)
    {
        lock (_gate)
        {
            if (_isDisposed)
            {
                return;
            }

            _tabInputs?.Dispose();
            _tabInputs = null;
            if (tab is null || tab.IsDisposed)
            {
                Derive();
                return;
            }

            // Each subscription derives once with the Tab's current value as it subscribes
            _tabInputs = Disposable.Combine(
                tab.FileInfo.Subscribe(this, static (_, self) => self.Derive()),
                tab.Image.Subscribe(this, static (_, self) => self.Derive()),
                tab.ImageType.Subscribe(this, static (_, self) => self.Derive()),
                tab.ViewKind.AsObservable().Subscribe(this, static (_, self) => self.Derive()),
                tab.IsShowingPair.Subscribe(this, static (_, self) => self.Derive()),
                tab.Gallery.IsGalleryExpanded.Subscribe(this, static (_, self) => self.Derive()));
        }
    }

    // Reads every input as it is now and writes every answer; reads no disk and allocates nothing (ADR-0017)
    private void Derive()
    {
        lock (_gate)
        {
            if (_isDisposed)
            {
                return;
            }

            var inputs = CurrentInputs();
            _hasFile.Value = ActionRules.Answer(ActionRule.HasFile, inputs);
            _hasImage.Value = ActionRules.Answer(ActionRule.HasImage, inputs);
            _canCopyImage.Value = ActionRules.Answer(ActionRule.CanCopyImage, inputs);
            _canSort.Value = ActionRules.Answer(ActionRule.CanSort, inputs);
            _canZoom.Value = ActionRules.Answer(ActionRule.CanZoom, inputs);
            _canTransform.Value = ActionRules.Answer(ActionRule.CanTransform, inputs);
            _canCrop.Value = ActionRules.Answer(ActionRule.CanCrop, inputs);
            _canPrint.Value = ActionRules.Answer(ActionRule.CanPrint, inputs);
            _canOptimize.Value = ActionRules.Answer(ActionRule.CanOptimize, inputs);
            _showsCloseImage.Value = ActionRules.Answer(ActionRule.ShowsCloseImage, inputs);
        }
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
            IsFollowingSystemSorting = window.GlobalSettings?.IsFollowingSystemSorting.CurrentValue ?? false
        };

        var tab = window.WindowTabs.ActiveTab.CurrentValue;
        if (tab is null || tab.IsDisposed)
        {
            return inputs;
        }

        var image = tab.Image.CurrentValue;
        return inputs with
        {
            FilePath = tab.FileInfo.CurrentValue?.FullName,
            HasImage = image is not null,
            IsSvgDrawing = image is SvgDrawing,
            HasSvgPath = tab.SvgPath is not null,
            ImageType = tab.ImageType.CurrentValue,
            ViewKind = tab.ViewKind.Value,
            IsShowingPair = tab.IsShowingPair.CurrentValue,
            IsGalleryExpanded = tab.Gallery.IsGalleryExpanded.CurrentValue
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

        Disposable.Dispose(_hasFile, _hasImage, _canCopyImage, _canSort, _canZoom, _canTransform, _canCrop,
            _canPrint, _canOptimize, _showsCloseImage);
    }
}
