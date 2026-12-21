using System.Globalization;
using System.Runtime.InteropServices;
using PicView.Core.DebugTools;

namespace PicView.Core.Linux.Printing;

public static class LinuxPrint
{
    /// <summary>
    ///     Lists the CUPS destinations by the names CUPS gives them.
    /// </summary>
    /// <exception cref="InvalidOperationException">The system has no CUPS library.</exception>
    public static string[] GetAvailablePrinters()
    {
        try
        {
            return GetDestinations().Select(static dest => dest.Name).ToArray();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            throw new InvalidOperationException("CUPS (libcups.so.2) is not installed on this system.", ex);
        }
    }

    /// <summary>
    ///     Returns the CUPS system default destination, or null when there is none or CUPS cannot be reached.
    /// </summary>
    public static string? GetDefaultPrinter()
    {
        try
        {
            return GetDestinations().FirstOrDefault(static dest => dest.IsDefault).Name;
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(LinuxPrint), nameof(GetDefaultPrinter), ex);
            return null;
        }
    }

    /// <returns>Whether CUPS took the job.</returns>
    public static bool Print(string printerName, string filePath, string jobTitle, int copies, string? paperSize = null)
    {
        if (string.IsNullOrWhiteSpace(printerName) || string.IsNullOrWhiteSpace(filePath))
        {
            return false;
        }

        var options = IntPtr.Zero;
        var optionCount = 0;
        try
        {
            optionCount = CupsNative.cupsAddOption("copies", Math.Max(copies, 1).ToString(CultureInfo.InvariantCulture), 0,
                ref options);
            if (!string.IsNullOrWhiteSpace(paperSize))
            {
                // Keep the printer's media selection in sync with the PDF page dimensions.
                optionCount = CupsNative.cupsAddOption("PageSize", paperSize, optionCount, ref options);
            }

            var jobId = CupsNative.cupsPrintFile(printerName, filePath, jobTitle, optionCount, options);
            if (jobId == 0)
            {
                DebugHelper.LogDebug(nameof(LinuxPrint), nameof(Print), "CUPS failed to submit print job.");
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(LinuxPrint), nameof(Print), ex);
            return false;
        }
        finally
        {
            if (options != IntPtr.Zero)
            {
                CupsNative.cupsFreeOptions(optionCount, options);
            }
        }
    }

    private static List<(string Name, bool IsDefault)> GetDestinations()
    {
        var destinations = new List<(string Name, bool IsDefault)>();
        var destsPtr = IntPtr.Zero;
        var count = 0;

        try
        {
            count = CupsNative.cupsGetDests(out destsPtr);
            if (count <= 0 || destsPtr == IntPtr.Zero)
            {
                return destinations;
            }

            var currentPtr = destsPtr;
            var structSize = Marshal.SizeOf<CupsNative.cups_dest_t>();
            for (var i = 0; i < count; i++)
            {
                var dest = Marshal.PtrToStructure<CupsNative.cups_dest_t>(currentPtr);
                var name = Marshal.PtrToStringUTF8(dest.name);
                if (!string.IsNullOrEmpty(name))
                {
                    destinations.Add((name, dest.is_default != 0));
                }

                currentPtr = IntPtr.Add(currentPtr, structSize);
            }
        }
        finally
        {
            if (destsPtr != IntPtr.Zero)
            {
                // The count passed here must be the one cupsGetDests returned to free the block correctly
                CupsNative.cupsFreeDests(count, destsPtr);
            }
        }

        return destinations;
    }
}