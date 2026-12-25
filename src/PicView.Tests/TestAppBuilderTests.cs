using Avalonia.Headless;
using Avalonia.Threading;

namespace PicView.Tests;

[Collection("Sequential")]
public class TestAppBuilderTests
{
    /// <summary>
    /// Work an earlier test left on the thread pool, such as a Print Job finishing its last page, may ask for the UI
    /// thread at any moment, also while the next test is set up.
    /// </summary>
    [Fact]
    public async Task SetUp_WhileAnotherThreadAsksForTheUIThread_KeepsItOnTheSessionThread()
    {
        var session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TestAppBuilder).Assembly);
        var cancellationToken = TestContext.Current.CancellationToken;
        using var stop = new CancellationTokenSource();
        var leftOverWork = Task.Factory.StartNew(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                _ = Dispatcher.UIThread;
            }
        }, cancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        try
        {
            for (var i = 0; i < 20; i++)
            {
                Assert.True(await session.Dispatch(() => Dispatcher.UIThread.CheckAccess(), cancellationToken));
            }
        }
        finally
        {
            await stop.CancelAsync();
            await leftOverWork;

            // Its tear-down frees the UI thread, which the loop above may have taken last
            await session.Dispatch(() => { }, cancellationToken);
        }
    }
}
