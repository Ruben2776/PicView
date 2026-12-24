using PicView.Core.DebugTools;
using R3;

namespace PicView.Core.Config;

/// <summary>
/// The one write path of an App Setting (ADR-0058).
/// </summary>
internal static class SettingWriteThrough
{
    /// <summary>
    /// From now on, writes each change of the setting to the settings record and asks for a save. A value
    /// <paramref name="accepts"/> refuses is neither written nor saved.
    /// </summary>
    internal static void WriteThrough<T>(this CoalescedSave save, BindableReactiveProperty<T> setting,
        Action<T> write, Func<T, bool>? accepts = null)
    {
        setting.Skip(1).Subscribe((Save: save, Write: write, Accepts: accepts), static (value, state) =>
        {
            if (state.Accepts?.Invoke(value) == false)
            {
                return;
            }

            state.Write(value);
            state.Save.Soon();
        }, DebugHelper.LogError<(CoalescedSave Save, Action<T> Write, Func<T, bool>? Accepts)>(
            nameof(SettingWriteThrough), nameof(WriteThrough)));
    }
}
