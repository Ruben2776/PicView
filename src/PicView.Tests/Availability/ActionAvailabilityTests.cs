using System.ComponentModel;
using PicView.Core.Availability;
using PicView.Core.ImageDecoding;
using PicView.Core.Keybindings;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.Navigation;
using PicView.Core.Svg;
using PicView.Core.ViewModels;
using PicView.Tests.Config;
using PicView.Tests.Navigation;
using R3;

namespace PicView.Tests.Availability;

/// <summary>
/// A Main Window derives its Action availability from its active Tab, its own settings and the global ones
/// (ADR-0054).
/// </summary>
[Collection("Sequential")]
public class ActionAvailabilityTests
{
    private readonly CoreViewModel _core;

    public ActionAvailabilityTests()
    {
        SetDefaults();
        TranslationManager.Init();
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        _core = new CoreViewModel(null, _ => new ImageModel(), GlobalSettingsAccess.Active(StartedSettings.New()));
    }

    private MainWindowViewModel NewWindow() =>
        new(_core, _core.Translation, _core.AppSettings, _core.GallerySettings);

    private static void ShowFile(TabViewModel tab, string name = "a.jpg") =>
        tab.Display(new ImageModel { FileInfo = new FileInfo(name), Image = new object(), ImageType = ImageType.Bitmap });

    [Fact]
    public void ShownFile_TurnsItsRulesOn()
    {
        using var vm = NewWindow();
        ShowFile(vm.WindowTabs.ActiveTab.Value);

        var availability = vm.Availability;
        Assert.True(availability.HasFile.Value);
        Assert.True(availability.HasImage.Value);
        Assert.True(availability.CanCopyImage.Value);
        Assert.True(availability.CanPrint.Value);
        Assert.True(availability.CanCrop.Value);
        Assert.True(availability.CanOptimize.Value);
        Assert.True(availability.CanTransform.Value);
        Assert.True(availability.ShowsCloseImage.Value);
    }

    [Fact]
    public void FreshWindow_NothingShown_RulesAreOff()
    {
        using var vm = NewWindow();

        var availability = vm.Availability;
        Assert.False(availability.HasFile.Value);
        Assert.False(availability.HasImage.Value);
        Assert.False(availability.CanCopyImage.Value);
        Assert.False(availability.CanPrint.Value);
        Assert.False(availability.CanCrop.Value);
        Assert.False(availability.CanOptimize.Value);
        Assert.False(availability.CanTransform.Value);
        Assert.False(availability.ShowsCloseImage.Value);
        Assert.False(availability.CanZoom.Value);
        // A window with no file manager to follow can always sort
        Assert.True(availability.CanSort.Value);
    }

    [Fact]
    public void TabSwitch_FollowsTheActiveTab()
    {
        using var vm = NewWindow();
        var a = vm.WindowTabs.ActiveTab.Value;
        ShowFile(a);
        var b = vm.WindowTabs.CreateTab();

        vm.WindowTabs.SelectTab(b);
        Assert.False(vm.Availability.HasFile.Value);

        vm.WindowTabs.SelectTab(a);
        Assert.True(vm.Availability.HasFile.Value);
    }

    [Fact]
    public void PreviousTab_ShowsAFileAfterSwitch_ChangesNothing()
    {
        using var vm = NewWindow();
        var a = vm.WindowTabs.ActiveTab.Value;
        vm.WindowTabs.CreateTab();
        var changes = 0;
        using var counter = vm.Availability.HasFile.AsObservable().Skip(1).Subscribe(_ => changes++);
        var derives = vm.Availability.DeriveCount;

        ShowFile(a);

        Assert.False(vm.Availability.HasFile.Value);
        Assert.Equal(0, changes);
        // The previous Tab's inputs were let go, so its file reaches no derivation at all
        Assert.Equal(derives, vm.Availability.DeriveCount);
    }

