using Avalonia.Threading;
using ImageMagick;
using PicView.Avalonia.UI;
using PicView.Core.DebugTools;
using PicView.Core.Localization;
using PicView.Core.Metadata;
using PicView.Core.ViewModels;
using R3;

namespace PicView.Avalonia.FileSystem;

/// <summary>
/// The Actions that open the location of the Shown File's photo in a map. Each says so when the photo has no location.
/// </summary>
public static class MapActions
{
    public static ValueTask OpenInGoogleMaps(MainWindowViewModel vm) =>
        OpenAsync(vm, MetadataReader.ReadExifProfile, static exif => exif.OpenGoogleMaps(Unit.Default));

    public static ValueTask OpenInBingMaps(MainWindowViewModel vm) =>
        OpenAsync(vm, MetadataReader.ReadExifProfile, static exif => exif.OpenBingMaps(Unit.Default));

    // What both run. The tests pass their own readProfile and openMap, so none opens a browser
    internal static async ValueTask OpenAsync(MainWindowViewModel vm, Func<FileInfo, ExifProfile?> readProfile,
        Action<ExifViewModel> openMap)
    {
        if (vm.WindowTabs.ActiveTab.CurrentValue?.Model.FileInfo is not { } file)
        {
            return;
        }

        var profile = await Task.Run(() => readProfile(file)).ConfigureAwait(false);

        // One call, so the window cannot close between the check and the Exif view model it would leave undisposed
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (vm.WindowSettings.IsDisposed ||
                !string.Equals(vm.WindowTabs.ActiveTab.CurrentValue?.Model.FileInfo?.FullName, file.FullName,
                    StringComparison.Ordinal))
            {
                return;
            }

            // Image Information makes one too, and disposes it when it closes
            vm.Exif ??= new ExifViewModel(vm.Translation.LanguageChanged);
            vm.Exif.UpdateGpsValues(profile);

            if (string.IsNullOrEmpty(vm.Exif.GoogleLink.CurrentValue))
            {
                TooltipHelper.ShowTooltipMessage(vm, TranslationManager.Translation.NoLocation ?? string.Empty,
                    center: true);
                return;
            }

            try
            {
                openMap(vm.Exif);
            }
            catch (Exception e)
            {
                // No browser is set up to open the link with
                DebugHelper.LogDebug(nameof(MapActions), nameof(OpenAsync), e);
            }
        });
    }
}
