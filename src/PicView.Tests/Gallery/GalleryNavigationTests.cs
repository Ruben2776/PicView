using PicView.Core.Localization;
using PicView.Core.Navigation;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Tests.Gallery;

[Collection("Sequential")]
public class GalleryNavigationTests
{
    public GalleryNavigationTests()
    {
        ObservableSystem.DefaultFrameProvider = new MockFrameProvider();
        SetDefaults();
        TranslationManager.Init();
    }

    [Fact]
    public async Task NavigateDirectionalAsync_WhenGalleryIsExpanded_DoesNotNavigateGallery()
    {
        // The Gallery Input Mode navigates the expanded gallery, so Next and Prev only move through the files
        var tabOverview = new TabOverviewViewModel(null!);
        var tab = tabOverview.ActiveTab.Value;
        tab.Gallery.Switcher.ToggleExpanded();

        NavigateTo? capturedNavigation = null;
        tab.Gallery.NavigateGalleryCommand.Subscribe(x => capturedNavigation = x);

        await tabOverview.NavigateDirectionalAsync(false, NavigateTo.Next);

        Assert.Null(capturedNavigation);
    }

    [Fact]
    public async Task NavigateDirectionalAsync_WhenGalleryIsNotExpanded_ShouldNotNavigateGallery()
    {
        // Arrange
        var tabOverview = new TabOverviewViewModel(null!);
        var tab = tabOverview.ActiveTab.Value;
        
        Assert.False(tab.Gallery.IsGalleryExpanded.Value);
        
        bool wasCalled = false;
        tab.Gallery.NavigateGalleryCommand.Subscribe(x => wasCalled = true);

        // Act
        // This might return early because SharedNavigation/ImageIterator is null,
        // which is fine, we just want to prove it didn't call Gallery Navigate.
        await tabOverview.NavigateDirectionalAsync(false, NavigateTo.Next);

        // Assert
        Assert.False(wasCalled);
    }

    [Fact]
    public async Task FileOrGalleryItem_WhenGalleryIsExpanded_MovesTheGallerySelectionLeftAndRight()
    {
        // The bottom bar's arrows move through the expanded gallery instead of changing the file
        var tabOverview = new TabOverviewViewModel(null!);
        var tab = tabOverview.ActiveTab.Value;
        tab.Gallery.Switcher.ToggleExpanded();

        var captured = new List<NavigateTo>();
        using var subscription = tab.Gallery.NavigateGalleryCommand.Subscribe(captured.Add);

        await tabOverview.NextFileOrGalleryItem();
        await tabOverview.PrevFileOrGalleryItem();

        Assert.Equal([NavigateTo.Next, NavigateTo.Previous], captured);
    }

    [Fact]
    public async Task FileOrGalleryItem_WhenGalleryIsNotExpanded_DoesNotNavigateGallery()
    {
        var tabOverview = new TabOverviewViewModel(null!);
        var tab = tabOverview.ActiveTab.Value;

        var wasCalled = false;
        using var subscription = tab.Gallery.NavigateGalleryCommand.Subscribe(_ => wasCalled = true);

        await tabOverview.NextFileOrGalleryItem();
        await tabOverview.PrevFileOrGalleryItem();

        Assert.False(wasCalled);
    }

    private class MockFrameProvider : FrameProvider
    {
        public override long GetFrameCount() => 0;
        public override void Register(IFrameRunnerWorkItem callback) => callback.MoveNext(0);
    }
}
