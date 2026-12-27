using System.Runtime.InteropServices;
using PicView.Core.DebugTools;
using PicView.Core.Printing;

namespace PicView.Core.Linux.Printing;

public static class CupsPaperQuery
{
    /// <summary>
    ///     Returns the page sizes declared in the printer's PPD that PicView can lay out,
    ///     or the sizes PicView knows when the printer's PPD cannot be read.
    /// </summary>
    public static List<string> GetPaperSizes(string printerName)
    {
        var ppdSizes = FilterResolvableSizes(TryGetSizesFromPpd(printerName));
        return ppdSizes.Count > 0 ? ppdSizes : PaperSizeHelper.GetAllNames().ToList();
    }

    /// <summary>
    ///     Keeps only paper names that <see cref="PaperSizeHelper.TryResolve" /> recognizes,
    ///     so the page displayed as selected always matches the generated PDF page size.
    /// </summary>
    internal static List<string> FilterResolvableSizes(IEnumerable<string> sizes)
    {
        var result = new List<string>();
        foreach (var size in sizes)
        {
            if (PaperSizeHelper.TryResolve(size, (int)Orientations.Portrait, out _))
            {
                result.Add(size);
            }
        }

        return result;
    }

    private static List<string> TryGetSizesFromPpd(string printerName)
    {
        if (string.IsNullOrWhiteSpace(printerName))
        {
            return [];
        }

        string? ppdPath = null;
        try
        {
            var ppdFilePtr = CupsNative.cupsGetPPD(printerName);
            if (ppdFilePtr == IntPtr.Zero)
            {
                return [];
            }

            ppdPath = Marshal.PtrToStringUTF8(ppdFilePtr);
            if (string.IsNullOrWhiteSpace(ppdPath) || !File.Exists(ppdPath))
            {
                return [];
            }

            return ParsePageSizes(File.ReadLines(ppdPath));
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(CupsPaperQuery), nameof(TryGetSizesFromPpd), ex);
            return [];
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(ppdPath))
            {
                try
                {
                    // cupsGetPPD hands back a temporary copy of the PPD that the caller owns
                    File.Delete(ppdPath);
                }
                catch (Exception)
                {
                    // Best effort cleanup
                }
            }
        }
    }

    /// <summary>
    ///     Reads the option names of the <c>PageSize</c> UI option from PPD lines, e.g.
    ///     <c>*PageSize A4/A4: ...</c> yields <c>A4</c>.
    /// </summary>
    internal static List<string> ParsePageSizes(IEnumerable<string> lines)
    {
        const string key = "*PageSize";
        var sizes = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (!line.StartsWith(key, StringComparison.Ordinal))
            {
                continue;
            }

            var rest = line[key.Length..];
            if (rest.Length == 0 || !char.IsWhiteSpace(rest[0]))
            {
                continue; // e.g. *PageSize-related keywords
            }

            rest = rest.TrimStart();
            var end = rest.IndexOfAny(['/', ':']);
            var name = (end >= 0 ? rest[..end] : rest).Trim().Trim('"');
            if (name.Length == 0 || string.Equals(name, "Custom", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (seen.Add(name))
            {
                sizes.Add(name);
            }
        }

        return sizes;
    }
}