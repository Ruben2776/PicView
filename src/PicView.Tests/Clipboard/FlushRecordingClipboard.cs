using System.Reflection;
using Avalonia.Input.Platform;

namespace PicView.Tests.Clipboard;

/// <summary>
/// Passes every call on to another clipboard and records the flushes, which the headless clipboard ignores.
/// </summary>
public class FlushRecordingClipboard : DispatchProxy
{
    private IClipboard _clipboard = null!;

    public int Count { get; private set; }

    /// <summary>Runs at each flush.</summary>
    public Action? Flushing { get; set; }

    public static IClipboard Create(IClipboard clipboard, out FlushRecordingClipboard recorder)
    {
        var proxy = Create<IClipboard, FlushRecordingClipboard>();
        recorder = (FlushRecordingClipboard)(object)proxy;
        recorder._clipboard = clipboard;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (string.Equals(targetMethod!.Name, nameof(IClipboard.FlushAsync), StringComparison.Ordinal))
        {
            Count++;
            Flushing?.Invoke();
        }

        return targetMethod.Invoke(_clipboard, args);
    }
}
