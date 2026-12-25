using System.Text;
using Microsoft.Win32.SafeHandles;
using PicView.Core.DebugTools;

namespace PicView.Core.FileHandling;

/// <summary>
/// Writes a file as a whole: a crash, a power loss or a killed process leaves the old file or the new one, never a
/// cut-off one.
/// </summary>
/// <remarks>
/// The contents go into a temporary file in the same folder, which then takes over the file's name in one step. That
/// needs a folder where files can be made; a write in any other folder fails and leaves the file as it was.
/// <para>
/// The step is <see cref="File.Move(string,string,bool)" /> and not <see cref="File.Replace(string,string,string)" />,
/// which on Windows moves the old file aside first, so a crash in between leaves no file under the name.
/// </para>
/// <para>
/// The temporary file has the same name every time, so the next write clears one that a crash left. Two writes of the
/// same file must therefore not run at once.
/// </para>
/// </remarks>
public static class AtomicFile
{
    /// <summary>How long a write waits for a file that is open elsewhere, such as in a virus scanner.</summary>
    private const int BusyTimeoutMs = 1000;

    private const int BusyRetryDelayMs = 25;

    private const int BufferSize = 4096;

    /// <summary>
    /// Replaces the file at <paramref name="path" />, or makes it, with <paramref name="contents" /> as UTF-8. A
    /// symbolic link stays, and the file it points to is replaced. Throws when it fails, with the old file whole.
    /// </summary>
    public static Task WriteAllTextAsync(string path, string contents) =>
        WriteAsync(path, stream => stream.WriteAsync(Encoding.UTF8.GetBytes(contents)).AsTask());

    /// <inheritdoc cref="WriteAllTextAsync" />
    /// <param name="write">Writes the contents.</param>
    internal static async Task WriteAsync(string path, Func<Stream, Task> write)
    {
        var target = new FileInfo(path).LinkTarget is null
            ? path
            : File.ResolveLinkTarget(path, returnFinalTarget: true)!.FullName;
        var old = new FileInfo(target);

        // Outside Windows a move replaces a read-only file. A folder would be taken for a file that is open elsewhere
        if (old is { Exists: true, IsReadOnly: true } || Directory.Exists(target))
        {
            throw new UnauthorizedAccessException($"{target} is read-only or a folder");
        }

        var temp = TempPathFor(target);
        DeleteLeftover(target);
        try
        {
            var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize,
                useAsync: true);
            await using (stream.ConfigureAwait(false))
            {
                if (old.Exists)
                {
                    KeepAttributes(old, stream.SafeFileHandle);
                }

                await write(stream).ConfigureAwait(false);

                // The new name can reach the disk before the contents, so a power loss could leave an empty file.
                // Off the caller's thread, since a slow disk can take a while
                await Task.Run(() => stream.Flush(flushToDisk: true)).ConfigureAwait(false);
            }

            await MoveWhenFreeAsync(temp, target).ConfigureAwait(false);
        }
        catch
        {
            DeleteLeftover(target);
            throw;
        }
    }

    /// <summary>The temporary file a write of <paramref name="path" /> uses.</summary>
    internal static string TempPathFor(string path) => path + ".tmp";

    /// <summary>
    /// Deletes the temporary file that a crash during a write of <paramref name="path" /> left. Never throws.
    /// </summary>
    internal static void DeleteLeftover(string path)
    {
        try
        {
            File.Delete(TempPathFor(path));
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(AtomicFile), nameof(DeleteLeftover), ex);
        }
    }

    /// <summary>
    /// Gives the temporary file what the old file would lose by being replaced: being hidden, or who may read it.
    /// </summary>
    private static void KeepAttributes(FileInfo old, SafeFileHandle temp)
    {
        if (OperatingSystem.IsWindows())
        {
            var hidden = old.Attributes & (FileAttributes.Hidden | FileAttributes.System);
            if (hidden is not FileAttributes.None)
            {
                File.SetAttributes(temp, hidden);
            }

            return;
        }

        // A file system without modes, as on a USB stick, may refuse to set even the one it reports
        var mode = old.UnixFileMode;
        if (File.GetUnixFileMode(temp) != mode)
        {
            File.SetUnixFileMode(temp, mode);
        }
    }

    /// <summary>
    /// Moves <paramref name="temp" /> over <paramref name="target" />, trying again for up to
    /// <see cref="BusyTimeoutMs" /> while either is open elsewhere.
    /// </summary>
    private static async Task MoveWhenFreeAsync(string temp, string target)
    {
        var startTime = Environment.TickCount64;
        while (true)
        {
            try
            {
                File.Move(temp, target, overwrite: true);
                return;
            }
            catch (Exception ex) when (IsBusy(ex) && Environment.TickCount64 - startTime < BusyTimeoutMs)
            {
                await Task.Delay(BusyRetryDelayMs).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="ex" /> can mean that a file is open elsewhere. Windows denies access when it is the
    /// file to replace.
    /// </summary>
    private static bool IsBusy(Exception ex) => ex switch
    {
        FileNotFoundException or DirectoryNotFoundException => false,
        IOException or UnauthorizedAccessException => true,
        _ => false
    };
}
