using PicView.Core.Models;
using PicView.Core.ViewModels;

namespace PicView.Tests.Config;

[Collection("Sequential")]
public class SettingsSaveTests
{
    public SettingsSaveTests()
    {
        SetDefaults();
    }

    [Fact]
    public async Task SettingsSave_AGlobalAndAGallerySettingChangeDuringOneSave_SavesExactlyOnceMore()
    {
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var saves = 0;
        var core = new CoreViewModel(null, _ => new ImageModel(), saveSettings: () =>
            Interlocked.Increment(ref saves) is 1 ? new ValueTask<bool>(gate.Task) : ValueTask.FromResult(true));
        core.GallerySettings.Start();
        var settings = core.AppSettings.Activate();

        settings.IsFileHistoryEnabled.Value ^= true; // save 1 starts and is held
        settings.IsShowingTaskbarProgress.Value ^= true;
        core.GallerySettings.ShowMotionPhotoBadges.Value ^= true;
        Assert.Equal(1, saves);
        gate.SetResult(true);
        await core.SettingsSave.Saving;

        Assert.Equal(2, saves);
    }
}
