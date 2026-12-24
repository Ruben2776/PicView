using PicView.Core.ColorHandling;
using PicView.Core.Config;
using PicView.Core.DebugTools;
using PicView.Core.ISettings;
using PicView.Core.Localization;
using PicView.Core.SettingsSearch;
using R3;

// ReSharper disable CompareOfFloatsByEqualityOperator

namespace PicView.Core.ViewModels;

public class SettingsViewModel : IDisposable
{
    private readonly GlobalSettingsViewModel _globalSettings;
    private readonly ExtraSettings _extra;
    private readonly Stack<NavigationState> _backStack = new();
    private DisposableBag _disposables;
    private List<SettingsSearchItem> _allSuggestions;
    private IReadOnlySet<SettingKey>? _settingsOnPage;
    private IReadOnlySet<SettingsCategory>? _categoriesOnPage;
    private readonly Stack<NavigationState> _forwardStack = new();
    private NavigationState _currentState;
    private bool _isNavigatingHistory;
    
    // Services
    private IThemeService? _themeService;
    private ILanguageService? _languageService;
    private IImageSettingsService? _imageSettingsService;

    public BindableReactiveProperty<List<SettingsCategoryItem>> Categories { get; } = new();

    public SettingsViewModel(TranslationViewModel translation, GlobalSettingsViewModel globalSettings)
    {
        _globalSettings = globalSettings;
        _extra = globalSettings.InitializeExtraSettings();
        Categories.Value =
        [
            new SettingsCategoryItem(translation.GeneralSettings, "GeneralSettingsImage", SettingsCategory.General),
            new SettingsCategoryItem(translation.Appearance, "PaletteImage", SettingsCategory.Appearance),
            new SettingsCategoryItem(translation.InterfaceConfiguration, "ColumnsSettingsImage", SettingsCategory.Interface),
            new SettingsCategoryItem(translation.Animations, "MonitorActivityImage", SettingsCategory.Animations),
            new SettingsCategoryItem(translation.Image, "ImageSettingImage", SettingsCategory.Image),
            new SettingsCategoryItem(translation.Crop, "CropImage", SettingsCategory.Crop),
            new SettingsCategoryItem(translation.Navigation, "SignPostImage", SettingsCategory.Navigation),
            new SettingsCategoryItem(translation.GallerySettings, "GalleryImage", SettingsCategory.Gallery),
            new SettingsCategoryItem(translation.Window, "WindowImage", SettingsCategory.Window),
            new SettingsCategoryItem(translation.Zoom, "ZoomImage", SettingsCategory.Zoom),
            new SettingsCategoryItem(translation.Mouse, "MouseWheelIcon", SettingsCategory.Mouse),
            new SettingsCategoryItem(translation.Language, "LanguageSettingsImage", SettingsCategory.Language),
            new SettingsCategoryItem(translation.FileAssociations, "FileAssociationImage", SettingsCategory.FileAssociations)
        ];
        
        NavigateToCategoryCommand = new ReactiveCommand<SettingsCategory>();
        NavigateToCategoryCommand.Subscribe(this, static (category, self) =>
        {
            self.SelectedCategory.Value = category;
            self.IsOverviewVisible.Value = false;
        }, DebugHelper.LogError<SettingsViewModel>(nameof(SettingsViewModel), nameof(NavigateToCategoryCommand)))
        .AddTo(ref _disposables);

        IsOverviewVisible.Subscribe(this, static (_, self) => self.OnStateChanged(),
            DebugHelper.LogError<SettingsViewModel>(nameof(SettingsViewModel), nameof(IsOverviewVisible)))
            .AddTo(ref _disposables);
        SelectedCategory.Subscribe(this, static (_, self) => self.OnStateChanged(),
            DebugHelper.LogError<SettingsViewModel>(nameof(SettingsViewModel), nameof(SelectedCategory)))
            .AddTo(ref _disposables);

        _currentState = GetCurrentState();

        GoBackCommand = IsBackButtonEnabled.ToReactiveCommand(_ => GoBack()).AddTo(ref _disposables);
        GoForwardCommand = IsForwardButtonEnabled.ToReactiveCommand(_ => GoForward()).AddTo(ref _disposables);
        GoHomeCommand = IsHome.ToReactiveCommand(_ => GoHome()).AddTo(ref _disposables);
        
        // The published setting writes the record and saves (ADR-0020); only the text is this window's
        SetFadeButtonsCommand = new ReactiveCommand<bool>(show => globalSettings.ShowFadeButtons.Value = show)
            .AddTo(ref _disposables);

        // The published setting writes the record and saves, and every main window swaps its titlebar
        SetTitlebarStyleCommand = new ReactiveCommand<TitlebarStyle>(style => globalSettings.TitlebarStyle.Value = style)
            .AddTo(ref _disposables);

        // Search Initialization
        _allSuggestions = SettingsSearchIndex.Build();

        ClearSearchCommand = new ReactiveCommand(_ => SearchQuery.Value = string.Empty).AddTo(ref _disposables);

        SearchQuery.Subscribe(Search, DebugHelper.LogError(nameof(SettingsViewModel), nameof(SearchQuery)))
        .AddTo(ref _disposables);

        // The suggestions are text this window keeps, so they are rebuilt when the language changes
        translation.LanguageChanged.Subscribe(this, static (_, self) => self.Retranslate(),
                DebugHelper.LogError<SettingsViewModel>(nameof(SettingsViewModel), nameof(Retranslate)))
            .AddTo(ref _disposables);

        UpdateNavigationProperties();
    }

