using System.IO.Compression;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using PicView.Avalonia.ImageTransformations;
using PicView.Avalonia.Svg;
using PicView.Core.DebugTools;
using PicView.Core.ImageTransformations;
using PicView.Core.IPlatform;
using PicView.Core.Svg;
using PicView.Core.ViewModels;

namespace PicView.Avalonia.Clipboard;

public class ClipboardCopyService(
    IClipboard? clipboard,
    IStorageProvider? storageProvider = null,
    IPlatformSpecificService? platformService = null,
    Action? onCopied = null) : ICopyClipboard
{
    public async Task<bool> CopyTextAsync(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || clipboard is null)
        {
            return false;
        }

#pragma warning disable MA0004
        // The clipboard and onCopied must be used on the UI thread, so a call from elsewhere, like after a file is
        // read, is moved there
        if (!Dispatcher.UIThread.CheckAccess())
        {
            return await Dispatcher.UIThread.InvokeAsync(() => CopyTextAsync(text));
        }

        try
        {
            // Continuations stay on the UI thread
            await clipboard.ClearAsync();
            await clipboard.SetTextAsync(text);
#pragma warning restore MA0004
            onCopied?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(ClipboardCopyService), nameof(CopyTextAsync), ex);
            return false;
        }
    }

    public async Task<bool> CopyImageAsync(object? image)
    {
        if (image is not Bitmap bitmap || clipboard is null)
        {
            return false;
        }

#pragma warning disable MA0004
        // The clipboard and onCopied must be used on the UI thread, so a call from elsewhere, like after a decode, is
        // moved there
        if (!Dispatcher.UIThread.CheckAccess())
        {
            return await Dispatcher.UIThread.InvokeAsync(() => CopyImageAsync(bitmap));
        }

        try
        {
            // Continuations stay on the UI thread
            await clipboard.ClearAsync();
            await clipboard.SetBitmapAsync(bitmap);
#pragma warning restore MA0004
            onCopied?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(ClipboardCopyService), nameof(CopyImageAsync), ex);
            return false;
        }
    }

    /// <summary>
    /// Keeps what PicView copied last on the clipboard after PicView has exited. Until then it is only read from
    /// PicView when it is pasted, so call this before the copied image is disposed. Does nothing when something else
    /// was copied since. Must be called on the UI thread.
    /// </summary>
    /// <returns>Completes once the copied image may be disposed, with the rest of the work: a large image takes seconds
    /// to encode, which happens off the UI thread. PicView must not exit before that has completed too.</returns>
    public async Task<Task> KeepCopiedDataAsync()
    {
        if (clipboard is null)
        {
            return Task.CompletedTask;
        }

        try
        {
#pragma warning disable MA0004
            // Continuations stay on the UI thread, which the clipboard must be used on
            if (await clipboard.TryGetInProcessDataAsync() is not { } copied)
            {
                return Task.CompletedTask;
            }

            if (platformService?.ImageClipboard is { } imageClipboard && await copied.TryGetBitmapAsync() is { } bitmap)
            {
                return KeepImageAsync(imageClipboard, copied, CopyOf(bitmap));
            }

            // Only does something on Windows, where it would also encode an image, twice and on the UI thread
            await clipboard.FlushAsync();
#pragma warning restore MA0004
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(ClipboardCopyService), nameof(KeepCopiedDataAsync), ex);
        }

        return Task.CompletedTask;
    }

    private async Task KeepImageAsync(IImageClipboard imageClipboard, IAsyncDataTransfer copied, WriteableBitmap image)
    {
        try
        {
            using (image)
            {
                using var png = new MemoryStream();
#pragma warning disable MA0004
                // Continuations stay on the UI thread, which the clipboard must be used on
                await Task.Run(() => image.Save(png, new PngBitmapEncoderOptions { CompressionLevel = CompressionLevel.Fastest }));

                // Something else may have been copied meanwhile, which must stay
                if (!ReferenceEquals(await clipboard!.TryGetInProcessDataAsync(), copied))
                {
                    return;
                }

                await Task.Run(() =>
                {
                    using var pixels = image.Lock();
                    imageClipboard.SetImage(pixels.Address, pixels.Size.Width, pixels.Size.Height,
                        png.GetBuffer().AsSpan(0, (int)png.Length));
                });
#pragma warning restore MA0004
            }
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(ClipboardCopyService), nameof(KeepImageAsync), ex);
        }
    }

    private static WriteableBitmap CopyOf(Bitmap bitmap)
    {
        var copy = new WriteableBitmap(bitmap.PixelSize, bitmap.Dpi, PixelFormat.Bgra8888, bitmap.AlphaFormat);
        using var pixels = copy.Lock();
        bitmap.CopyPixels(pixels);
        return copy;
    }

    public Task<bool> CopyImageAsync(TabViewModel tab)
    {
        if (tab.Image.CurrentValue is not Bitmap bitmap)
        {
            return tab.Model.Image is SvgDrawing ? CopyShownSvgAsync(tab) : Task.FromResult(false);
        }

        return CopyBitmapAsync(tab, bitmap);
    }

    private async Task<bool> CopyShownSvgAsync(TabViewModel tab)
    {
        if (clipboard is null)
        {
            return false;
        }

        Bitmap? render = null;
        var isHeld = false;
        try
        {
            // ImageMagick is slow, so it renders off the UI thread
            render = await Task.Run(() => SvgFallback.RenderShown(tab)).ConfigureAwait(false);
            if (render is null)
            {
                return false;
            }

            // The Orientation, the drawing of the turned copy and the clipboard belong to the UI thread
            var shown = render;
            var (copied, held) = await Dispatcher.UIThread.InvokeAsync(() => CopyRenderAsync(tab, shown))
                .ConfigureAwait(false);
            isHeld = held;
            return copied;
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(ClipboardCopyService), nameof(CopyShownSvgAsync), ex);
            return false;
        }
        finally
        {
            // An upright render that was copied is the clipboard's, since pasting in PicView can show that same bitmap
            // in a tab. Every other render is only the source of the turned copy, or was not copied at all
            if (!isHeld)
            {
                render?.Dispose();
            }
        }
    }

    /// <summary>
    /// Copies <paramref name="render"/> as the Tab shows it, on the UI thread. <c>Held</c> is true when the render
    /// itself went to the clipboard, so the caller must not dispose it.
    /// </summary>
    private async Task<(bool Copied, bool Held)> CopyRenderAsync(TabViewModel tab, Bitmap render)
    {
        var orientation = tab.Orientation.Current.CurrentValue;
#pragma warning disable MA0004
        // Runs on the UI thread, and its continuations stay there: the turned copy belongs to it
        if (orientation == Orientation.Upright)
        {
            var copied = await CopyImageAsync(render);
            return (copied, copied);
        }

        var turned = OrientedBitmap.Render(render, orientation);
        if (await CopyImageAsync(turned))
        {
            // The clipboard may hold the turned copy, so only the render is disposed
            return (true, false);
        }
#pragma warning restore MA0004

        turned.Dispose();
        return (false, false);
    }

    private Task<bool> CopyBitmapAsync(TabViewModel tab, Bitmap bitmap)
    {
        var orientation = tab.Orientation.Current.CurrentValue;
        // A turned copy is never disposed here, since pasting in PicView can show that same bitmap in a tab
        return CopyImageAsync(orientation == Orientation.Upright ? bitmap : OrientedBitmap.Render(bitmap, orientation));
    }

    public async Task<bool> CopyFileAsync(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || clipboard is null || storageProvider is null)
        {
            return false;
        }

        try
        {
            var storageFile = await storageProvider.TryGetFileFromPathAsync(Path.GetFullPath(filePath)).ConfigureAwait(false);
            if (storageFile is null)
            {
                return false;
            }

            await clipboard.SetFileAsync(storageFile).ConfigureAwait(false);
            onCopied?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(ClipboardCopyService), nameof(CopyFileAsync), ex);
            return false;
        }
    }

    public async Task<bool> CutFileAsync(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || platformService is null)
        {
            return false;
        }

        try
        {
            var result = await platformService.CutFile(filePath).ConfigureAwait(false);
            if (result)
            {
                onCopied?.Invoke();
            }
            return result;
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(ClipboardCopyService), nameof(CutFileAsync), ex);
            return false;
        }
    }

    public async Task<bool> CopyBase64Async(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || clipboard is null)
        {
            return false;
        }

        try
        {
            var bytes = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
            var base64 = Convert.ToBase64String(bytes);

            // The read may have finished on a thread pool thread; CopyTextAsync moves to the UI thread
            return await CopyTextAsync(base64).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(ClipboardCopyService), nameof(CopyBase64Async), ex);
        }
        return false;
    }

    /// <inheritdoc cref="TabViewModel.SvgPath"/>
    internal static string? SvgPathOf(TabViewModel? tab) => tab?.SvgPath;

    public async Task<bool> CopyAxamlAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || clipboard is null || !SvgFileReader.HasSvgExtension(path) || !File.Exists(path))
        {
            return false;
        }

        try
        {
            var svgText = await SvgFileReader.ReadAsync(path).ConfigureAwait(false);
            var axaml = SvgToXamlConverter.Convert(svgText, out _);
            // An unsupported SVG gives no text, which CopyTextAsync turns down without touching the clipboard. The
            // read may have finished on a thread pool thread; CopyTextAsync moves to the UI thread.
            return await CopyTextAsync(axaml).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(ClipboardCopyService), nameof(CopyAxamlAsync), ex);
            return false;
        }
    }

    public async Task<bool> CopySvgAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || clipboard is null || !SvgFileReader.HasSvgExtension(path) || !File.Exists(path))
        {
            return false;
        }

        try
        {
            // The file's own text, unparsed: an .svgz is decompressed, nothing else changes. The read may have
            // finished on a thread pool thread; CopyTextAsync moves to the UI thread.
            var svgText = await SvgFileReader.ReadAsync(path).ConfigureAwait(false);
            return await CopyTextAsync(svgText).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(ClipboardCopyService), nameof(CopySvgAsync), ex);
            return false;
        }
    }
}
