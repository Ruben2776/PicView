using PicView.Core.Config;
using PicView.Core.Gallery;
using PicView.Core.ViewModels;

namespace PicView.Tests.Gallery;

/// <summary>
/// The shared settings cover auto-hide, item and line spacing, motion photo badges and the gallery mouse behavior.
/// The look, which belongs to each Main Window, is pinned by WindowGallerySettingsTests.
/// </summary>
[Collection("Sequential")]
public class GallerySharedSettingsViewModelTests
{
    private int _saves;

    public GallerySharedSettingsViewModelTests()
    {
        SetDefaults();
    }

    private GallerySharedSettingsViewModel Create() => StartedGallerySettings.New(CountingSave);

    private GallerySharedSettingsViewModel Unstarted() => new(new CoalescedSave(CountingSave));

    private ValueTask<bool> CountingSave()
    {
        _saves++;
        return ValueTask.FromResult(true);
    }

    [Fact]
    public void AutoHideDockedGallery_DefaultsOff_SavesChangesAndReadsBackThePreference()
    {
        var shared = Create();
        Assert.False(shared.AutoHideDockedGallery.Value);
        Assert.Equal(0, _saves);

        shared.AutoHideDockedGallery.Value = true;
        Assert.True(Settings.Gallery.AutoHideDockedGallery);
        Assert.True(Unstarted().AutoHideDockedGallery.Value);
        Assert.Equal(1, _saves);

        shared.AutoHideDockedGallery.Value = false;
        Assert.False(Settings.Gallery.AutoHideDockedGallery);
        Assert.Equal(2, _saves);
    }

    [Fact]
    public void SpacingsAndBadge_Changed_WriteTheRecordAndSaveThroughTheInjectedSave()
    {
        var shared = Create();

        shared.GalleryItemSpacing.Value = 12;
        shared.GalleryLineSpacing.Value = 9;
        shared.ShowMotionPhotoBadges.Value = !Settings.Gallery.ShowMotionPhotoBadges;

        Assert.Equal(12, Settings.Gallery.ItemSpacing);
        Assert.Equal(9, Settings.Gallery.LineSpacing);
        Assert.Equal(shared.ShowMotionPhotoBadges.Value, Settings.Gallery.ShowMotionPhotoBadges);
        Assert.Equal(3, _saves);
    }

    [Fact]
    public void MouseBehavior_DefaultsToDragImage_SavesChangesAndReadsBack()
    {
        var shared = Create();
        Assert.Equal(0, shared.GalleryMouseBehaviorIndex.Value);

        shared.GalleryMouseBehaviorIndex.Value = 2;

        Assert.Equal(GalleryMouseBehavior.DragToScroll, Settings.Gallery.GalleryMouseBehavior);
        Assert.Equal(2, Unstarted().GalleryMouseBehaviorIndex.Value);
        Assert.Equal(1, _saves);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void MouseBehavior_NoChoice_IsNeitherWrittenNorSaved(int index)
    {
        var shared = Create();

        shared.GalleryMouseBehaviorIndex.Value = index;

        Assert.Equal(GalleryMouseBehavior.DragImage, Settings.Gallery.GalleryMouseBehavior);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public void MouseBehavior_UnknownStoredValue_ReadsAsDragImage()
    {
        Settings.Gallery.GalleryMouseBehavior = (GalleryMouseBehavior)7;

        Assert.Equal(0, Create().GalleryMouseBehaviorIndex.Value);
    }

    [Fact]
    public void AnySetting_ChangedBeforeStart_WritesAndSavesNothing()
    {
        var shared = Unstarted();
        object Stored() => (Settings.Gallery.ItemSpacing, Settings.Gallery.LineSpacing,
            Settings.Gallery.ShowMotionPhotoBadges, Settings.Gallery.AutoHideDockedGallery,
            Settings.Gallery.GalleryMouseBehavior);
        var before = Stored();

        shared.AutoHideDockedGallery.Value = true;
        shared.GalleryItemSpacing.Value = 12;
        shared.GalleryLineSpacing.Value = 9;
        shared.ShowMotionPhotoBadges.Value = !Settings.Gallery.ShowMotionPhotoBadges;
        shared.GalleryMouseBehaviorIndex.Value = 2;

        Assert.Equal(before, Stored());
        Assert.Equal(0, _saves);
    }

    [Fact]
    public void Start_CalledTwiceAndFromManyThreads_SavesOncePerChange()
    {
        var shared = Unstarted();

        Parallel.For(0, 16, _ => shared.Start());
        shared.Start();
        shared.GalleryItemSpacing.Value = 12;

        Assert.Equal(1, _saves);
    }

    [Fact]
    public async Task ItemSpacing_ChangedManyTimesWhileOneSaveRuns_SavesOnceMoreWithTheLastValue()
    {
        var saves = 0;
        var gate = new TaskCompletionSource<bool>();
        var save = new CoalescedSave(async () => { saves++; return await gate.Task; });
        var shared = new GallerySharedSettingsViewModel(save);
        shared.Start();

        for (var spacing = 10; spacing <= 50; spacing += 10)
        {
            shared.GalleryItemSpacing.Value = spacing;
        }
        gate.SetResult(true);
        await save.Saving;

        Assert.Equal(50, Settings.Gallery.ItemSpacing);
        Assert.Equal(2, saves);
    }

    [Fact]
    public async Task ItemSpacing_SaveThrows_KeepsWritingTheRecord()
    {
        var save = new CoalescedSave(() => throw new IOException("disk full"));
        var shared = new GallerySharedSettingsViewModel(save);
        shared.Start();

        shared.GalleryItemSpacing.Value = 12;
        await save.Saving;
        shared.GalleryItemSpacing.Value = 14;
        await save.Saving;

        Assert.Equal(14, Settings.Gallery.ItemSpacing);
    }
}
