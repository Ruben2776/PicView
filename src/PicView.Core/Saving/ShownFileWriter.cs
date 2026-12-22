using System.Runtime.CompilerServices;
using ImageMagick;
using PicView.Core.BatchResize;
using PicView.Core.DebugTools;
using PicView.Core.Exif;
using PicView.Core.FileHandling;
using PicView.Core.ImageDecoding;
using PicView.Core.ImageTransformations;
using PicView.Core.IPlatform;
using PicView.Core.Navigation;
using PicView.Core.Svg;
using PicView.Core.ViewModels;
using Orientation = PicView.Core.ImageTransformations.Orientation;

namespace PicView.Core.Saving;

/// <summary>
/// Writes the image a tab shows: reads its source, applies the tab's turn and flip and the job's edits, and encodes
/// the result where the job says. Every writer of the shown image goes through it.
/// </summary>
public sealed class ShownFileWriter
{
    private readonly Func<TabViewModel, EffectsViewModel?> _getEffects;

    /// <param name="getEffects">The effects view model for the tab, if its Effects tool has been opened.</param>
    public ShownFileWriter(Func<TabViewModel, EffectsViewModel?> getEffects) => _getEffects = getEffects;

    /// <summary>For callers whose effects view model is not specific to a tab.</summary>
    public ShownFileWriter(Func<EffectsViewModel?> getEffects) : this(_ => getEffects())
    {
    }
    // One write at a time per tab, across writers: a second write must read the turn after the first one's reshow has
    // reset it, or a turned file is turned twice
    private static readonly ConditionalWeakTable<TabViewModel, SemaphoreSlim> WriteGates = new();

    /// <summary>
    /// Reads a Single Image's pixels, which only the UI layer can. Without it a tab with no file has nothing to write.
    /// </summary>
    public ISingleImagePixels? SingleImagePixels { get; set; }

    /// <summary>
    /// Runs an action on the UI thread, such as resetting the effects after they were written over the file. Null runs
    /// it inline.
    /// </summary>
    public Func<Action, Task>? UiThread { get; set; }

    /// <summary>
    /// Whether a Save Source write of the tab would write an Effects Render rather than its file as it is.
    /// </summary>
    public bool WouldWriteEffects(TabViewModel tab)
    {
        if (tab.FileInfo.CurrentValue is not { } file || tab.ImageType.CurrentValue is ImageType.Svg)
        {
            return false;
        }

        using var render = _getEffects(tab)?.CloneRender(file);
        return render is not null;
    }

