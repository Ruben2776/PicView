using System.ComponentModel;
using PicView.Core.Config;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Tests.Config;

/// <summary>
/// The one access to the global settings (ADR-0034): reading it before activation makes nothing and reads the record;
/// activation makes the settings once, starts their Action write-throughs, and runs every registration exactly once.
/// </summary>
[Collection("Sequential")]
public class GlobalSettingsAccessTests
{
    private int _made;
    private int _saves;

    public GlobalSettingsAccessTests()
    {
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        SetDefaults();
    }

    private GlobalSettingsAccess Counting() => new(() =>
    {
        Interlocked.Increment(ref _made);
        return new GlobalSettingsViewModel(new CoalescedSave(() =>
        {
            Interlocked.Increment(ref _saves);
            return ValueTask.FromResult(true);
        }));
    });

    [Fact]
    public void PassiveReads_MakeNothing_AndReadTheRecord()
    {
        Settings.ImageScaling.IsSideBySideRightToLeft = true;
        Settings.Zoom.AvoidZoomingOut = false;
        Settings.UIProperties.ShowAltInterfaceButtons = false;
        Settings.Navigation.IsFileHistoryEnabled = false;
        Settings.UIProperties.ShowFullPathInTitleBar = true;
        Settings.Sorting.IncludeSubDirectories = true;
        Settings.WindowProperties.Margin = -1;
        Settings.StartUp.ConfigLocation = ConfigLocation.Roaming;
        var access = Counting();

        Assert.Null(access.Current);
        Assert.False(access.IsActive);
        Assert.True(access.IsSideBySideRightToLeft);
        Assert.False(access.IsAvoidingZoomingOut);
        Assert.False(access.ShowFadeButtons);
        Assert.False(access.IsFileHistoryEnabled);
        Assert.True(access.IsShowingFullPathInTitleBar);
        Assert.True(access.IsIncludingSubdirectories);
        Assert.Equal(GlobalSettingsViewModel.NegativeMarginReplacement, access.WindowMargin);
        Assert.True(access.IsConfigRoaming);
        Assert.False(access.IsConfigAuto);
        Assert.Equal(0, _made);
    }

    [Fact]
    public void Activate_MakesOnce_AndStartsTheActionWriteThroughs()
    {
        var access = Counting();

        var first = access.Activate();
        var second = access.Activate();

        Assert.Same(first, second);
        Assert.Same(first, access.Current);
        Assert.Equal(1, _made);
        // Publishing writes and saves nothing
        Assert.Equal(0, Volatile.Read(ref _saves));

        first.IsIncludingSubdirectories.Value = !first.IsIncludingSubdirectories.Value;

        Assert.Equal(first.IsIncludingSubdirectories.Value, Settings.Sorting.IncludeSubDirectories);
    }

