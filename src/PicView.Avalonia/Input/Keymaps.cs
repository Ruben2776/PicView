using System.Text;
using PicView.Core.DebugTools;
using PicView.Core.IPlatform;
using PicView.Core.Keybindings;

namespace PicView.Avalonia.Input;

/// <summary>
/// Holds the application's current <see cref="Keymap"/> and owns reading and writing the keybindings file.
/// </summary>
public static class Keymaps
{
    /// <summary>
    /// The settings version that introduced mouse Keybinds.
    /// </summary>
    private const double MouseKeybindsVersion = 3.0;

    /// <summary>
    /// The settings version that made Up and Down Contextual Actions and added Left and Right.
    /// </summary>
    private const double GalleryNavigationKeybindsVersion = 3.1;

    /// <summary>
    /// The settings version that added the Frame Step and Playback Speed Contextual Actions.
    /// </summary>
    private const double AnimationKeybindsVersion = 3.3;

    /// <summary>
    /// The settings version that added the Panorama Action.
    /// </summary>
    private const double PanoramaKeybindVersion = 3.4;

    /// <summary>
    /// The settings version that added the Next tab and Previous tab Actions.
    /// </summary>
    private const double TabKeybindsVersion = 3.5;

    private static Keymap _current = Keymap.Empty;

    /// <summary>
    /// The current keymap.
    /// </summary>
    public static Keymap Current => 
        Volatile.Read(ref _current);

    public static void Replace(Keymap keymap) => 
        Volatile.Write(ref _current, keymap);

    /// <summary>
    /// Loads the user's keybindings file, falling back to the platform defaults when it is missing or unreadable.
    /// </summary>
    public static void Load(IPlatformSpecificService? platform)
    {
        var bytes = KeybindingFunctions.SetKeyBindingsFileAndReturnBytes();
        var keymap = Keymap.FromJson(bytes is null ? null : DecodeUtf8(bytes), DefaultJson(platform));
        if (bytes is not null && LoadedSettingsVersion < MouseKeybindsVersion)
        {
            // Keybindings files from before mouse Keybinds existed get the default ones
            keymap = keymap.WithDefaultMouseKeybinds(Defaults(platform));
        }

        if (bytes is not null && LoadedSettingsVersion < GalleryNavigationKeybindsVersion)
        {
            // Keybindings files from before Up and Down were contextual keep rotating and gain gallery Left and Right
            keymap = keymap.WithContextualNavigation(Defaults(platform));
        }

        if (bytes is not null && LoadedSettingsVersion < AnimationKeybindsVersion)
        {
            // Keybindings files from before animated images could be stepped and sped up gain the default Keybinds
            keymap = keymap.WithAnimationKeybinds(Defaults(platform));
        }

        if (bytes is not null && LoadedSettingsVersion < PanoramaKeybindVersion)
        {
            // Keybindings files from before a 360 photo could be opened as a sphere gain the default Keybind
            keymap = keymap.WithPanoramaKeybind(Defaults(platform));
        }

        if (bytes is not null && LoadedSettingsVersion < TabKeybindsVersion)
        {
            // Keybindings files from before the tabs could be switched between gain the default Keybinds
            keymap = keymap.WithTabKeybinds(Defaults(platform));
        }

        Replace(keymap);
    }

    /// <summary>
    /// The platform's default keymap.
    /// </summary>
    public static Keymap Defaults(IPlatformSpecificService? platform) =>
        Keymap.FromJson(null, DefaultJson(platform));

    public static async ValueTask SaveAsync()
    {
        try
        {
            await KeybindingFunctions.SaveKeyBindingsFile(Current.ToJson()).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            DebugHelper.LogDebug(nameof(Keymaps), nameof(SaveAsync), exception);
        }
    }

    public static KeymapResolution Resolve(Keybind keybind) => Current.Resolve(keybind);

    /// <summary>
    /// Makes <paramref name="keybind"/> the only Keybind of the favorite action for <paramref name="slot"/>,
    /// taking it from any other action, and saves the keybindings file. <c>null</c> unbinds the slot.
    /// </summary>
    public static async ValueTask SetFavoriteKeybindAsync(int slot, Keybind? keybind)
    {
        var action = KeybindCategoryDefinition.FavoriteAction(slot);
        Replace(Current.WithKeybinds(action, keybind is { } bound ? [bound] : []));
        await SaveAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Runs what <paramref name="resolution"/> points at. Does nothing until the window's Action runner is available.
    /// </summary>
    public static async ValueTask ExecuteAsync(KeymapResolution resolution, IActionRunner? actionRunner)
    {
        if (actionRunner is null || resolution.Value is not { } action)
        {
            return;
        }

        await actionRunner.Run(action).ConfigureAwait(false);
    }

    private static string DefaultJson(IPlatformSpecificService? platform) =>
        platform?.DefaultJsonKeyMap() ?? "{}";

    private static string DecodeUtf8(byte[] bytes)
    {
        var preamble = Encoding.UTF8.Preamble;
        var span = bytes.AsSpan();
        return Encoding.UTF8.GetString(span.StartsWith(preamble) ? span[preamble.Length..] : span);
    }
}