    [Fact]
    public void ActiveTabClosed_FollowsTheNextTab()
    {
        using var vm = NewWindow();
        var a = vm.WindowTabs.ActiveTab.Value;
        ShowFile(a);
        var b = vm.WindowTabs.CreateTab();
        Assert.False(vm.Availability.HasFile.Value);

        var error = Record.Exception(() => vm.WindowTabs.CloseTab(b));

        Assert.Null(error);
        Assert.True(vm.Availability.HasFile.Value);
    }

    [Fact]
    public void SideBySide_TurnsResizeOffWhileItIsOn()
    {
        using var vm = NewWindow();
        ShowFile(vm.WindowTabs.ActiveTab.Value);
        var availability = vm.Availability;
        Assert.True(availability.CanResize.Value);

        vm.WindowSettings.IsSideBySide.Value = true;
        Assert.False(availability.CanResize.Value);
        Assert.False(availability.Allows(Actions.ResizeWindow));

        vm.WindowSettings.IsSideBySide.Value = false;
        Assert.True(availability.CanResize.Value);
    }

    [Fact]
    public void PanoramaOpen_IsFollowed()
    {
        using var vm = NewWindow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        ShowFile(tab);
        var availability = vm.Availability;

        tab.SetPanoramaOpen(true);
        Assert.False(availability.CanCrop.Value);
        Assert.False(availability.Allows(Actions.Flip));
        Assert.True(availability.CanResetZoom.Value);
        Assert.True(availability.Allows(Actions.ResetZoomAndRotations));

        tab.SetPanoramaOpen(false);
        Assert.True(availability.CanCrop.Value);
        Assert.True(availability.Allows(Actions.Flip));
        Assert.True(availability.CanResetZoom.Value);
        Assert.True(availability.Allows(Actions.ResetZoomAndRotations));
    }

    [Fact]
    public void WindowAndAppInputs_AreFollowed()
    {
        using var vm = NewWindow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        ShowFile(tab);
        var availability = vm.Availability;
        var following = vm.AppSettings.Activate().IsFollowingSystemSorting;
        var wasFollowing = following.Value;
        // As at App Start on a platform with a file manager, so following takes effect
        vm.AppSettings.Activate().CanFollowSystemSorting = true;

        try
        {
            vm.WindowSettings.IsScrollingEnabled.Value = false;
            Assert.True(availability.CanZoom.Value);
            vm.WindowSettings.IsScrollingEnabled.Value = true;
            Assert.False(availability.CanZoom.Value);
            vm.WindowSettings.IsScrollingEnabled.Value = false;

            vm.WindowSettings.IsSideBySide.Value = false;
            Assert.True(availability.CanPrint.Value);
            vm.WindowSettings.IsSideBySide.Value = true;
            Assert.False(availability.CanPrint.Value);
            vm.WindowSettings.IsSideBySide.Value = false;

            Assert.True(availability.CanCrop.Value);
            vm.IsEditableTitlebarOpen.Value = true;
            Assert.False(availability.CanCrop.Value);
            vm.IsEditableTitlebarOpen.Value = false;

            following.Value = false;
            Assert.True(availability.CanSort.Value);
            following.Value = true;
            Assert.False(availability.CanSort.Value);

            Assert.True(availability.CanZoom.Value);
            Assert.True(availability.CanTransform.Value);
            Assert.True(availability.CanCrop.Value);
            tab.Gallery.IsGalleryExpanded.Value = true;
            Assert.False(availability.CanZoom.Value);
            Assert.False(availability.CanTransform.Value);
            Assert.False(availability.CanCrop.Value);
            tab.Gallery.IsGalleryExpanded.Value = false;
            Assert.True(availability.CanCrop.Value);
        }
        finally
        {
            following.Value = wasFollowing;
        }
    }

    [Fact]
    public void NavigationSteps_SameAnswers_NotifyNothing()
    {
        using var vm = NewWindow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        ShowFile(tab, "0.jpg");
        var availability = vm.Availability;
        var changes = 0;
        using var counters = CountChanges(availability, () => changes++);

        for (var i = 1; i <= 50; i++)
        {
            ShowFile(tab, $"{i}.jpg");
        }

        Assert.Equal(0, changes);
    }

