using System.ComponentModel;
using PicView.Core.Config;
using PicView.Core.DebugTools;
using R3;

namespace PicView.Core.ViewModels;

/// <summary>
/// The one stable way every window, tab and menu reaches the global settings (ADR-0034, ADR-0005). The
/// <see cref="GlobalSettingsViewModel"/> is not made at App Start: it is made by <see cref="Activate"/>, which App
/// Start calls once the foreground viewer has rendered its first real image, or a terminal menu or error state has
/// rendered. Until then the few values the first window needs are read straight from the settings record, through
/// the read-only scalars below, and whoever follows a setting registers with <see cref="WhenActive"/>.
/// <para>
/// Reading <see cref="Current"/>, a scalar or <see cref="IsActive"/> never makes anything. An explicit user demand,
/// such as toggling a global setting or opening Settings, may call <see cref="Activate"/> earlier; a timer or an
/// ordinary binding never does.
/// </para>
/// </summary>
public sealed class GlobalSettingsAccess : INotifyPropertyChanged
{
    private readonly Func<GlobalSettingsViewModel> _factory;
    private readonly Lock _activateLock = new();
    private readonly Lock _gate = new();
    private List<Attachment>? _pending = [];
    private GlobalSettingsViewModel? _making;
    private Observable<Unit>? _languageChanged;
    private bool _canFollowSystemSorting;

    /// <param name="factory">Makes the settings once activated; null makes them with the real save. A test hands in
    /// one with a fake save, or one that counts how often it is called.</param>
    public GlobalSettingsAccess(Func<GlobalSettingsViewModel>? factory = null)
    {
        _factory = factory ?? (static () => new GlobalSettingsViewModel());
    }

