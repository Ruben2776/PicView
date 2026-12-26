using ImageMagick;
using PicView.Core.Saving;
using PicView.Core.ViewModels;

namespace PicView.Tests.Saving;

/// <summary>
/// The pixels of a Single Image whose reading waits until the test lets go, to do something while a write or a Size
/// Estimate runs.
/// </summary>
internal sealed class HeldPixels(Func<MagickImage> create) : ISingleImagePixels, IDisposable
{
    public HeldPixels(uint width, uint height) : this(() => new MagickImage(MagickColors.Green, width, height))
    {
    }

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly TaskCompletionSource _firstRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ManualResetEventSlim _held = new();
    private int _reads;

    /// <summary>Ends once the pixels are first asked for.</summary>
    public Task FirstRead => _firstRead.Task;

    public int Reads => Volatile.Read(ref _reads);

    /// <summary>Lets the waiting read, and those after it, go on.</summary>
    public void LetGo() => _held.Set();

    public MagickImage Read(TabViewModel tab)
    {
        Interlocked.Increment(ref _reads);
        _firstRead.TrySetResult();
        _held.Wait(Timeout);
        return create();
    }

    public void Dispose() => _held.Dispose();
}
