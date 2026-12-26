using PicView.Avalonia.CustomControls;
using PicView.Avalonia.StartUp;
using PicView.Avalonia.UI;
using PicView.Core.Config;
using PicView.Core.DebugTools;
using PicView.Core.Localization;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.SettingsManagement;

public static class SettingsUpdater
{
    /// <summary>
    /// Restarts PicView with the default settings. The settings are reset after App Shutdown has saved them, so
    /// App Start loads the defaults. The config location mode is kept.
    /// </summary>
    public static Task ResetSettings(MainWindowLifecycle lifecycle) => lifecycle.RestartAsync(DeleteSettingsAsync);

    /// <inheritdoc cref="SettingsManager.SetConfigLocationAsync" />
    public static async ValueTask SetConfigLocation(MainWindow window, MainWindowViewModel vm, ConfigLocation mode)
    {
        var settings = vm.AppSettings.Activate();
        var result = await SetConfigLocationAsync(mode).ConfigureAwait(false);

        // Always resync, so a radio the user clicked snaps back to the mode in use
        await window.Dispatcher.InvokeAsync(() => settings.SyncConfigLocation(Settings.StartUp.ConfigLocation));

        var message = result switch
        {
            ConfigLocationChange.PortableNotWritable => TranslationManager.Translation.PortableNotWritable,
            ConfigLocationChange.SaveFailed or ConfigLocationChange.MoveIncomplete => TranslationManager.Translation.UnexpectedError,
            _ => null
        };
        if (message is not null)
        {
            // Not awaited: the tooltip stays up for seconds and must not keep the action command busy
            window.Dispatcher.Post(() =>
                _ = TooltipHelper.ShowTooltipMessageAsync(message, true, window, TimeSpan.FromSeconds(4)));
        }
    }

    private static async Task DeleteSettingsAsync()
    {
        try
        {
            await ResetDefaultsAsync().ConfigureAwait(true);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(SettingsUpdater), nameof(ResetSettings), e);
        }
    }
}