    /// <summary>
    /// Writes the tab's shown image as <paramref name="job"/> says, off the UI thread, with the tab Busy meanwhile.
    /// </summary>
    public async ValueTask<WriteResult> WriteAsync(TabViewModel tab, ShownFileWrite job)
    {
        using var busy = tab.ClaimBusy();
        var gate = WriteGates.GetValue(tab, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var file = tab.FileInfo.CurrentValue;
            var isSvg = tab.ImageType.CurrentValue is ImageType.Svg;
            var svgPath = isSvg ? tab.SvgPath : null;
            var orientation = tab.Orientation.Current.CurrentValue;
            if (job.Destination is WriteDestination.Copy copy && file is not null &&
                string.Equals(Path.GetFullPath(copy.Path), file.FullName, StringComparison.OrdinalIgnoreCase))
            {
                // A copy onto the shown file is a write over itself, so the tab shows it again
                job = job with { Destination = new WriteDestination.OverItself() };
            }

            return await Task.Run(() => WriteCoreAsync(tab, job, file, isSvg, svgPath, orientation)).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(ShownFileWriter), nameof(WriteAsync), e);
            return new WriteResult(WriteOutcome.Failed, null, false, false);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<WriteResult> WriteCoreAsync(TabViewModel tab, ShownFileWrite job, FileInfo? file, bool isSvg,
        string? svgPath, Orientation orientation)
    {
        var overItself = job.Destination is WriteDestination.OverItself;
        var destination = job.Destination switch
        {
            WriteDestination.Copy copy => copy.Path,
            WriteDestination.OverItself => file?.FullName,
            WriteDestination.Replace replace when file is not null => Path.GetFullPath(replace.NewPath),
            WriteDestination.Replace => null,
            _ => throw new NotSupportedException($"{job.Destination.GetType().Name} is not written yet")
        };
        if (destination is null)
        {
            // Over itself or replacing with no file; the caller saves it as a new file instead
            return new WriteResult(WriteOutcome.NothingToWrite, null, false, false);
        }

        if (job.Destination is WriteDestination.Replace && FileHelper.IsNameTaken(file!.FullName, destination))
        {
            return new WriteResult(WriteOutcome.NameTaken, null, false, false);
        }

        // An SVG written to a file with an SVG extension stays one; in any other format it is written as pixels
        var staysSvg = isSvg && SvgFileReader.HasSvgExtension(destination);
        if (staysSvg && NeedsPixels(job.Edits))
        {
            return new WriteResult(WriteOutcome.SvgNotRasterized, null, false, false);
        }

        WriteResult result;
        if (overItself && IsUnchanged(tab, job, file!, isSvg, staysSvg, orientation))
        {
            // Encoding the file again would only lose quality and add a Recycle Bin copy; the follow-up forgets the
            // cached image and thumbnail
            result = new WriteResult(WriteOutcome.Written, destination, false, false);
        }
        else if (overItself && job.Edits.LosslessOptimize)
        {
            // Optimizes the file's own bytes; encoding it again would not be lossless
            if (!new ImageOptimizer().IsSupported(destination))
            {
                return new WriteResult(WriteOutcome.NothingToWrite, null, false, false);
            }

            await BackUpToRecycleBinAsync(tab.Services?.Platform, destination).ConfigureAwait(false);
            OptimizeOver(destination);
            result = new WriteResult(WriteOutcome.Written, destination, false, false);
        }
        else if (staysSvg)
        {
            result = await WriteSvgAsync(tab, job.Edits, svgPath, destination, overItself, orientation)
                .ConfigureAwait(false);
            if (result.Outcome is not WriteOutcome.Written)
            {
                return result;
            }
        }
        else
        {
            using var image = Read(tab, job.Source, file, isSvg, out var effectsApplied);
            if (image is null)
            {
                return new WriteResult(WriteOutcome.NothingToWrite, null, false, false);
            }

            var turned = ApplyEdits(image, job.Edits, orientation);
            if (File.Exists(destination))
            {
                await BackUpToRecycleBinAsync(tab.Services?.Platform, destination).ConfigureAwait(false);
            }

            await WriteThroughTempAsync(destination, temp => EncodeAsync(image, temp, job.Edits))
                .ConfigureAwait(false);

            result = new WriteResult(WriteOutcome.Written, destination, turned && orientation != Orientation.Upright,
                effectsApplied);
        }

        if (overItself)
        {
            await FollowUpOverItselfAsync(tab, job.Edits, result, destination).ConfigureAwait(false);
        }
        else if (job.Destination is WriteDestination.Replace)
        {
            await FollowUpReplaceAsync(tab, result, file!.FullName, destination).ConfigureAwait(false);
        }

        return result;
    }

    // Whether the edits ask for something only pixels take, which would cost an SVG its vectors. Quality and compression
    // are left out: an SVG is written without them, as they change how pixels are encoded and nothing in the image
    private static bool NeedsPixels(WriteEdits edits) =>
        edits.Cut is not null || edits.StripMetadata || edits.LosslessOptimize;

    // Writes the turn, flip and size into the SVG at svgPath and the result to destination, as text: ImageMagick reads an
    // SVG as pixels
    private static async Task<WriteResult> WriteSvgAsync(TabViewModel tab, WriteEdits edits, string? svgPath,
        string destination, bool overItself, Orientation orientation)
    {
        if (svgPath is null)
        {
            return new WriteResult(WriteOutcome.NothingToWrite, null, false, false);
        }

        var file = await File.ReadAllBytesAsync(svgPath).ConfigureAwait(false);
        var gzip = Path.GetExtension(destination).Equals(".svgz", StringComparison.OrdinalIgnoreCase);
        if (!SvgRewriter.TryRewrite(file, orientation, edits.Width, edits.Height, edits.IgnoreAspectRatio, gzip,
                out var written))
        {
            return new WriteResult(WriteOutcome.SvgHasNoSize, null, false, false);
        }

        // Asked for the size it has: there is nothing to write over itself
        if (!overItself || !ReferenceEquals(written, file))
        {
            if (File.Exists(destination))
            {
                await BackUpToRecycleBinAsync(tab.Services?.Platform, destination).ConfigureAwait(false);
            }

            await WriteThroughTempAsync(destination, temp => File.WriteAllBytesAsync(temp, written))
                .ConfigureAwait(false);
        }

        return new WriteResult(WriteOutcome.Written, destination, orientation != Orientation.Upright, false);
    }

    // Whether a write over the file itself would write the file as it is: no turn or flip, no edits and no Effects
    // Render. The format is the file's own, as the path is. Of the edits, an SVG that stays one takes only the size
    private bool IsUnchanged(TabViewModel tab, ShownFileWrite job, FileInfo file, bool isSvg, bool staysSvg,
        Orientation orientation)
    {
        var isEdited = staysSvg ? job.Edits.Width > 0 || job.Edits.Height > 0 : job.Edits != default;
        if (isEdited || orientation != Orientation.Upright)
        {
            return false;
        }

        if (job.Source is not WriteSource.SaveSource || isSvg)
        {
            return true;
        }

        using var render = _getEffects(tab)?.CloneRender(file);
        return render is null;
    }

    // Moves the tab's histories to the new file and shows it, then removes the original, unless the new file is the
    // original apart from letter case: it is the file itself
    private async ValueTask FollowUpReplaceAsync(TabViewModel tab, WriteResult result, string original,
        string newPath)
    {
        var sameFile = string.Equals(original, newPath, StringComparison.OrdinalIgnoreCase);
        try
        {
            if (!string.Equals(original, newPath, StringComparison.Ordinal))
            {
                FileRenames.Follow(tab.ParentWindowContext?.Core, original, newPath);
            }

            await tab.ShowReplacementAsync(newPath, result.TurnApplied).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // The file is written; only showing it failed
            DebugHelper.LogDebug(nameof(ShownFileWriter), nameof(FollowUpReplaceAsync), e);
        }

        if (!sameFile)
        {
            await RemoveOriginalAsync(tab.Services?.Platform, original).ConfigureAwait(false);
        }

        await ResetEffectsAsync(tab, result).ConfigureAwait(false);
    }

    // Sends the original to the Recycle Bin when its drive has one and the user keeps Recycle On Save on, and deletes it
    // otherwise. When the recycle fails it is kept: the user may have refused the shell's "delete permanently?" for a
    // file too large for the bin. A failure is logged: the new file is written and shown
    private static async ValueTask RemoveOriginalAsync(IPlatformSpecificService? platform, string original)
    {
        try
        {
            if (Settings.UIProperties.RecycleOnSave && platform is not null && platform.CanMoveToRecycleBin(original))
            {
                if (!await platform.DeleteFile(original, recycle: true).ConfigureAwait(false))
                {
                    DebugHelper.LogDebug(nameof(ShownFileWriter), nameof(RemoveOriginalAsync),
                        $"{original} was not recycled and is kept");
                }

                return;
            }

            File.Delete(original);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(ShownFileWriter), nameof(RemoveOriginalAsync), e);
        }
    }