    [Fact]
    public void StandIn_WhileLoading_ChangesNoAnswer()
    {
        using var vm = NewWindow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        ShowFile(tab);
        var availability = vm.Availability;
        var changes = 0;
        using var counters = CountChanges(availability, () => changes++);

        tab.ShowLoading(null);
        tab.ShowStandIn(new object());

        Assert.Equal(0, changes);
        Assert.True(availability.HasImage.Value);
        Assert.True(availability.CanTransform.Value);
        Assert.True(availability.CanCopyImage.Value);
    }

    [Fact]
    public void SubscriberChangingAnInput_LastValuesWin()
    {
        using var vm = NewWindow();
        ShowFile(vm.WindowTabs.ActiveTab.Value);
        vm.WindowSettings.IsScrollingEnabled.Value = false;
        // CanZoom is written before CanCrop, so a pass that went on after its subscriber derived would write CanCrop
        // from the inputs it read before the rename
        using var renamer = vm.Availability.CanZoom.AsObservable().Subscribe(vm, static (canZoom, window) =>
        {
            if (!canZoom)
            {
                window.IsEditableTitlebarOpen.Value = true;
            }
        });

        vm.WindowSettings.IsScrollingEnabled.Value = true;

        Assert.False(vm.Availability.CanZoom.Value);
        Assert.False(vm.Availability.CanCrop.Value);
    }

    [Fact]
    public void ThrowingSubscriber_DoesNotFreezeTheAnswers()
    {
        using var vm = NewWindow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        ShowFile(tab);
        var availability = vm.Availability;
        var hasThrown = false;
        // Avalonia binds through INotifyPropertyChanged, whose handlers R3 raises outside its per-observer catch
        PropertyChangedEventHandler thrower = (_, _) =>
        {
            if (hasThrown)
            {
                return;
            }

            hasThrown = true;
            throw new InvalidOperationException("The subscriber failed.");
        };
        // One input whose single derive changes the throwing answer and answers written after it, so no later derive
        // from another input writes them instead
        var bindable = (INotifyPropertyChanged)availability.CanZoom;
        bindable.PropertyChanged += thrower;
        try
        {
            Record.Exception(() => tab.Gallery.IsGalleryExpanded.Value = true);
            Assert.True(hasThrown);
            // Written after the throwing one, they hold their new values before any other input changes
            Assert.False(availability.CanZoom.Value);
            Assert.False(availability.CanTransform.Value);
            Assert.False(availability.CanCrop.Value);

            tab.Gallery.IsGalleryExpanded.Value = false;
            Assert.True(availability.CanZoom.Value);
            Assert.True(availability.CanTransform.Value);
            Assert.True(availability.CanCrop.Value);

            vm.WindowSettings.IsScrollingEnabled.Value = true;
            Assert.False(availability.CanZoom.Value);

            vm.WindowSettings.IsScrollingEnabled.Value = false;
            Assert.True(availability.CanZoom.Value);
            Assert.True(availability.HasFile.Value);
        }
        finally
        {
            bindable.PropertyChanged -= thrower;
            tab.Gallery.IsGalleryExpanded.Value = false;
            vm.WindowSettings.IsScrollingEnabled.Value = false;
        }
    }

    [Fact]
    public void PastedSvg_PrintsAndCopiesButDoesNotSave()
    {
        using var vm = NewWindow();
        var tab = vm.WindowTabs.ActiveTab.Value;

        tab.DisplaySingleImage(new ImageModel
        {
            Image = new SvgDrawing(10, 10, new SvgGroup(null, 1, null, [])),
            ImageType = ImageType.Svg,
            SvgSourcePath = "pasted.svg"
        }, SingleImageType.Clipboard);

        Assert.True(vm.Availability.CanPrint.Value);
        Assert.True(vm.Availability.CanCopyImage.Value);
        Assert.False(vm.Availability.HasImage.Value);
    }