    [Fact]
    public async Task Activate_FromManyThreads_MakesOnce()
    {
        var access = Counting();

        var made = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(access.Activate)));

        Assert.Equal(1, _made);
        Assert.All(made, settings => Assert.Same(made[0], settings));
    }

    [Fact]
    public void Activate_CopiesTheSystemSortingCapability()
    {
        var access = Counting();
        access.CanFollowSystemSorting = true;

        Assert.True(access.Activate().CanFollowSystemSorting);
    }

    [Fact]
    public void WhenActive_BeforeActivation_RunsOnceWhenActivated()
    {
        var access = Counting();
        var runs = 0;

        using var registration = access.WhenActive(_ =>
        {
            runs++;
            return Disposable.Empty;
        });
        Assert.Equal(0, runs);
        Assert.Equal(0, _made);

        access.Activate();
        access.Activate();

        Assert.Equal(1, runs);
    }

    [Fact]
    public void WhenActive_AfterActivation_RunsAtOnce()
    {
        var access = Counting();
        var settings = access.Activate();
        GlobalSettingsViewModel? seen = null;

        using var registration = access.WhenActive(s =>
        {
            seen = s;
            return Disposable.Empty;
        });

        Assert.Same(settings, seen);
    }

    [Fact]
    public void WhenActive_DisposedBeforeActivation_NeverRuns()
    {
        var access = Counting();
        var runs = 0;
        var registration = access.WhenActive(_ =>
        {
            runs++;
            return Disposable.Empty;
        });

        registration.Dispose();
        access.Activate();

        Assert.Equal(0, runs);
    }

    [Fact]
    public void WhenActive_Disposed_DisposesWhatItAttached()
    {
        var access = Counting();
        var disposed = false;
        var registration = access.WhenActive(_ => Disposable.Create(() => disposed = true));
        access.Activate();

        registration.Dispose();

        Assert.True(disposed);
    }

    [Fact]
    public async Task WhenActive_RegisteredWhileActivating_RunsEachExactlyOnce()
    {
        for (var round = 0; round < 50; round++)
        {
            var access = new GlobalSettingsAccess(static () => new GlobalSettingsViewModel(TestSave.None()));
            var runs = new int[32];
            using var start = new ManualResetEventSlim();
            var registering = Enumerable.Range(0, runs.Length).Select(i => Task.Run(() =>
            {
                start.Wait(TestContext.Current.CancellationToken);
                return access.WhenActive(_ =>
                {
                    Interlocked.Increment(ref runs[i]);
                    return Disposable.Empty;
                });
            })).ToArray();
            var activating = Task.Run(() =>
            {
                start.Wait(TestContext.Current.CancellationToken);
                access.Activate();
            });

            start.Set();
            await Task.WhenAll(registering);
            await activating;

            Assert.All(runs, count => Assert.Equal(1, count));
        }
    }

    [Fact]
    public async Task Activate_AnotherCaller_GetsTheSettingsOnlyOnceEveryFollowerIsAttached()
    {
        var access = Counting();
        using var attaching = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var attached = false;
        using var registration = access.WhenActive(_ =>
        {
            attaching.Set();
            release.Wait(TestContext.Current.CancellationToken);
            Volatile.Write(ref attached, true);
            return Disposable.Empty;
        });
        var first = Task.Run(access.Activate);
        attaching.Wait(TestContext.Current.CancellationToken);

        // A toggle on another thread waits, so the follower being attached hears it
        var second = Task.Run(() =>
        {
            access.Activate();
            return Volatile.Read(ref attached);
        });
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(second.IsCompleted);
        Assert.Null(access.Current);

        release.Set();
        Assert.True(await second);
        await first;
        Assert.Equal(1, _made);
    }

    [Fact]
    public void Activate_FromAFollowerBeingAttached_GetsTheSameSettings()
    {
        var access = Counting();
        GlobalSettingsViewModel? inner = null;
        using var registration = access.WhenActive(_ =>
        {
            inner = access.Activate();
            return Disposable.Empty;
        });

        var settings = access.Activate();

        Assert.Same(settings, inner);
        Assert.Equal(1, _made);
    }

    [Fact]
    public void Scalars_AfterActivation_ForwardChanges()
    {
        var access = Counting();
        var settings = access.Activate();
        var changed = new List<string?>();
        access.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        settings.IsSideBySideRightToLeft.Value = !settings.IsSideBySideRightToLeft.Value;
        settings.ShowFadeButtons.Value = !settings.ShowFadeButtons.Value;

        Assert.Equal(settings.IsSideBySideRightToLeft.Value, access.IsSideBySideRightToLeft);
        Assert.Equal(settings.ShowFadeButtons.Value, access.ShowFadeButtons);
        Assert.Contains(nameof(GlobalSettingsAccess.IsSideBySideRightToLeft), changed);
        Assert.Contains(nameof(GlobalSettingsAccess.ShowFadeButtons), changed);
    }

    [Fact]
    public void Activate_AnnouncesEveryScalar()
    {
        var access = Counting();
        PropertyChangedEventArgs? announced = null;
        access.PropertyChanged += (_, e) => announced = e;

        access.Activate();

        Assert.NotNull(announced);
        Assert.True(string.IsNullOrEmpty(announced.PropertyName));
    }

    [Fact]
    public void ObserveFileHistory_BeforeActivation_FollowsTheRecordThenThePublishedValue()
    {
        Settings.Navigation.IsFileHistoryEnabled = false;
        var access = Counting();
        var values = new List<bool>();

        using var subscription = access.ObserveFileHistory().Subscribe(values.Add);
        Assert.Equal([false], values);
        Assert.Equal(0, _made);

        var settings = access.Activate();
        settings.IsFileHistoryEnabled.Value = true;

        Assert.Equal([false, true], values);
    }

    [Fact]
    public void FirstWindow_WithItsTabTitlesMenuAndAvailability_MakesNoSettings()
    {
        var access = Counting();
        var core = new CoreViewModel(null, _ => new PicView.Core.Models.ImageModel(), access);
        using var vm = new MainWindowViewModel(core, core.Translation, core.AppSettings, core.GallerySettings);

        _ = vm.WindowTabs.ActiveTab.Value.Titles.Title;
        _ = vm.TopTitlebarViewModel.DropDownMenu.IsFileHistoryVisible.Value;
        _ = vm.Availability;

        Assert.Equal(0, _made);
        Assert.Null(vm.GlobalSettings);
    }

    [Fact]
    public void Active_PublishesTheGivenSettings()
    {
        var settings = new GlobalSettingsViewModel(TestSave.None());

        var access = GlobalSettingsAccess.Active(settings);

        Assert.Same(settings, access.Current);
    }

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }

    [Fact]
    public void TitlebarStyle_BeforeActivation_ReadsTheRecord()
    {
        Settings.UIProperties.TitlebarStyle = TitlebarStyle.Simple;
        var access = Counting();

        Assert.Equal(TitlebarStyle.Simple, access.TitlebarStyle);
        Assert.False(access.IsActive);
        Assert.Equal(0, _made);
    }
}