    // Shows the rewritten file again unless it holds the pixels the tab shows already, then resets the effects written
    private async ValueTask FollowUpOverItselfAsync(TabViewModel tab, WriteEdits edits, WriteResult result,
        string path)
    {
        try
        {
            // Stripped metadata is shown again too, so what the tab says about the file is the file's
            if (result.TurnApplied || result.EffectsApplied || edits.Cut is not null || edits.Width > 0 ||
                edits.Height > 0 || edits.LosslessOptimize || edits.Quality is not null || edits.StripMetadata ||
                edits.Compression is not CompressionMode.None)
            {
                await tab.ShowRewrittenAsync(result.TurnApplied).ConfigureAwait(false);
            }
            else
            {
                tab.ForgetRewritten(path);
            }

            await ResetEffectsAsync(tab, result).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            // The file is written; only showing it again failed
            DebugHelper.LogDebug(nameof(ShownFileWriter), nameof(FollowUpOverItselfAsync), e);
        }
    }

    // Resets the effects that were written into the file
    private async ValueTask ResetEffectsAsync(TabViewModel tab, WriteResult result)
    {
        if (!result.EffectsApplied || _getEffects(tab) is not { } effects)
        {
            return;
        }

        try
        {
            // The effects window binds to these values, so they change on the UI thread; discarding them does not
            // render the file again
            if (UiThread is { } uiThread)
            {
                await uiThread(effects.DiscardEffects).ConfigureAwait(false);
            }
            else
            {
                effects.DiscardEffects();
            }
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(ShownFileWriter), nameof(ResetEffectsAsync), e);
        }
    }

    // TODO: a future Undo/Redo (Ctrl+Z, Ctrl+Y) should restore the overwritten file from this recycled copy.
    // Sends a copy of the file at path to the Recycle Bin before it is written over. The copy is made in the temp
    // folder, so it is the temp folder's drive that needs a bin, and it is recycled quietly: a plain Save asks nothing.
    // A failure is logged, the copy is left for TempFileManager.Cleanup and the write goes on. With Recycle On Save off
    // no copy is made
    private static async ValueTask BackUpToRecycleBinAsync(IPlatformSpecificService? platform, string path)
    {
        if (platform is null || !Settings.UIProperties.RecycleOnSave)
        {
            return;
        }

        try
        {
            var copy = TempFileManager.GetNewTempFilePath(Path.GetFileName(path));
            if (!platform.CanMoveToRecycleBin(copy))
            {
                DebugHelper.LogDebug(nameof(ShownFileWriter), nameof(BackUpToRecycleBinAsync),
                    $"The temp folder's drive has no Recycle Bin; {path} is written over with no backup");
                DeleteTemp(copy);
                return;
            }

            File.Copy(path, copy);
            if (!await platform.RecycleQuietlyAsync(copy).ConfigureAwait(false))
            {
                DebugHelper.LogDebug(nameof(ShownFileWriter), nameof(BackUpToRecycleBinAsync),
                    $"{copy} was not recycled");
            }
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(ShownFileWriter), nameof(BackUpToRecycleBinAsync), e);
        }
    }

    // The Effects Render of the file (Save Source only, and not for SVG), else the file as the viewer shows it, else
    // the Single Image pixels
    private MagickImage? Read(TabViewModel tab, WriteSource source, FileInfo? file, bool isSvg,
        out bool effectsApplied)
    {
        effectsApplied = false;
        if (file is null)
        {
            return SingleImagePixels?.Read(tab);
        }

        if (source is WriteSource.SaveSource && !isSvg && _getEffects(tab)?.CloneRender(file) is { } render)
        {
            effectsApplied = true;
            return render;
        }

        var image = new MagickImage(file);
        try
        {
            // The viewer shows the file with its EXIF orientation applied
            image.AutoOrient();
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    // Cut, or turn then mirror as the view does; then resize and quality. Whether the turn and flip were applied
    private static bool ApplyEdits(MagickImage image, WriteEdits edits, Orientation orientation)
    {
        var turned = false;
        if (edits.Cut is { } cut)
        {
            CropRender.CutAndOrient(image, cut, orientation);
            turned = true;
        }
        else if (!edits.LosslessOptimize)
        {
            if (orientation.Degrees != 0)
            {
                image.Rotate(orientation.Degrees);
            }

            if (orientation.IsFlipped)
            {
                image.Flop();
            }

            turned = true;
        }

        if (edits.Width > 0 || edits.Height > 0)
        {
            image.Resize(new MagickGeometry(edits.Width, edits.Height)
            {
                // A side of 0 always gets its size from the aspect ratio
                IgnoreAspectRatio = edits is { IgnoreAspectRatio: true, Width: > 0, Height: > 0 }
            });
        }

        if (edits.Quality is { } quality)
        {
            image.Quality = quality;
        }

        if (edits.StripMetadata)
        {
            ExifWriter.StripMetadata(image);
        }

        return turned;
    }

    // Has a temp file written, then copies it to path. A failed write leaves path as it was, or absent, rather than a
    // partial file in a watched folder; and the folder watcher sees only the file change: a temp file in path's folder
    // would join the tab's file list
    private static async Task WriteThroughTempAsync(string path, Func<string, Task> write)
    {
        var temp = TempFileManager.GetNewTempFilePath(Path.GetFileName(path));
        try
        {
            await write(temp).ConfigureAwait(false);
            // Not atomic: the Recycle Bin copy is the net for a failure part-way
            File.Copy(temp, path, overwrite: true);
        }
        finally
        {
            DeleteTemp(temp);
        }
    }

    // Optimizes the file at path losslessly through a temp copy, as WriteThroughTempAsync writes
    private static void OptimizeOver(string path)
    {
        var temp = TempFileManager.GetNewTempFilePath(Path.GetFileName(path));
        try
        {
            File.Copy(path, temp);
            var optimizer = new ImageOptimizer { OptimalCompression = true };
            if (!optimizer.IsSupported(temp))
            {
                return;
            }

            optimizer.LosslessCompress(temp);
            // Not atomic: the Recycle Bin copy is the net for a failure part-way
            File.Copy(temp, path, overwrite: true);
        }
        finally
        {
            DeleteTemp(temp);
        }
    }

    // Deletes a temp file with the folder GetNewTempFilePath made for it
    private static void DeleteTemp(string temp)
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(temp)!, recursive: true);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(ShownFileWriter), nameof(DeleteTemp), e);
        }
    }

    // Encodes the image to path, in the format of its extension, then compresses it as the edits ask
    private static async Task EncodeAsync(MagickImage image, string path, WriteEdits edits)
    {
        image.Format = SaveImageFileHelper.FormatFor(Path.GetExtension(path), image.Format);
        await image.WriteAsync(path).ConfigureAwait(false);

        var compression = edits.LosslessOptimize ? CompressionMode.Lossless : edits.Compression;
        BatchResizer.Compress(path, compression);
    }
}
