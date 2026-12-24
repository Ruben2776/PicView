using PicView.Core.Config;

namespace PicView.Tests.Config;

public class CoalescedSaveTests
{
    // Bounds each wait, so a failing test fails instead of hanging the run
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Soon_FiveRequestsWhileOneSaveRuns_SavesOnceMore()
    {
        var saves = 0;
        var gate = new TaskCompletionSource<bool>();
        var save = new CoalescedSave(async () => { saves++; return await gate.Task.ConfigureAwait(false); });

        for (var i = 0; i < 5; i++)
        {
            save.Soon();
        }
        Assert.Equal(1, saves);
        gate.SetResult(true);
        await save.Saving;

        Assert.Equal(2, saves);
    }

    [Fact]
    public async Task Soon_SaveThrows_NextRequestSavesAgain()
    {
        var saves = 0;
        var save = new CoalescedSave(() => { saves++; throw new IOException("disk full"); });

        save.Soon();
        await save.Saving;
        save.Soon();
        await save.Saving;

        Assert.Equal(2, saves);
    }

    [Fact]
    public void Soon_SaveEndsAtOnce_SavesOncePerRequest()
    {
        var saves = 0;
        var save = new CoalescedSave(() => { saves++; return ValueTask.FromResult(true); });

        save.Soon();
        save.Soon();

        Assert.Equal(2, saves);
    }

    [Fact]
    public async Task Saving_WhileTheSaveRunsItsSynchronousPart_IsNotCompleted()
    {
        using var entered = new ManualResetEventSlim();
        using var letGo = new ManualResetEventSlim();
        var save = new CoalescedSave(() =>
        {
            entered.Set();
            letGo.Wait(WaitLimit);
            return ValueTask.FromResult(true);
        });

        var soon = Task.Run(save.Soon, TestContext.Current.CancellationToken);
        Assert.True(entered.Wait(WaitLimit, TestContext.Current.CancellationToken));
        var saving = save.Saving;
        var completedDuringTheSave = saving.IsCompleted;
        letGo.Set();
        await soon.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

        Assert.False(completedDuringTheSave);
        await save.Saving.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Saving_AfterARun_IsAnotherTask()
    {
        var save = new CoalescedSave(() => ValueTask.FromResult(true));
        var before = save.Saving;

        save.Soon();

        Assert.NotSame(before, save.Saving);
        Assert.True(before.IsCompleted);
        Assert.True(save.Saving.IsCompleted);
    }
}