    private void Search(string query)
    {
        var hasText = !string.IsNullOrEmpty(query);
        IsSearchVisible.Value = hasText;

        if (!hasText)
        {
            Suggestions.Value = [];
            return;
        }

        var found = SettingsSearchIndex.Search(_allSuggestions, query);
        found.RemoveAll(item => !IsOnPage(item));
        Suggestions.Value = found;
    }

    private bool IsOnPage(SettingsSearchItem item)
    {
        if (item.Key is { } key)
        {
            return _settingsOnPage is null || _settingsOnPage.Contains(key);
        }

        return _categoriesOnPage is null || _categoriesOnPage.Contains(item.Category);
    }

    /// <summary>
    /// Tells the search which settings and categories the Settings window shows on this system, so nothing it
    /// cannot lead to is suggested. Until it is called, everything is suggested.
    /// </summary>
    public void SetSettingsOnPage(IReadOnlySet<SettingKey> settings, IReadOnlySet<SettingsCategory> categories)
    {
        _settingsOnPage = settings;
        _categoriesOnPage = categories;

        if (Suggestions.Value is { Count: > 0 })
        {
            Search(SearchQuery.Value);
        }
    }

    /// <summary>
    /// Rebuilds the suggestions from the current language. A query that is showing suggestions is run again, so
    /// they are in the new language; a closed suggestion list stays closed.
    /// </summary>
    private void Retranslate()
    {
        _allSuggestions = SettingsSearchIndex.Build();

        if (Suggestions.Value is { Count: > 0 })
        {
            Search(SearchQuery.Value);
        }
    }

    public void Initialize(IThemeService themeService, ILanguageService languageService, IImageSettingsService imageSettingsService)
    {
        _themeService = themeService;
        _languageService = languageService;
        _imageSettingsService = imageSettingsService;
        
        AvailableLanguages.Value = _languageService.GetAvailableLanguages()
            .Select(x => new LanguageItem(x.Code, x.DisplayName)).ToList();
        
        SubscriptionSettingsUpdate();
    }

    public SettingsWindowConfig? SettingsWindowConfig { get; set; }

    /// <summary>
    /// How far the settings page is scrolled down. The view keeps it current, and it is saved when the window closes.
    /// </summary>
    public double ScrollOffset { get; set; }

