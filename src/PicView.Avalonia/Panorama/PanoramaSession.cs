using PicView.Core.DebugTools;
using PicView.Core.FileHandling;
using PicView.Core.Models;
using PicView.Core.Panorama;

namespace PicView.Avalonia.Panorama;

/// <summary>Whether a tab's sphere is closed, loading its texture, or shown.</summary>
internal enum PanoramaState
{
    Closed,
    Opening,
    Open
}

/// <summary>
/// What a <see cref="PanoramaSession"/> needs from the view that shows its sphere. <see cref="Show"/>,
/// <see cref="Hide"/> and <see cref="StateChanged"/> run on the UI thread.
/// </summary>
internal interface IPanoramaHost
{
    /// <summary>
    /// Builds the sphere's texture from <paramref name="model"/>. The caller owns the returned reference. Returns null
    /// when it cannot be built, or was cancelled during the copy; throws <see cref="OperationCanceledException"/> when
    /// cancelled before it.
    /// </summary>
    Task<PanoramaTexture?> LoadAsync(ImageModel model, CancellationToken token);

    /// <summary>
    /// Whether the sphere of <paramref name="model"/> may be shown now: the tab still shows it, the tab is active, its
    /// view is the image viewer, and it shows no pair and does not compare.
    /// </summary>
    bool CanShow(ImageModel model);

    /// <summary>Shows <paramref name="texture"/> as the sphere, taking a reference of its own. Never releases it.</summary>
    void Show(PanoramaTexture texture);

    /// <summary>Hides the sphere and drops the host's reference to its texture.</summary>
    void Hide();

    /// <summary>Called on every change of <see cref="PanoramaSession.State"/>.</summary>
    void StateChanged(PanoramaState state);
}

/// <summary>What a tab shows, as a <see cref="PanoramaSession"/> reads it.</summary>
/// <param name="Model">The image the tab shows.</param>
/// <param name="CanShow">The same test as <see cref="IPanoramaHost.CanShow"/>, for <paramref name="Model"/>.</param>
/// <param name="AutoOpen">Whether GPano panoramas open by themselves.</param>
internal readonly record struct PanoramaContext(ImageModel Model, bool CanShow, bool AutoOpen);

/// <summary>
/// Opens and closes one viewer's sphere so it follows the shown image: it closes before anything else when the image,
/// tab or view changes, opens a GPano panorama by itself unless the user closed its sphere, and never shows a texture
/// whose open was overtaken. UI thread only.
/// <para>
/// Each open has its own token; a load that comes back after a newer open or a close only releases its texture. The
/// session owns the reference a load returns and releases it exactly once: right after showing it, or instead of
/// showing it.
/// </para>
/// </summary>
internal sealed class PanoramaSession(IPanoramaHost host) : IDisposable
{
    // The open in progress, null while Closed or Open
    private CancellationTokenSource? _cts;

    // The path whose sphere the user closed, which is not opened by itself again until another image is shown
    private string? _declinedPath;

    private bool _isDisposed;

    public PanoramaState State { get; private set; }

    /// <summary>The image whose sphere is opening or open, or null while closed.</summary>
    public ImageModel? Model { get; private set; }

    /// <summary>Opens the sphere of the shown image while it is closed, else closes it as the user's choice.</summary>
    public Task ToggleAsync(PanoramaContext context)
    {
        if (State is not PanoramaState.Closed)
        {
            CloseByUser();
            return Task.CompletedTask;
        }

        if (_isDisposed || !context.CanShow)
        {
            return Task.CompletedTask;
        }

        // Asking for the sphere takes back an earlier refusal of it
        _declinedPath = null;
        return OpenAsync(context.Model);
    }

    /// <summary>
    /// Follows a change of the image, the tab or the view: closes a sphere that may no longer be shown or belongs to
    /// another image, then opens a GPano panorama by itself.
    /// </summary>
    public Task ShownAsync(PanoramaContext context)
    {
        if (_isDisposed)
        {
            return Task.CompletedTask;
        }

        if (!context.CanShow || !ReferenceEquals(context.Model, Model))
        {
            Close();
        }

        var path = context.Model.FileInfo?.FullName;
        if (_declinedPath is not null && !string.Equals(path, _declinedPath, FilePaths.Comparison))
        {
            _declinedPath = null;
        }

        if (State is not PanoramaState.Closed || !context.CanShow || !context.AutoOpen ||
            !PanoramaAutoOpen.ShouldOpen(context.Model.Panorama, true) || _declinedPath is not null)
        {
            return Task.CompletedTask;
        }

        return OpenAsync(context.Model);
    }

    /// <summary>
    /// Closes the sphere, or stops it from opening, as the user's choice: the image's sphere does not open by itself
    /// again while it is shown.
    /// </summary>
    public void CloseByUser()
    {
        if (State is PanoramaState.Closed)
        {
            return;
        }

        _declinedPath = Model?.FileInfo?.FullName;
        Close();
    }

    /// <summary>Closes the sphere, or stops it from opening, without refusing it, as a tab switch does.</summary>
    public void Close()
    {
        if (State is PanoramaState.Closed)
        {
            return;
        }

        var wasOpen = State is PanoramaState.Open;

        // Its open disposes it once the load comes back
        var opening = _cts;
        _cts = null;
        opening?.Cancel();
        Model = null;
        if (wasOpen)
        {
            host.Hide();
        }

        SetState(PanoramaState.Closed);
    }

    private async Task OpenAsync(ImageModel model)
    {
        var mine = new CancellationTokenSource();
        _cts = mine;
        Model = model;
        PanoramaTexture? texture = null;
        try
        {
            SetState(PanoramaState.Opening);
            texture = await host.LoadAsync(model, mine.Token).ConfigureAwait(true);
            if (!ReferenceEquals(_cts, mine))
            {
                return;
            }

            if (texture is null || mine.IsCancellationRequested || !host.CanShow(model))
            {
                EndOpen(mine);
                return;
            }

            host.Show(texture);
            texture.Release();
            texture = null;
            _cts = null;
            SetState(PanoramaState.Open);
        }
        catch (OperationCanceledException)
        {
            EndOpen(mine);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(PanoramaSession), nameof(OpenAsync), e);
            EndOpen(mine);
        }
        finally
        {
            // Not shown: the reference the load gave is released instead
            texture?.Release();
            if (ReferenceEquals(_cts, mine))
            {
                _cts = null;
            }

            mine.Dispose();
        }
    }

    // An open that did not show its sphere closes, unless a newer open or a close already took over
    private void EndOpen(CancellationTokenSource mine)
    {
        if (!ReferenceEquals(_cts, mine))
        {
            return;
        }

        _cts = null;
        Model = null;
        SetState(PanoramaState.Closed);
    }

    private void SetState(PanoramaState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        host.StateChanged(state);
    }

    /// <summary>Cancels an open in progress and closes the sphere, reporting it closed.</summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        Close();
    }
}