    [Fact]
    public void SvgThatStatesNoSize_SavesAsButDoesNotSave()
    {
        using var vm = NewWindow();
        var tab = vm.WindowTabs.ActiveTab.Value;

        tab.Display(new ImageModel
        {
            FileInfo = new FileInfo("a.svg"), Image = new object(), ImageType = ImageType.Svg, IsSvgWithoutSize = true
        });

        Assert.False(vm.Availability.Allows(Actions.Save));
        Assert.True(vm.Availability.Allows(Actions.SaveAs));

        ShowFile(tab);

        Assert.True(vm.Availability.CanSave.Value);
    }

    [Fact]
    public void Watch_FollowsTheRuleAcrossTabs()
    {
        // The navigation step needs a tab with an iterator, which needs the services
        _core.InitializeNavigation(TestTabServices.For(_core.SharedCache), new NavigationService());
        using var vm = NewWindow();
        var a = vm.WindowTabs.ActiveTab.Value;
        var copy = new List<bool>();
        var next = new List<bool>();
        var open = new List<bool>();
        using var copyWatch = vm.Availability.Watch(Actions.CopyFile).Subscribe(copy.Add);
        using var nextWatch = vm.Availability.Watch(Actions.Next).Subscribe(next.Add);
        using var openWatch = vm.Availability.Watch(Actions.Open).Subscribe(open.Add);
        Assert.False(copy[^1]);
        Assert.False(next[^1]);

        ShowFile(a);
        Assert.True(copy[^1]);
        Assert.False(next[^1]);

        var files = new[] { new FileInfo("a.jpg"), new FileInfo("b.jpg"), new FileInfo("c.jpg") };
        a.Initialize();
        a.ImageIterator!.Initialize(files, 0);
        Assert.True(next[^1]);

        // A navigation step to the last file
        a.ImageIterator.Initialize(files, 2);
        Assert.False(next[^1]);
        a.ImageIterator.Initialize(files, 1);
        Assert.True(next[^1]);

        var b = vm.WindowTabs.CreateTab();
        vm.WindowTabs.SelectTab(b);
        Assert.False(copy[^1]);
        Assert.False(next[^1]);

        vm.WindowTabs.SelectTab(a);
        Assert.True(copy[^1]);
        Assert.True(next[^1]);
        Assert.Equal([true], open);
    }

    [Fact]
    public void Allows_ReadsTheRuleOrTheTabsNavigation()
    {
        using var vm = NewWindow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        ShowFile(tab);
        var availability = vm.Availability;

        Assert.Equal(availability.CanCrop.Value, availability.Allows(Actions.Crop));
        Assert.Equal(tab.CanNavigateForwards.Value, availability.Allows(Actions.Next));
        Assert.Equal(tab.CanNavigateBackwards.Value, availability.Allows(Actions.First));
        Assert.True(availability.Allows(Actions.Paste));
    }

    [Fact]
    public void Allows_NavigationOfADisposedTab_IsFalse()
    {
        // The navigation step needs a tab with an iterator, which needs the services
        _core.InitializeNavigation(TestTabServices.For(_core.SharedCache), new NavigationService());
        using var vm = NewWindow();
        var tab = vm.WindowTabs.ActiveTab.Value;
        ShowFile(tab);
        tab.Initialize();
        tab.ImageIterator!.Initialize([new FileInfo("a.jpg"), new FileInfo("b.jpg"), new FileInfo("c.jpg")], 1);
        Assert.True(vm.Availability.Allows(Actions.Next));
        Assert.True(vm.Availability.Allows(Actions.Prev));

        tab.Dispose();

        Assert.False(vm.Availability.Allows(Actions.Next));
        Assert.False(vm.Availability.Allows(Actions.Prev));
    }