    /// <summary>
    /// Where the page was scrolled when the window last closed, until the view scrolls there. The view scrolls to it
    /// in place of the restored category's top, so opening the window scrolls once.
    /// </summary>
    public double? PendingScrollOffset { get; private set; }

    /// <summary>
    /// Gives the remembered scroll offset to the view, once. False when there is none.
    /// </summary>
    public bool TryTakePendingScrollOffset(out double offset)
    {
        offset = PendingScrollOffset ?? 0;
        if (PendingScrollOffset is null)
        {
            return false;
        }

        PendingScrollOffset = null;
        return true;
    }

    // Appearance
    public BindableReactiveProperty<int> ThemeIndex { get; } = new(Settings.Theme.GlassTheme ? 2 : Settings.Theme.Dark ? 0 : 1);
    public BindableReactiveProperty<int> ColorThemeIndex { get; } = new(Settings.Theme.ColorTheme);
    public BindableReactiveProperty<int> WindowBackdropIndex { get; } = new((int)WindowBackdrops.Current);

    /// <summary>
    /// Whether the Mica backdrop is offered: Windows 11 and later.
    /// </summary>
    public bool IsMicaSupported => WindowBackdrops.IsMicaSupported;
    
    // Image
    public BindableReactiveProperty<bool> IsScalingSetToNearestNeighbor { get; } = new(Settings.ImageScaling.IsScalingSetToNearestNeighbor);
    public BindableReactiveProperty<int> ImageScalingIndex { get; } = new(Settings.ImageScaling.IsScalingSetToNearestNeighbor ? 1 : 0);

    // Language
    public BindableReactiveProperty<List<LanguageItem>> AvailableLanguages { get; } = new();
    public BindableReactiveProperty<string> UserLanguage { get; } = new(Settings.UIProperties.UserLanguage, StringComparer.OrdinalIgnoreCase);

    // Commands for simple toggles or actions
    public ReactiveCommand<ColorOptions> SetColorThemeCommand { get; } = new();
    public ReactiveCommand<BackgroundType> SetBackgroundCommand { get; } = new();
    /// <summary>Shows or disables the buttons that fade in on mouse hover, in every main window.</summary>
    public ReactiveCommand<bool> SetFadeButtonsCommand { get; }

    /// <summary>Sets the <see cref="TitlebarStyle"/> of every main window.</summary>
    public ReactiveCommand<TitlebarStyle> SetTitlebarStyleCommand { get; }

    
    public BindableReactiveProperty<bool> IsSearchVisible { get; } = new(false);
    public BindableReactiveProperty<string> SearchQuery { get; } = new(string.Empty, StringComparer.OrdinalIgnoreCase);
    public ReactiveCommand ClearSearchCommand { get; }

    public BindableReactiveProperty<List<SettingsSearchItem>> Suggestions { get; } = new([]);

    public BindableReactiveProperty<bool> IsOverviewVisible { get; } = new(false);
    public BindableReactiveProperty<SettingsCategory> SelectedCategory { get; } = new(SettingsCategory.General);
    public ReactiveCommand<SettingsCategory> NavigateToCategoryCommand { get; }

    public void Dispose()
    {
        Disposable.Dispose(_disposables,
            GoBackCommand,
            GoForwardCommand,
            IsBackButtonEnabled,
            IsForwardButtonEnabled,
            NavigateToCategoryCommand,
            IsOverviewVisible,
            SelectedCategory,
            ThemeIndex,
            ColorThemeIndex,
            WindowBackdropIndex,
            IsScalingSetToNearestNeighbor,
            ImageScalingIndex,
            UserLanguage,
            SetColorThemeCommand,
            SetBackgroundCommand,
            SearchQuery,
            IsSearchVisible,
            ClearSearchCommand
            );
    }

