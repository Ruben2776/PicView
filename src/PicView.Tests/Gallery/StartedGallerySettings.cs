using PicView.Core.Config;
using PicView.Core.ViewModels;
using PicView.Tests.Config;

namespace PicView.Tests.Gallery;

/// <summary>
/// A <see cref="GallerySharedSettingsViewModel"/> with its write-throughs and commands started, for tests that expect a
/// stored write.
/// </summary>
internal static class StartedGallerySettings
{
    internal static GallerySharedSettingsViewModel New(Func<ValueTask<bool>>? save = null)
    {
        var settings = new GallerySharedSettingsViewModel(save is null ? TestSave.None() : new CoalescedSave(save));
        settings.Start();
        return settings;
    }
}
