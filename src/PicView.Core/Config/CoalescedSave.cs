using PicView.Core.DebugTools;

namespace PicView.Core.Config;

/// <summary>
/// At most one save runs; a request made meanwhile is followed by exactly one more.
/// </summary>
/// <param name="save">Saves the settings.</param>
public sealed class CoalescedSave(Func<ValueTask<bool>> save)
{
    private readonly Lock _lock = new();
    private int _state; // 0 idle; 1 a save runs; 2 a save runs and a change landed since it began
    private Task _saving = Task.CompletedTask;

    /// <summary>
    /// Completed when idle. While a save runs or waits it is not, and it completes when none does. Safe from any
    /// thread.
    /// </summary>
    public Task Saving
    {
        get
        {
            lock (_lock)
            {
                return _saving;
            }
        }
    }

    /// <summary>
    /// Starts a save, or marks the running one to save once more. Safe from any thread. Never throws.
    /// </summary>
    public void Soon()
    {
        TaskCompletionSource run;
        lock (_lock)
        {
            if (_state is not 0)
            {
                _state = 2;
                return;
            }

            _state = 1;
            run = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _saving = run.Task;
        }

        // Saving is published before save is called, and save is never called under the lock
        _ = SaveUntilClean(run);
    }

    private async Task SaveUntilClean(TaskCompletionSource run)
    {
        while (true)
        {
            try
            {
                await save().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                DebugHelper.LogDebug(nameof(CoalescedSave), nameof(SaveUntilClean), e);
            }

            lock (_lock)
            {
                // Clean: a change after this starts its own save
                if (_state is 1)
                {
                    _state = 0;
                    run.SetResult();
                    return;
                }

                // A change landed meanwhile, so save once more
                _state = 1;
            }
        }
    }
}