    /// <summary>
    /// Subscribes to settings properties changes and updates relevant application settings and UI state.
    /// This method binds observable properties in the <see cref="SettingsViewModel"/> to the corresponding
    /// settings in the application's configuration, ensuring real-time updates.
    /// </summary>
    public void SubscriptionSettingsUpdate()
    {
        // Appearance
        Observable.EveryValueChanged(this, x => x.ThemeIndex.CurrentValue)
            .SubscribeAwait(this, static async (x, self, _) =>
            {
                self._themeService?.SetTheme(x);
                await SaveSettingsAsync().ConfigureAwait(false);
            }, DebugHelper.LogError<SettingsViewModel>(nameof(SettingsViewModel), nameof(SubscriptionSettingsUpdate)))
            .AddTo(ref _disposables);
            
        WindowBackdropIndex
            .Skip(1)
            .SubscribeAwait(this, static async (x, self, _) =>
            {
                // -1, as the combobox gives with no selection, stores nothing
                var backdrop = (WindowBackdrop)x;
                if (!Enum.IsDefined(backdrop))
                {
                    return;
                }

                WindowBackdrops.Write(Settings.Theme, backdrop);
                self._themeService?.SetBackdrop(backdrop);
                await SaveSettingsAsync().ConfigureAwait(false);
            }, DebugHelper.LogError<SettingsViewModel>(nameof(SettingsViewModel), nameof(SubscriptionSettingsUpdate)))
            .AddTo(ref _disposables);

        SetColorThemeCommand
            .Subscribe(this, static (x, self) => {
            self.ColorThemeIndex.Value = (int)x;
            self._themeService?.SetColorTheme((int)x);
        }, DebugHelper.LogError<SettingsViewModel>(nameof(SettingsViewModel), nameof(SubscriptionSettingsUpdate)))
        .AddTo(ref _disposables);

        // The palette's one writer: the Active Main Window's own choice, which the palette shows
        SetBackgroundCommand
            .Subscribe(this, static (x, self) => {
            self._themeService?.SetBackground((int)x);
        }, DebugHelper.LogError<SettingsViewModel>(nameof(SettingsViewModel), nameof(SubscriptionSettingsUpdate)))
        .AddTo(ref _disposables);

        // Image
        Observable.EveryValueChanged(this, x => x.ImageScalingIndex.CurrentValue)
            .SubscribeAwait(this, static async (x, self, _) => {
                var isNearestNeighbor = x == 1;
                self.IsScalingSetToNearestNeighbor.Value = isNearestNeighbor;
                Settings.ImageScaling.IsScalingSetToNearestNeighbor = isNearestNeighbor;
                self._imageSettingsService?.TriggerScalingModeUpdate(isNearestNeighbor);
                await SaveSettingsAsync().ConfigureAwait(false);
            }, DebugHelper.LogError<SettingsViewModel>(nameof(SettingsViewModel), nameof(SubscriptionSettingsUpdate)))
            .AddTo(ref _disposables);

        // Language
        Observable.EveryValueChanged(this, x => x.UserLanguage.CurrentValue)
            .SubscribeAwait(this, static async (x, self, _) => {
                if (!string.Equals(Settings.UIProperties.UserLanguage, x, StringComparison.OrdinalIgnoreCase))
                {
                    if (self._languageService != null)
                    {
                        await self._languageService.UpdateLanguageAsync(x).ConfigureAwait(false);
                    }
                }
            }, DebugHelper.LogError<SettingsViewModel>(nameof(SettingsViewModel), nameof(SubscriptionSettingsUpdate)))
            .AddTo(ref _disposables);
    }
    
    private readonly record struct NavigationState(bool IsOverview, SettingsCategory Category);

    #region Tab history navigation

    public BindableReactiveProperty<bool> IsBackButtonEnabled { get; } = new();
    public BindableReactiveProperty<bool> IsForwardButtonEnabled { get; } = new();
    public BindableReactiveProperty<bool> IsHome { get; } = new();

