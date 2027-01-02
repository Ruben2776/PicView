using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using PicView.Core.DebugTools;

namespace PicView.Core.WindowsNT.FileHandling;

[SuppressMessage("ReSharper", "InconsistentNaming")]
public static partial class Win32Clipboard
{
    private const uint CF_HDROP = 15;
    private const uint CF_DIBV5 = 17;
    private const uint BI_BITFIELDS = 3;
    private const uint LCS_sRGB = 0x73524742;
    private const uint LCS_GM_ABS_COLORIMETRIC = 8;
    private const uint GMEM_MOVEABLE = 0x0002;
    private const uint GMEM_ZEROINIT = 0x0040;
    private const uint DROPEFFECT_MOVE = 2;
    private const string PreferredDropEffectFormatName = "Preferred DropEffect";

    private const int MaxOpenClipboardRetries = 10;
    private const int OpenClipboardRetryDelayMs = 20;

    #region Native Methods

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(IntPtr hWndNewOwner);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EmptyClipboard();

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

    [LibraryImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial uint RegisterClipboardFormat(string lpszFormat);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GlobalAlloc(uint uFlags, nuint dwBytes);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GlobalLock(IntPtr hMem);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(IntPtr hMem);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GlobalFree(IntPtr hMem);

    #endregion

    #region Native Structures

    [StructLayout(LayoutKind.Sequential)]
    private struct DROPFILES
    {
        public uint pFiles;
        public int ptX;
        public int ptY;
        public int fNC;
        public int fWide;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct BITMAPV5HEADER
    {
        public uint bV5Size;
        public int bV5Width;
        public int bV5Height;
        public ushort bV5Planes;
        public ushort bV5BitCount;
        public uint bV5Compression;
        public uint bV5SizeImage;
        public int bV5XPelsPerMeter;
        public int bV5YPelsPerMeter;
        public uint bV5ClrUsed;
        public uint bV5ClrImportant;
        public uint bV5RedMask;
        public uint bV5GreenMask;
        public uint bV5BlueMask;
        public uint bV5AlphaMask;
        public uint bV5CSType;
        public fixed int bV5Endpoints[9];
        public uint bV5GammaRed;
        public uint bV5GammaGreen;
        public uint bV5GammaBlue;
        public uint bV5Intent;
        public uint bV5ProfileData;
        public uint bV5ProfileSize;
        public uint bV5Reserved;
    }

    #endregion

    /// <summary>
    /// Cuts the specified file to the Windows clipboard, placing CF_HDROP
    /// with "Preferred DropEffect" set to DROPEFFECT_MOVE.
    /// </summary>
    /// <param name="filePath">The path of the file to cut.</param>
    /// <returns>True if the file was successfully placed on the clipboard; otherwise, false.</returns>
    public static bool CutFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return false;
        }

        return CutFiles([filePath]);
    }

    /// <summary>
    /// Cuts the specified files to the Windows clipboard, placing CF_HDROP
    /// with "Preferred DropEffect" set to DROPEFFECT_MOVE.
    /// </summary>
    /// <param name="filePaths">The collection of file paths to cut.</param>
    /// <returns>True if the files were successfully placed on the clipboard; otherwise, false.</returns>
    public static bool CutFiles(IEnumerable<string>? filePaths)
    {
        if (filePaths is null)
        {
            return false;
        }

        var validPaths = new List<string>();
        foreach (var path in filePaths)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            try
            {
                var fullPath = Path.GetFullPath(path);
                if (File.Exists(fullPath) || Directory.Exists(fullPath))
                {
                    validPaths.Add(fullPath);
                }
            }
            catch (Exception ex)
            {
                DebugHelper.LogDebug(nameof(Win32Clipboard), nameof(CutFiles), ex);
            }
        }

        if (validPaths.Count == 0)
        {
            return false;
        }

        var preferredDropEffectFormat = RegisterClipboardFormat(PreferredDropEffectFormatName);
        if (preferredDropEffectFormat == 0)
        {
            return false;
        }

