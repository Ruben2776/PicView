using PicView.Core.Config;

namespace PicView.Tests.Config;

/// <summary>
/// The save a test hands to settings when it does not look at saving.
/// </summary>
internal static class TestSave
{
    /// <summary>A save that writes no file.</summary>
    internal static CoalescedSave None() => new(static () => ValueTask.FromResult(true));
}