    public ReactiveCommand GoHomeCommand { get; }
    public ReactiveCommand GoForwardCommand { get; }
    public ReactiveCommand GoBackCommand { get; }

    /// <param name="lastTab">The tab id from <see cref="GetLastTabId" />.</param>
    /// <param name="scrollOffset">Where the page was scrolled. When the tab is a category and this is above zero, the view
    /// scrolls here instead of to the category's top.</param>
    public void RestoreLastTab(int lastTab, double scrollOffset = 0)
    {
        _isNavigatingHistory = true;
        try
        {
            // Set before the category, whose change makes the view scroll
            PendingScrollOffset = lastTab > 0 && scrollOffset > 0 ? scrollOffset : null;

            if (lastTab <= 0)
            {
                IsOverviewVisible.Value = true;
            }
            else
            {
                var categoryIndex = lastTab - 1;
                if (Enum.IsDefined(typeof(SettingsCategory), categoryIndex))
                {
                    SelectedCategory.Value = (SettingsCategory)categoryIndex;
                    IsOverviewVisible.Value = false;
                }
                else
                {
                    PendingScrollOffset = null;
                    IsOverviewVisible.Value = true;
                }
            }

            _currentState = GetCurrentState();
            _backStack.Clear();
            _forwardStack.Clear();
            UpdateNavigationProperties();
        }
        finally
        {
            _isNavigatingHistory = false;
        }
    }

    public int GetLastTabId()
    {
        if (IsOverviewVisible.Value)
        {
            return 0;
        }

        return (int)SelectedCategory.Value + 1;
    }

    private void GoBack()
    {
        if (_backStack.Count == 0)
        {
            return;
        }

        var targetState = _backStack.Pop();
        _forwardStack.Push(GetCurrentState());

        ApplyState(targetState);
        UpdateNavigationProperties();
    }

    private void GoForward()
    {
        if (_forwardStack.Count == 0)
        {
            return;
        }

        var targetState = _forwardStack.Pop();
        _backStack.Push(GetCurrentState());

        ApplyState(targetState);
        UpdateNavigationProperties();
    }

    private void GoHome()
    {
        if (IsOverviewVisible.Value)
        {
            return;
        }

        IsOverviewVisible.Value = true;
    }

    private void ApplyState(NavigationState state)
    {
        _isNavigatingHistory = true;
        try
        {
            if (state.IsOverview)
            {
                IsOverviewVisible.Value = true;
            }
            else
            {
                SelectedCategory.Value = state.Category;
                IsOverviewVisible.Value = false;
            }

            _currentState = state;
        }
        finally
        {
            _isNavigatingHistory = false;
        }
    }

    private void OnStateChanged()
    {
        if (_isNavigatingHistory)
        {
            return;
        }

        var newState = GetCurrentState();
        if (newState == _currentState)
        {
            return;
        }

        _backStack.Push(_currentState);
        _forwardStack.Clear();
        _currentState = newState;

        UpdateNavigationProperties();
    }

    private NavigationState GetCurrentState() =>
        IsOverviewVisible.Value
            ? new NavigationState(true, default)
            : new NavigationState(false, SelectedCategory.Value);

    private void UpdateNavigationProperties()
    {
        IsBackButtonEnabled.Value = _backStack.Count > 0;
        IsForwardButtonEnabled.Value = _forwardStack.Count > 0;
        IsHome.Value = !IsOverviewVisible.Value;
    }

    #endregion
}

public enum SettingsCategory
{
    General,
    Appearance,
    Interface,
    Image,
    Navigation,
    Gallery,
    Window,
    Zoom,
    Mouse,
    Language,
    Keybindings,
    FileAssociations,
    // Append categories so existing LastTab values keep their meaning.
    Crop,
    Animations
}

public record SettingsCategoryItem(BindableReactiveProperty<string?> Name, string Icon, SettingsCategory Category);

public record LanguageItem(string Code, string DisplayName)
{
    public override string ToString() => DisplayName;
}