        var hDropFiles = CreateDropFilesHandle(validPaths);
        if (hDropFiles == IntPtr.Zero)
        {
            return false;
        }

        var hDropEffect = CreateDropEffectHandle(DROPEFFECT_MOVE);
        if (hDropEffect == IntPtr.Zero)
        {
            GlobalFree(hDropFiles);
            return false;
        }

        if (!TryOpenClipboard())
        {
            GlobalFree(hDropFiles);
            GlobalFree(hDropEffect);
            return false;
        }

        try
        {
            if (!EmptyClipboard())
            {
                GlobalFree(hDropFiles);
                GlobalFree(hDropEffect);
                return false;
            }

            if (SetClipboardData(CF_HDROP, hDropFiles) == IntPtr.Zero)
            {
                GlobalFree(hDropFiles);
                GlobalFree(hDropEffect);
                return false;
            }

            // CF_HDROP is now owned by the system
            hDropFiles = IntPtr.Zero;

            if (SetClipboardData(preferredDropEffectFormat, hDropEffect) == IntPtr.Zero)
            {
                GlobalFree(hDropEffect);
                return false;
            }

            // Preferred DropEffect is now owned by the system
            hDropEffect = IntPtr.Zero;

            return true;
        }
        finally
        {
            CloseClipboard();

            if (hDropFiles != IntPtr.Zero)
            {
                GlobalFree(hDropFiles);
            }

            if (hDropEffect != IntPtr.Zero)
            {
                GlobalFree(hDropEffect);
            }
        }
    }

    /// <summary>
    /// Replaces what the Windows clipboard holds with an image, as CF_DIBV5, "PNG" and "image/png". Windows makes
    /// CF_DIB and CF_BITMAP from the first.
    /// </summary>
    /// <param name="bgra">The pixels, 4 bytes each and top row first, with no padding between the rows.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="png">The same image as a PNG file.</param>
    /// <returns>True if every format was placed on the clipboard; otherwise, false.</returns>
    public static bool SetImage(IntPtr bgra, int width, int height, ReadOnlySpan<byte> png)
    {
        if (bgra == IntPtr.Zero || width <= 0 || height <= 0 || png.IsEmpty)
        {
            return false;
        }

        // Made before the clipboard is opened, since no other program can use it meanwhile
        Span<(uint Format, IntPtr Handle)> items =
        [
            (CF_DIBV5, CreateDibV5Handle(bgra, width, height)),
            (RegisterClipboardFormat("PNG"), CreateBytesHandle(png)),
            (RegisterClipboardFormat("image/png"), CreateBytesHandle(png))
        ];

        var isOpen = false;
        try
        {
            foreach (var (format, handle) in items)
            {
                if (format == 0 || handle == IntPtr.Zero)
                {
                    return false;
                }
            }

            isOpen = TryOpenClipboard();
            if (!isOpen || !EmptyClipboard())
            {
                return false;
            }

            foreach (ref var item in items)
            {
                if (SetClipboardData(item.Format, item.Handle) == IntPtr.Zero)
                {
                    return false;
                }

                // Now owned by the system
                item.Handle = IntPtr.Zero;
            }

            return true;
        }
        finally
        {
            if (isOpen)
            {
                CloseClipboard();
            }

            foreach (var (_, handle) in items)
            {
                if (handle != IntPtr.Zero)
                {
                    GlobalFree(handle);
                }
            }
        }
    }

    private static unsafe IntPtr CreateDibV5Handle(IntPtr bgra, int width, int height)
    {
        var headerSize = (uint)sizeof(BITMAPV5HEADER);
        var pixelBytes = (long)width * height * 4;
        if (pixelBytes > uint.MaxValue)
        {
            return IntPtr.Zero;
        }

        var hMem = GlobalAlloc(GMEM_MOVEABLE | GMEM_ZEROINIT, (nuint)(headerSize + pixelBytes));
        if (hMem == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var pMem = (byte*)GlobalLock(hMem);
        if (pMem is null)
        {
            GlobalFree(hMem);
            return IntPtr.Zero;
        }

        *(BITMAPV5HEADER*)pMem = new BITMAPV5HEADER
        {
            bV5Size = headerSize,
            bV5Width = width,
            // Negative, since the top row comes first
            bV5Height = -height,
            bV5Planes = 1,
            bV5BitCount = 32,
            bV5Compression = BI_BITFIELDS,
            bV5SizeImage = (uint)pixelBytes,
            bV5RedMask = 0x00ff0000,
            bV5GreenMask = 0x0000ff00,
            bV5BlueMask = 0x000000ff,
            bV5AlphaMask = 0xff000000,
            bV5CSType = LCS_sRGB,
            bV5Intent = LCS_GM_ABS_COLORIMETRIC
        };
        Buffer.MemoryCopy((void*)bgra, pMem + headerSize, pixelBytes, pixelBytes);
        GlobalUnlock(hMem);
        return hMem;
    }

    private static unsafe IntPtr CreateBytesHandle(ReadOnlySpan<byte> bytes)
    {
        var hMem = GlobalAlloc(GMEM_MOVEABLE, (nuint)bytes.Length);
        if (hMem == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var pMem = GlobalLock(hMem);
        if (pMem == IntPtr.Zero)
        {
            GlobalFree(hMem);
            return IntPtr.Zero;
        }

        bytes.CopyTo(new Span<byte>((void*)pMem, bytes.Length));
        GlobalUnlock(hMem);
        return hMem;
    }

    private static bool TryOpenClipboard()
    {
        for (var i = 0; i < MaxOpenClipboardRetries; i++)
        {
            if (OpenClipboard(IntPtr.Zero))
            {
                return true;
            }

            if (i < MaxOpenClipboardRetries - 1)
            {
                Thread.Sleep(OpenClipboardRetryDelayMs);
            }
        }

        return false;
    }

    private static IntPtr CreateDropFilesHandle(IReadOnlyList<string> paths)
    {
        var totalChars = 0;
        for (var i = 0; i < paths.Count; i++)
        {
            totalChars += paths[i].Length + 1;
        }
        totalChars += 1;

        var structSize = (uint)Marshal.SizeOf<DROPFILES>();
        var totalBytes = (nuint)(structSize + (uint)(totalChars * sizeof(char)));

        var hDropFiles = GlobalAlloc(GMEM_MOVEABLE | GMEM_ZEROINIT, totalBytes);
        if (hDropFiles == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var pMem = GlobalLock(hDropFiles);
        if (pMem == IntPtr.Zero)
        {
            GlobalFree(hDropFiles);
            return IntPtr.Zero;
        }

        try
        {
            unsafe
            {
                var pDropFiles = (DROPFILES*)pMem;
                pDropFiles->pFiles = structSize;
                pDropFiles->ptX = 0;
                pDropFiles->ptY = 0;
                pDropFiles->fNC = 0;
                pDropFiles->fWide = 1;

                var pChars = (char*)(pMem + (int)structSize);
                var offset = 0;
                for (var i = 0; i < paths.Count; i++)
                {
                    var path = paths[i];
                    path.AsSpan().CopyTo(new Span<char>(pChars + offset, path.Length));
                    offset += path.Length;
                    pChars[offset++] = '\0';
                }
                pChars[offset] = '\0';
            }
        }
        finally
        {
            GlobalUnlock(hDropFiles);
        }

        return hDropFiles;
    }

    private static IntPtr CreateDropEffectHandle(uint dropEffect)
    {
        var totalBytes = (nuint)sizeof(uint);
        var hMem = GlobalAlloc(GMEM_MOVEABLE | GMEM_ZEROINIT, totalBytes);
        if (hMem == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var pMem = GlobalLock(hMem);
        if (pMem == IntPtr.Zero)
        {
            GlobalFree(hMem);
            return IntPtr.Zero;
        }

        try
        {
            unsafe
            {
                *(uint*)pMem = dropEffect;
            }
        }
        finally
        {
            GlobalUnlock(hMem);
        }

        return hMem;
    }
}
