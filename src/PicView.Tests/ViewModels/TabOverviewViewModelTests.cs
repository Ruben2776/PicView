using PicView.Core.IPlatform;
using PicView.Core.Localization;
using PicView.Core.Models;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Tests.ViewModels;

[Collection("Sequential")]
public class TabOverviewViewModelTests
{
    private readonly CoreViewModel _core;

    public TabOverviewViewModelTests()
    {
        SetDefaults();
        TranslationManager.Init();
        _core = new CoreViewModel(null, file => new ImageModel { FileInfo = file });
    }

    [Fact]
    public void InsertTab_DoesNotChangeActiveTab_AndKeepsIndex()
    {
        var vm = new MainWindowViewModel(_core, _core.Translation, _core.AppSettings, _core.GallerySettings);
        var tabs = vm.WindowTabs;
        tabs.SetViewFactory(new NoViews());
        var active = tabs.ActiveTab.Value;

        var before = tabs.InsertTab(0);
        var after = tabs.InsertTab(2);
        var clamped = tabs.InsertTab(99);

        Assert.Equal([before, active, after, clamped], tabs.Tabs.Value);
        Assert.Same(active, tabs.ActiveTab.Value);
        Assert.True(active.IsSelected);
        Assert.All([before, after, clamped], tab => Assert.False(tab.IsSelected));
        Assert.All([before, after, clamped], tab => Assert.NotNull(tab.Views));
    }

    [Fact]
    public void SelectNextTabAndSelectPreviousTab_GoThroughTheTabsAndWrapAround()
    {
        var tabs = new MainWindowViewModel(_core, _core.Translation, _core.AppSettings, _core.GallerySettings).WindowTabs;
        var first = tabs.ActiveTab.Value;
        var second = tabs.InsertTab(1);
        var third = tabs.InsertTab(2);

        List<TabViewModel> next = [], previous = [];
        for (var i = 0; i < 3; i++)
        {
            tabs.SelectNextTab();
            next.Add(tabs.ActiveTab.Value);
        }

        for (var i = 0; i < 3; i++)
        {
            tabs.SelectPreviousTab();
            previous.Add(tabs.ActiveTab.Value);
        }

        Assert.Equal([second, third, first], next);
        Assert.Equal([third, second, first], previous);
    }

    [Fact]
    public void SelectNextTabAndSelectPreviousTab_OnlyOneTab_KeepIt()
    {
        var tabs = new MainWindowViewModel(_core, _core.Translation, _core.AppSettings, _core.GallerySettings).WindowTabs;
        var only = tabs.ActiveTab.Value;

        tabs.SelectNextTab();
        Assert.Same(only, tabs.ActiveTab.Value);
        tabs.SelectPreviousTab();
        Assert.Same(only, tabs.ActiveTab.Value);
    }

    private sealed class NoViews : ITabViewFactory
    {
        public ITabViews Attach(TabViewModel tab) => new Views();

        private sealed class Views : ITabViews
        {
            public IReadOnlyBindableReactiveProperty<object?> View { get; } = new BindableReactiveProperty<object?>();
            public void Dispose() { }
        }
    }
}
