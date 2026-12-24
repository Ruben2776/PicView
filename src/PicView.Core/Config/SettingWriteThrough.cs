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

    /// <summary>
    /// Like <see cref="WriteThrough{T}"/>, for a setting picked from a list. A value that is no choice, as -1 when a
    /// drop-down has no selection, is neither written nor saved, and neither is the last choice when it comes back.
    /// </summary>
    internal static void WriteChoiceThrough(this CoalescedSave save, BindableReactiveProperty<int> setting,
        Action<int> write, Func<int, bool> isChoice)
    {
        // Compared with the last choice, not with the record: the glass theme reads as a blur whatever is stored
        var last = setting.Value;
        save.WriteThrough(setting, value =>
        {
            last = value;
            write(value);
        }, value => value != last && isChoice(value));
    }
}
