using System.Text.Json;
using System.Text.Json.Serialization;
using PicView.Core.Comparison;
using PicView.Core.Config.ConfigFileManagement;
using PicView.Core.DebugTools;

namespace PicView.Core.Config;

[JsonSourceGenerationOptions(AllowTrailingCommas = true, WriteIndented = true)]
[JsonSerializable(typeof(ComparisonSettings))]
internal partial class ComparisonGenerationContext : JsonSerializerContext;

/// <summary>
/// The comparison preferences, in their own file so App Start never reads them: Comparison.json is read the first time
/// <see cref="Settings" /> is, which is when a comparison starts. It is written when a comparison ends and at exit.
/// </summary>
public sealed class ComparisonConfig : ConfigFile
{
    private ComparisonConfig() : base("Comparison.json")
    {
    }

    private static readonly ComparisonConfig Instance = new();
    private static ComparisonSettings? _settings;

    /// <summary>
    /// The comparison preferences. The first read loads Comparison.json; a missing, empty or unreadable file gives the
    /// defaults.
    /// </summary>
    public static ComparisonSettings Settings => _settings ??= Load(Instance.FilePath);

    /// <summary>Whether <see cref="Settings" /> has been read since start.</summary>
    internal static bool IsLoaded => _settings is not null;

    /// <summary>
    /// Saves the preferences when they were read. Never reads the file. Never throws.
    /// </summary>
    public static Task SaveAsync() =>
        _settings is { } settings
            ? ConfigFileManager.SaveAsync(Instance, settings, typeof(ComparisonSettings),
                ComparisonGenerationContext.Default)
            : Task.CompletedTask;

    /// <summary>
    /// Resets the preferences with the other settings. When they were read, the defaults are kept, to be saved at exit;
    /// otherwise the file is deleted, so they still are not read.
    /// </summary>
    internal static void ResetDefaults()
    {
        if (_settings is not null)
        {
            _settings = new ComparisonSettings();
            return;
        }

        try
        {
            var path = Instance.FilePath;
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(ComparisonConfig), nameof(ResetDefaults), ex);
        }
    }

    /// <summary>
    /// Uses the defaults in place of what was read, with the other settings. Does nothing when nothing was read, so the
    /// file still is not read.
    /// </summary>
    internal static void UseDefaultsIfLoaded()
    {
        if (_settings is not null)
        {
            _settings = new ComparisonSettings();
        }
    }

#if DEBUG
    /// <summary>
    /// Uses the defaults without reading the file. For tests.
    /// </summary>
    internal static void UseDefaults() => _settings = new ComparisonSettings();

    /// <summary>
    /// Forgets what was read, so the next read of <see cref="Settings" /> reads the file again. For tests.
    /// </summary>
    internal static void Unload() => _settings = null;
#endif


    /// <summary>
    /// Reads the preferences from <paramref name="path" />. A missing, empty or unreadable file gives the defaults, and
    /// an unknown bar position is Bottom.
    /// </summary>
    internal static ComparisonSettings Load(string path)
    {
        ComparisonSettings? settings = null;
        try
        {
            if (File.Exists(path))
            {
                ReadOnlySpan<byte> json = File.ReadAllBytes(path);
                // A hand-edited file may start with a byte-order mark, which the reader does not skip itself
                if (json.StartsWith("﻿"u8))
                {
                    json = json[3..];
                }

                if (!json.IsEmpty)
                {
                    settings = JsonSerializer.Deserialize(json, ComparisonGenerationContext.Default.ComparisonSettings);
                }
            }
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(ComparisonConfig), nameof(Load), ex);
        }

        settings ??= new ComparisonSettings();
        if (settings.BarPosition is not (ComparisonBarPosition.Bottom or ComparisonBarPosition.Top
            or ComparisonBarPosition.Left or ComparisonBarPosition.Right))
        {
            settings.BarPosition = ComparisonBarPosition.Bottom;
        }

        return settings;
    }
}
