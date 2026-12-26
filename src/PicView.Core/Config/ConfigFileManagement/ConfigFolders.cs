using PicView.Core.DebugTools;
using PicView.Core.FileHandling;

namespace PicView.Core.Config.ConfigFileManagement;

/// <summary>
/// Knows the two possible config folders and which one is in use.
/// </summary>
public static class ConfigFolders
{
    public const string SettingsFileName = "UserSettings.json";

    private static string _defaultLocalDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Config");

    private static string _defaultRoamingDirectory = UserFolder();

    private static readonly Lock ResolveLock = new();
    private static volatile string? _current;

    /// <summary>
    /// Serializes config folder switches against config writes. Not reentrant: a holder must never call
    /// anything that waits on it again.
    /// </summary>
    internal static readonly SemaphoreSlim Gate = new(1, 1);

    public static IReadOnlyList<string> KnownFileNames { get; } =
    [
        SettingsFileName,
        "keybindings.json",
        "FileHistory.json",
        "Favorites.json",
        "SettingsWindow.json",
        "ImageInfoWindow.json",
        "KeybindingWindowConfig.json",
        "CropWindow.json",
        "EffectsWindow.json",
        "ResizeWindow.json",
        "BatchResizeWindow.json",
        "PrintWindow.json",
        "Comparison.json"
    ];

    /// <summary>The folder next to the executable.</summary>
    public static string LocalDirectory { get; private set; } = _defaultLocalDirectory;

    /// <summary>The roaming application data folder.</summary>
    public static string RoamingDirectory { get; private set; } = _defaultRoamingDirectory;

    /// <summary>
    /// The resolved config folder. Resolves it on first read.
    /// </summary>
    public static string Current
    {
        get
        {
            var current = _current;
            if (current is not null)
            {
                return current;
            }

            lock (ResolveLock)
            {
                return _current ?? ResolveAtStartup();
            }
        }
    }

    /// <summary>The folder that is not <see cref="Current" />.</summary>
    public static string OtherFolder => IsSame(Current, LocalDirectory) ? RoamingDirectory : LocalDirectory;

    /// <summary>
    /// Picks the folder to use at startup and stores it in <see cref="Current" />. Never creates a settings file.
    /// </summary>
    public static string ResolveAtStartup()
    {
        string resolved;
        if (OperatingSystem.IsMacOS())
        {
            resolved = RoamingDirectory;
        }
        else
        {
            var localSettings = Path.Combine(LocalDirectory, SettingsFileName);
            var roamingSettings = Path.Combine(RoamingDirectory, SettingsFileName);
            var hasLocal = HasContent(localSettings);
            var hasRoaming = HasContent(roamingSettings);

            switch (hasLocal)
            {
                case true when hasRoaming:
                    // As old as each other when one is a copy of the other: MoveToUserFolder could not delete it
                    resolved = File.GetLastWriteTimeUtc(roamingSettings) >= File.GetLastWriteTimeUtc(localSettings)
                        ? RoamingDirectory
                        : LocalDirectory;
                    break;
                case true:
                    resolved = LocalDirectory;
                    break;
                default:
                {
                    if (hasRoaming)
                    {
                        resolved = RoamingDirectory;
                    }
                    else
                    {
                        resolved = FolderFor(ConfigLocation.Auto);
                    }

                    break;
                }
            }
        }

        _current = resolved;
        return resolved;
    }

    /// <summary>
    /// The folder a mode points to. Does not check whether Portable is writable, that is the caller's job.
    /// </summary>
    public static string FolderFor(ConfigLocation mode)
    {
        if (OperatingSystem.IsMacOS())
        {
            return RoamingDirectory;
        }

        return mode switch
        {
            ConfigLocation.Portable => LocalDirectory,
            ConfigLocation.Roaming => RoamingDirectory,
            // A Linux program folder is replaced by an update, and shared when it is writable at all
            _ => !OperatingSystem.IsLinux() && FileHelper.IsDirectoryWritable(LocalDirectory)
                ? LocalDirectory
                : RoamingDirectory
        };
    }

    /// <summary>
    /// Moves every known config file from <paramref name="from" /> to <paramref name="to" />, overwriting the target.
    /// An empty source file is deleted instead, so it never replaces a real one, and so is a temporary file that a
    /// crash during a save left. The caller must hold <see cref="Gate" />.
    /// </summary>
    /// <returns>False if any file failed; the others are still moved.</returns>
    internal static Task<bool> MoveAllAsync(string from, string to, bool includeSettings) =>
        Task.FromResult(MoveAll(from, to, includeSettings, out _));

    /// <inheritdoc cref="MoveAllAsync" />
    /// <param name="moved">How many files were moved into <paramref name="to" />.</param>
    internal static bool MoveAll(string from, string to, bool includeSettings, out int moved)
    {
        var ok = true;
        moved = 0;
        try
        {
            Directory.CreateDirectory(to);
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(ConfigFolders), nameof(MoveAllAsync), ex);
            return false;
        }