    [Fact]
    public async Task InputsFromTwoThreads_LastValuesWin()
    {
        using var vm = NewWindow();
        ShowFile(vm.WindowTabs.ActiveTab.Value);

        var renaming = Task.Run(() =>
        {
            for (var i = 0; i < 1001; i++)
            {
                vm.IsEditableTitlebarOpen.Value = !vm.IsEditableTitlebarOpen.Value;
            }
        }, TestContext.Current.CancellationToken);
        var scrolling = Task.Run(() =>
        {
            for (var i = 0; i < 1001; i++)
            {
                vm.WindowSettings.IsScrollingEnabled.Value = !vm.WindowSettings.IsScrollingEnabled.Value;
            }
        }, TestContext.Current.CancellationToken);
        await Task.WhenAll(renaming, scrolling);

        // An odd count leaves both flipped, and the answers follow the values the two threads raced to
        Assert.Equal(!vm.IsEditableTitlebarOpen.Value, vm.Availability.CanCrop.Value);
        Assert.Equal(!vm.WindowSettings.IsScrollingEnabled.Value, vm.Availability.CanZoom.Value);

        vm.IsEditableTitlebarOpen.Value = false;
        vm.WindowSettings.IsScrollingEnabled.Value = true;

        Assert.True(vm.Availability.CanCrop.Value);
        Assert.False(vm.Availability.CanZoom.Value);
    }

    [Fact]
    public void Dispose_StopsFollowing()
    {
        using var vm = NewWindow();
        ShowFile(vm.WindowTabs.ActiveTab.Value);
        vm.WindowSettings.IsScrollingEnabled.Value = false;
        var zoomed = vm.Availability.CanZoom.Value;
        Assert.True(zoomed);

        vm.Availability.Dispose();
        var derives = vm.Availability.DeriveCount;
        var error = Record.Exception(() => vm.WindowSettings.IsScrollingEnabled.Value = true);

        Assert.Null(error);
        Assert.Equal(zoomed, vm.Availability.CanZoom.Value);
        // No input reaches the module at all once disposed: a subscription left alive would still ask for a derive
        Assert.Equal(derives, vm.Availability.DeriveCount);
    }

    [Fact]
    public void CanSort_FollowingStoredButCannotFollow_IsOn()
    {
        using var vm = NewWindow();
        var following = vm.AppSettings.Activate().IsFollowingSystemSorting;
        var wasFollowing = following.Value;
        Assert.False(vm.AppSettings.Activate().CanFollowSystemSorting);

        try
        {
            // Stored as on, but the platform has no file manager to follow, so no file manager order is in effect
            following.Value = true;

            Assert.True(vm.Availability.CanSort.Value);
        }
        finally
        {
            following.Value = wasFollowing;
        }
    }

    [Fact]
    public void NullGlobalSettings_CountsAsNotFollowing()
    {
        using var vm = new MainWindowViewModel(null!, null!, null!, null!);

        Assert.True(vm.Availability.CanSort.Value);
    }

    // Counts every change of the ten answers after their current values
    private static IDisposable CountChanges(ActionAvailability availability, Action changed) =>
        Disposable.Combine(
            availability.HasFile.AsObservable().Skip(1).Subscribe(_ => changed()),
            availability.HasImage.AsObservable().Skip(1).Subscribe(_ => changed()),
            availability.CanCopyImage.AsObservable().Skip(1).Subscribe(_ => changed()),
            availability.CanSort.AsObservable().Skip(1).Subscribe(_ => changed()),
            availability.CanZoom.AsObservable().Skip(1).Subscribe(_ => changed()),
            availability.CanTransform.AsObservable().Skip(1).Subscribe(_ => changed()),
            availability.CanCrop.AsObservable().Skip(1).Subscribe(_ => changed()),
            availability.CanPrint.AsObservable().Skip(1).Subscribe(_ => changed()),
            availability.CanOptimize.AsObservable().Skip(1).Subscribe(_ => changed()),
            availability.ShowsCloseImage.AsObservable().Skip(1).Subscribe(_ => changed()));

    private sealed class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }
}