    /// <summary>
    /// Access to <paramref name="settings"/>, already activated, for a test or a tool that made them itself.
    /// </summary>
    public static GlobalSettingsAccess Active(GlobalSettingsViewModel settings)
    {
        var access = new GlobalSettingsAccess(() => settings);
        access.Activate();
        return access;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The settings once activated; null before. Reading it makes nothing.</summary>
    public GlobalSettingsViewModel? Current { get; private set; }

    /// <summary>Whether <see cref="Activate"/> has published the settings.</summary>
    public bool IsActive => Current is not null;

    /// <summary>
    /// The language changes the settings rephrase on once activated. Set once at App Start, before the language
    /// worker starts; the event does not replay, so activation rephrases right after subscribing.
    /// </summary>
    public void FollowLanguage(Observable<Unit> languageChanged) => _languageChanged = languageChanged;

    /// <summary>
    /// Makes and publishes the settings, once: from the current record, with the system-sorting capability copied
    /// in, the Action write-throughs started and the language followed, then runs every waiting
    /// <see cref="WhenActive"/> registration. Idempotent and safe from any thread; returns the one instance.
    /// </summary>
    public GlobalSettingsViewModel Activate()
    {
        if (Current is { } current)
        {
            return current;
        }

        GlobalSettingsViewModel settings;
        // Another caller waits here until the settings are published with every follower attached, so none of them
        // can change a setting a follower would miss. No follower blocks on another thread
        lock (_activateLock)
        {
            if (Current is { } made)
            {
                return made;
            }

            // A follower that asks for the settings while being attached gets the ones it is attached to
            if (_making is { } making)
            {
                return making;
            }

            settings = _factory();
            _making = settings;
            settings.CanFollowSystemSorting = _canFollowSystemSorting;
            // The write-throughs first, so every follower below hears a change after the record has it
            settings.InitializeActionSettings();
            if (_languageChanged is { } languageChanged)
            {
                settings.FollowLanguage(languageChanged);
            }

            settings.Rephrase();
            ForwardChanges(settings);
            // Published only once nothing waits: one registered while attaching, as from a worker, is attached too
            while (true)
            {
                List<Attachment> pending;
                lock (_gate)
                {
                    if (_pending!.Count == 0)
                    {
                        Current = settings;
                        _pending = null;
                        break;
                    }

                    pending = _pending;
                    _pending = [];
                }

                foreach (var attachment in pending)
                {
                    attachment.Run(settings);
                }
            }

            _making = null;
        }

        // The values are the record's, so a binding reads the same; it now hears the published ones
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        return settings;
    }

    /// <summary>
    /// Runs <paramref name="attach"/> with the settings: now when they are active, else once when they are. Each
    /// registration runs exactly once, also for one made from a worker while activation runs. Disposing the result
    /// disposes what <paramref name="attach"/> returned, or drops a registration that has not run.
    /// </summary>
    public IDisposable WhenActive(Func<GlobalSettingsViewModel, IDisposable> attach)
    {
        var attachment = new Attachment(this, attach);
        GlobalSettingsViewModel? current;
        lock (_gate)
        {
            current = Current;
            if (current is null)
            {
                _pending!.Add(attachment);
            }
        }

        if (current is not null)
        {
            attachment.Run(current);
        }

        return attachment;
    }

    /// <inheritdoc cref="WhenActive(Func{GlobalSettingsViewModel, IDisposable})"/>
    public IDisposable WhenActive<TState>(TState state, Func<GlobalSettingsViewModel, TState, IDisposable> attach) =>
        WhenActive(settings => attach(settings, state));

    /// <summary>
    /// A setting's value now and on each change: the record's until active, then the published value.
    /// </summary>
    public Observable<T> Observe<T>(Func<GlobalSettingsViewModel, Observable<T>> select, Func<T> stored) =>
        Observable.Create<T, (GlobalSettingsAccess Access, Func<GlobalSettingsViewModel, Observable<T>> Select,
                Func<T> Stored)>(
            (this, select, stored), static (observer, s) =>
            {
                if (s.Access.Current is { } settings)
                {
                    return s.Select(settings).Subscribe(observer.OnNext);
                }

                observer.OnNext(s.Stored());
                return s.Access.WhenActive(active => s.Select(active).Subscribe(observer.OnNext));
            })
            .DistinctUntilChanged();

    private void Remove(Attachment attachment)
    {
        lock (_gate)
        {
            _pending?.Remove(attachment);
        }
    }

    #region Read-only scalars for the first window

    /// <summary>
    /// Whether the platform has a file manager to follow; set once with the services every tab shares.
    /// </summary>
    public bool CanFollowSystemSorting
    {
        get => Current?.CanFollowSystemSorting ?? _canFollowSystemSorting;
        internal set
        {
            _canFollowSystemSorting = value;
            Current?.CanFollowSystemSorting = value;
        }
    }

    /// <inheritdoc cref="GlobalSettingsViewModel.CanChooseConfigLocation"/>
    public bool CanChooseConfigLocation { get; } = !OperatingSystem.IsMacOS();

    /// <inheritdoc cref="GlobalSettingsViewModel.IsSideBySideRightToLeft"/>
    public bool IsSideBySideRightToLeft =>
        Current?.IsSideBySideRightToLeft.CurrentValue ?? Settings.ImageScaling.IsSideBySideRightToLeft;

    /// <inheritdoc cref="GlobalSettingsViewModel.ShowFadeButtons"/>
    public bool ShowFadeButtons =>
        Current?.ShowFadeButtons.CurrentValue ?? Settings.UIProperties.ShowAltInterfaceButtons;

    /// <inheritdoc cref="GlobalSettingsViewModel.IsFileHistoryEnabled"/>
    public bool IsFileHistoryEnabled =>
        Current?.IsFileHistoryEnabled.CurrentValue ?? Settings.Navigation.IsFileHistoryEnabled;

    /// <inheritdoc cref="GlobalSettingsViewModel.IsShowingFullPathInTitleBar"/>
    public bool IsShowingFullPathInTitleBar =>
        Current?.IsShowingFullPathInTitleBar.CurrentValue ?? Settings.UIProperties.ShowFullPathInTitleBar;

    /// <inheritdoc cref="GlobalSettingsViewModel.IsFollowingSystemSorting"/>
    public bool IsFollowingSystemSorting =>
        Current?.IsFollowingSystemSorting.CurrentValue ?? Settings.Sorting.FollowSystemSorting;

    /// <inheritdoc cref="GlobalSettingsViewModel.IsIncludingSubdirectories"/>
    public bool IsIncludingSubdirectories =>
        Current?.IsIncludingSubdirectories.CurrentValue ?? Settings.Sorting.IncludeSubDirectories;

    /// <inheritdoc cref="GlobalSettingsViewModel.IsShowingTaskbarProgress"/>
    public bool IsShowingTaskbarProgress =>
        Current?.IsShowingTaskbarProgress.CurrentValue ?? Settings.UIProperties.IsTaskbarProgressEnabled;

    /// <summary>
    /// The Screen Margin every Fit reads; a negative stored margin counts as
    /// <see cref="GlobalSettingsViewModel.NegativeMarginReplacement"/>, as the first window rewrites it.
    /// </summary>
    public double WindowMargin => Current?.WindowMargin.CurrentValue ?? StoredMargin();

    /// <inheritdoc cref="GlobalSettingsViewModel.IsConfigAuto"/>
    public bool IsConfigAuto => Current?.IsConfigAuto.CurrentValue ?? Settings.StartUp.ConfigLocation == ConfigLocation.Auto;

    /// <inheritdoc cref="GlobalSettingsViewModel.IsConfigPortable"/>
    public bool IsConfigPortable =>
        Current?.IsConfigPortable.CurrentValue ?? Settings.StartUp.ConfigLocation == ConfigLocation.Portable;

    /// <inheritdoc cref="GlobalSettingsViewModel.IsConfigRoaming"/>
    public bool IsConfigRoaming =>
        Current?.IsConfigRoaming.CurrentValue ?? Settings.StartUp.ConfigLocation == ConfigLocation.Roaming;

    internal static double StoredMargin() => Settings.WindowProperties.Margin < 0
        ? GlobalSettingsViewModel.NegativeMarginReplacement
        : Settings.WindowProperties.Margin;

    // Each scalar announces its own change; the settings live for the process, so these subscriptions do too
    private void ForwardChanges(GlobalSettingsViewModel settings)
    {
        Forward(settings.IsSideBySideRightToLeft, nameof(IsSideBySideRightToLeft));
        Forward(settings.ShowFadeButtons, nameof(ShowFadeButtons));
        Forward(settings.IsFileHistoryEnabled, nameof(IsFileHistoryEnabled));
        Forward(settings.IsShowingFullPathInTitleBar, nameof(IsShowingFullPathInTitleBar));
        Forward(settings.IsFollowingSystemSorting, nameof(IsFollowingSystemSorting));
        Forward(settings.IsIncludingSubdirectories, nameof(IsIncludingSubdirectories));
        Forward(settings.IsShowingTaskbarProgress, nameof(IsShowingTaskbarProgress));
        Forward(settings.WindowMargin, nameof(WindowMargin));
        // Each re-announce too, so a clicked radio snaps back
        Forward(settings.IsConfigAuto, nameof(IsConfigAuto));
        Forward(settings.IsConfigPortable, nameof(IsConfigPortable));
        Forward(settings.IsConfigRoaming, nameof(IsConfigRoaming));
    }

    private void Forward<T>(Observable<T> setting, string name)
    {
        var args = new PropertyChangedEventArgs(name);
        setting.Skip(1).Subscribe(_ => PropertyChanged?.Invoke(this, args),
            DebugHelper.LogError(nameof(GlobalSettingsAccess), name));
    }

    #endregion

    private sealed class Attachment(GlobalSettingsAccess access, Func<GlobalSettingsViewModel, IDisposable> attach)
        : IDisposable
    {
        private readonly Lock _lock = new();
        private IDisposable? _attached;
        private bool _disposed;
        private bool _ran;

        public void Run(GlobalSettingsViewModel settings)
        {
            lock (_lock)
            {
                if (_disposed || _ran)
                {
                    return;
                }

                _ran = true;
            }

            IDisposable attached;
            try
            {
                attached = attach(settings);
            }
            catch (Exception e)
            {
                DebugHelper.LogDebug(nameof(GlobalSettingsAccess), nameof(WhenActive), e);
                return;
            }

            lock (_lock)
            {
                if (!_disposed)
                {
                    _attached = attached;
                    return;
                }
            }

            attached.Dispose();
        }

        public void Dispose()
        {
            IDisposable? attached;
            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                attached = _attached;
                _attached = null;
            }

            access.Remove(this);
            attached?.Dispose();
        }
    }
}