        foreach (var name in KnownFileNames)
        {
            if (!includeSettings && string.Equals(name, SettingsFileName, StringComparison.Ordinal))
            {
                continue;
            }

            var source = Path.Combine(from, name);
            AtomicFile.DeleteLeftover(source);
            try
            {
                var info = new FileInfo(source);
                if (!info.Exists)
                {
                    continue;
                }

                if (info.Length == 0)
                {
                    info.Delete();
                    continue;
                }

                File.Move(source, Path.Combine(to, name), overwrite: true);
                moved++;
            }
            catch (Exception ex)
            {
                DebugHelper.LogDebug(nameof(ConfigFolders), nameof(MoveAllAsync), ex);
                ok = false;
            }
        }

        return ok;
    }

    /// <summary>
    /// Copies every known config file other than the settings file that is missing or empty in <see cref="Current" />
    /// but has content in <see cref="OtherFolder" />. Older versions looked each file up on its own, so an upgraded
    /// install can have its files split across both folders. Never moves or deletes anything in the other folder.
    /// Does nothing on macOS, which only uses the roaming folder.
    /// </summary>
    internal static void AdoptMissingFiles()
    {
        if (OperatingSystem.IsMacOS())
        {
            return;
        }

        AdoptMissingFiles(OtherFolder, Current);
    }

    // Most installs have only one config folder. Avoid constructing and probing every possible path in the other.
    internal static void AdoptMissingFiles(string other, string current)
    {
        if (!Directory.Exists(other))
        {
            return;
        }

        var ready = false;
        foreach (var name in KnownFileNames)
        {
            if (string.Equals(name, SettingsFileName, StringComparison.Ordinal))
            {
                continue;
            }

            try
            {
                var source = Path.Combine(other, name);
                if (!HasContent(source))
                {
                    continue;
                }

                var target = Path.Combine(current, name);
                if (HasContent(target))
                {
                    continue;
                }

                if (!ready)
                {
                    Directory.CreateDirectory(current);
                    ready = true;
                }

                // The target is missing or empty here, so overwriting never replaces a real file
                File.Copy(source, target, overwrite: true);
            }
            catch (Exception ex)
            {
                DebugHelper.LogDebug(nameof(ConfigFolders), nameof(AdoptMissingFiles), ex);
            }
        }
    }

    /// <summary>
    /// Moves the known config files from the program's folder to the user's own, where Auto keeps them on Linux. A file
    /// stays where it is when the user's folder has one with content that is not older. One that cannot be deleted
    /// from the program's folder still counts as moved, since that folder may be read-only.
    /// </summary>
    internal static void MoveToUserFolder(string from, string to)
    {
        if (!Directory.Exists(from) || IsSame(from, to))
        {
            return;
        }

        foreach (var name in KnownFileNames)
        {
            var source = Path.Combine(from, name);
            var target = Path.Combine(to, name);
            // Nothing saves there again
            AtomicFile.DeleteLeftover(source);
            try
            {
                if (!HasContent(source))
                {
                    continue;
                }

                var written = File.GetLastWriteTimeUtc(source);
                if (HasContent(target) && File.GetLastWriteTimeUtc(target) >= written)
                {
                    continue;
                }

                Directory.CreateDirectory(to);
                // Whole or not at all, and as old as it was, so one left behind is never taken for the newer one
                var temporary = AtomicFile.TempPathFor(target);
                File.Copy(source, temporary, overwrite: true);
                File.SetLastWriteTimeUtc(temporary, written);
                File.Move(temporary, target, overwrite: true);
            }
            catch (Exception ex)
            {
                DebugHelper.LogDebug(nameof(ConfigFolders), nameof(MoveToUserFolder), ex);
                continue;
            }

            try
            {
                File.Delete(source);
            }
            catch (Exception ex)
            {
                DebugHelper.LogDebug(nameof(ConfigFolders), nameof(MoveToUserFolder), ex);
            }
        }
    }

    /// <summary>
    /// The user's own config folder. Named also when the system's folder for them does not exist yet, as in a new home
    /// on Linux, where it would otherwise be empty and the settings would end up in the folder PicView was started from.
    /// </summary>
    internal static string UserFolder() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolderOption.DoNotVerify), "Ruben2776", "PicView", "Config");

    internal static void SetCurrent(string directory) => _current = directory;

    internal static void UseRoots(string localDirectory, string roamingDirectory)
    {
        LocalDirectory = localDirectory;
        RoamingDirectory = roamingDirectory;
        _current = null;
    }

    internal static void ResetRoots() => UseRoots(_defaultLocalDirectory, _defaultRoamingDirectory);

    /// <summary>
    /// Changes the folders <see cref="ResetRoots" /> returns to, and uses them now. Lets the tests keep every config
    /// write out of the real folders.
    /// </summary>
    internal static void UseDefaultRoots(string localDirectory, string roamingDirectory)
    {
        _defaultLocalDirectory = localDirectory;
        _defaultRoamingDirectory = roamingDirectory;
        ResetRoots();
    }

    private static bool HasContent(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info is { Exists: true, Length: > 0 };
        }
        catch
        {
            return false;
        }
    }

    internal static bool IsSame(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
