using PicView.Core.DebugTools;
using R3;
#if DEBUG
using System.Diagnostics;
#endif

namespace PicView.Tests.DebugTools;

public class DebugHelperTests
{
#if DEBUG
    [Fact]
    public void LogError_WithState_LogsTheFailedCompletion()
    {
        using var writer = new StringWriter();
        using var listener = new TextWriterTraceListener(writer);
        Trace.Listeners.Add(listener);
        try
        {
            using var source = new Subject<int>();
            var received = new List<int>();
            using var subscription = source.Subscribe(received, static (value, list) => list.Add(value),
                DebugHelper.LogError<List<int>>(nameof(DebugHelperTests), "FailedMember"));

            source.OnNext(1);
            source.OnCompleted(Result.Failure(new InvalidOperationException("source failed")));

            Assert.Equal([1], received);
        }
        finally
        {
            Trace.Listeners.Remove(listener);
        }

        Assert.Contains($"{nameof(DebugHelperTests)}.FailedMember exception: source failed", writer.ToString());
    }
#else
    // Release logs nothing, so every subscription shares one handler instead of each allocating its own
    [Fact]
    public void LogError_InRelease_SharesOneHandler()
    {
        Assert.Same(DebugHelper.LogError("A", "B"), DebugHelper.LogError("C", "D"));
        Assert.Same(DebugHelper.LogError<string>("A", "B"), DebugHelper.LogError<string>("C", "D"));
    }
#endif
}
