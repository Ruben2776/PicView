using Avalonia.Threading;
using PicView.Avalonia.UI;
using R3;

namespace PicView.Tests.UI;

/// <summary>
/// The overload of <see cref="UIThreadSubscriptions"/> that hands its handlers a state, so they capture nothing.
/// </summary>
public class UIThreadSubscriptionsTests
{
    [AvaloniaFact]
    public void AValueOnTheUIThread_RunsAtOnce_WithTheState()
    {
        var shown = new List<string>();
        using var source = new Subject<int>();
        using var subscription = source.SubscribeOnUIThread(shown, static shown => shown.Add("shown"),
            static (_, _) => { });

        source.OnNext(1);

        Assert.Equal(["shown"], shown);
    }

    [AvaloniaFact]
    public async Task AValueOnAnotherThread_IsPosted_AndRunsOnTheUIThread_WithTheState()
    {
        var ranOnUIThread = new List<bool>();
        using var source = new Subject<int>();
        using var subscription = source.SubscribeOnUIThread(ranOnUIThread,
            static ranOnUIThread => ranOnUIThread.Add(Dispatcher.UIThread.CheckAccess()), static (_, _) => { });

        await Task.Run(() => source.OnNext(1), TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([true], ranOnUIThread);
    }

    [AvaloniaFact]
    public void AFailedCompletion_IsHandedOver_WithTheState()
    {
        var failures = new List<string>();
        using var source = new Subject<int>();
        using var subscription = source.SubscribeOnUIThread(failures, static _ => { },
            static (result, failures) => failures.Add(result.Exception!.Message));

        source.OnCompleted(Result.Failure(new InvalidOperationException("broken")));

        Assert.Equal(["broken"], failures);
    }
}
