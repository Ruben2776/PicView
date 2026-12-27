using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PicView.Core.Linux.DragAndDrop;

/// <summary>
/// A file that is only in memory, which is how a program hands pixels to a Wayland desktop.
/// </summary>
public static partial class MemoryFile
{
    private const uint CloseOnExec = 1; // MFD_CLOEXEC

    /// <summary>
    /// Makes a file with <paramref name="content"/> in it. It goes when the last program that has it open closes it.
    /// </summary>
    /// <param name="name">What it is called where the system lists open files.</param>
    /// <param name="content">What is in it.</param>
    /// <exception cref="Win32Exception">The system did not make it.</exception>
    public static SafeFileHandle Create(string name, ReadOnlySpan<byte> content)
    {
        var descriptor = memfd_create(name, CloseOnExec);
        if (descriptor < 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        var file = new SafeFileHandle(descriptor, ownsHandle: true);
        try
        {
            RandomAccess.Write(file, content, 0);
            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    [LibraryImport("libc", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int memfd_create(string name, uint flags);
}
