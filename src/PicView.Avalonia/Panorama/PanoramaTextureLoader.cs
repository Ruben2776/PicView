using Avalonia.Media.Imaging;
using PicView.Core.Models;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Panorama;

/// <summary>
/// Builds the sphere's <see cref="PanoramaTexture"/> from the bitmap a tab already has in memory, rather than reading
/// the file again.
/// </summary>
internal static class PanoramaTextureLoader
{
    /// <summary>
    /// Copies the bitmap of <paramref name="model"/> into a <see cref="PanoramaTexture"/> on the thread pool, keeping
    /// the model from being disposed meanwhile.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A cached model is held in the <see cref="PicView.Core.Navigation.SharedImageCache"/> for the length of the
    /// copy. One that is not cached yet is copied only while <paramref name="tab"/> shows it: at startup, the shown
    /// model enters the cache only later (<c>TabLoad.RelistAsync</c> → <c>PutShown</c>). Once it is cached, the cache
    /// can dispose it, so the copy holds it from the first band that finds it cached.
    /// </para>
    /// <para>
    /// The model could still be disposed inside one band's copy, but only if, within those few milliseconds, it is put
    /// in the cache, the user navigates away, it is evicted, and the disposal queue overflows. The copy then fails and
    /// gives null.
    /// </para>
    /// </remarks>
    /// <returns>
    /// The texture, which the caller owns one reference to; or null when the model is no panorama bitmap, the tab no
    /// longer shows it and the cache does not hold it, or the copy failed or was cancelled.
    /// </returns>
    /// <exception cref="OperationCanceledException"><paramref name="token"/> was cancelled before the copy
    /// started.</exception>
    public static Task<PanoramaTexture?> LoadAsync(TabViewModel tab, ImageModel model, CancellationToken token) =>
        LoadAsync(tab, model, token, onBand: null);

    /// <param name="onBand">A test seam, called before each band, ahead of trying to hold the model.</param>
    /// <inheritdoc cref="LoadAsync(TabViewModel, ImageModel, CancellationToken)"/>
    internal static async Task<PanoramaTexture?> LoadAsync(TabViewModel tab, ImageModel model, CancellationToken token,
        Action? onBand)
    {
        if (model.Image is not Bitmap bitmap || model.Panorama is not { } info)
        {
            return null;
        }

        var cache = tab.ParentWindowContext.WindowTabs.SharedCache;
        var lease = cache?.Hold(model);
        try
        {
            if (lease is null && !ReferenceEquals(tab.Model, model))
            {
                return null;
            }

            return await Task.Run(() => PanoramaTexture.FromBitmap(bitmap, info, token, beforeBand: BeforeBand), token)
                .ConfigureAwait(false);
        }
        finally
        {
            lease?.Dispose();
        }

        // Runs on the thread pool, before each copy from the bitmap
        bool BeforeBand()
        {
            onBand?.Invoke();
            if (lease is not null)
            {
                return true;
            }

            lease = cache?.Hold(model);
            if (lease is not null)
            {
                return true;
            }

            return ReferenceEquals(tab.Model, model);
        }
    }
}
