using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace PicView.Core.Linux.Printing;

internal static partial class CupsNative
{
    private const string LibCups = "libcups.so.2";

    [StructLayout(LayoutKind.Sequential)]
    internal struct cups_dest_t
    {
        public IntPtr name;        // char*
        public IntPtr instance;    // char*
        public int is_default;     // int (boolean)
        public int num_options;    // int
        public IntPtr options;     // cups_option_t*
    }

    [LibraryImport(LibCups)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int cupsGetDests(out IntPtr dests);

    [LibraryImport(LibCups)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void cupsFreeDests(int num_dests, IntPtr dests);

    [LibraryImport(LibCups, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int cupsPrintFile(string name, string filename, string title, int num_options, IntPtr options);

    /// <returns>The number of options in <paramref name="options" />, which grows or moves as needed.</returns>
    [LibraryImport(LibCups, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial int cupsAddOption(string name, string value, int num_options, ref IntPtr options);

    [LibraryImport(LibCups)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial void cupsFreeOptions(int num_options, IntPtr options);

    /// <summary>
    ///     Returns the path of a temporary copy of the printer's PPD file, or <see cref="IntPtr.Zero" />.
    ///     The caller owns the file and should delete it once read.
    /// </summary>
    [LibraryImport(LibCups, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    internal static partial IntPtr cupsGetPPD(string printerName);
}