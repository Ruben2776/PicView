using Avalonia.Threading;
using R3;

namespace PicView.Avalonia.UI;

/// <summary>
/// Subscriptions that update controls, for observables that may emit on another thread, such as a tab's comparison,
/// which changes on the thread that shows the tab's next pair.
/// </summary>
internal static class UIThreadSubscriptions
{
    /// <summary>
    /// Runs <paramref name="show"/> on the UI thread for every value: at once when the value comes on the UI thread,
    /// else posted. <paramref name="show"/> reads the state it shows when it runs, so a posted run shows the latest
    /// state rather than the one it was posted for.
    /// </summary>
    public static IDisposable SubscribeOnUIThread<T>(this Observable<T> source, Action show,
        Action<Result> onCompleted) =>
        source.Subscribe((Show: show, OnCompleted: onCompleted), static (_, state) => RunOnUIThread(state.Show),
            static (result, state) => state.OnCompleted(result));

    /// <summary>
    /// Like the overload above, and hands <paramref name="state"/> to both handlers, so they can be static and capture
    /// nothing.
    /// </summary>
    public static IDisposable SubscribeOnUIThread<T, TState>(this Observable<T> source, TState state,
        Action<TState> show, Action<Result, TState> onCompleted) =>
        source.Subscribe((State: state, Show: show, OnCompleted: onCompleted),
            static (_, x) => RunOnUIThread(x.Show, x.State),
            static (result, x) => x.OnCompleted(result, x.State));

    private static void RunOnUIThread(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
            return;
        }

        Dispatcher.UIThread.Post(action, DispatcherPriority.Send);
    }

    private static void RunOnUIThread<TState>(Action<TState> action, TState state)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action(state);
            return;
        }

        Post(action, state);
    }

    // On its own, since its closure is made as the method starts: a value on the UI thread then makes none
    private static void Post<TState>(Action<TState> action, TState state) =>
        Dispatcher.UIThread.Post(() => action(state), DispatcherPriority.Send);
}
