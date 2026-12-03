using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using PicView.Core.DebugTools;

namespace PicView.Core.WindowsNT.Color;

/// <summary>
/// Reads the ICC profile Windows has for a display, and whether Windows already color-manages that display, through
/// Auto Color Management or HDR. Neither throws.
/// </summary>
/// <remarks>A window handle of 0 means the primary display, as asked at start-up before any window exists.</remarks>
[SuppressMessage("ReSharper", "InconsistentNaming")]
public static unsafe partial class DisplayColorProfile
{
    #region Native Methods and Constants

    private const uint MONITOR_DEFAULTTOPRIMARY = 0x00000001;
    private const uint QDC_ONLY_ACTIVE_PATHS = 0x00000002;
    private const int ERROR_SUCCESS = 0;
    private const int ERROR_INSUFFICIENT_BUFFER = 122;
    private const int CCHDEVICENAME = 32;
    private const int MAX_PATH = 260;

    // sizeof(DISPLAYCONFIG_MODE_INFO); the modes are only a buffer QueryDisplayConfig needs, so they are not read
    private const int DisplayConfigModeInfoSize = 64;

    private const int DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME = 1;
    private const int DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO = 9;
    private const int DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO_2 = 15;

    private const int DISPLAYCONFIG_ADVANCED_COLOR_MODE_SDR = 0;

    // The bit fields of DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO's value, from the lowest bit
    private const uint AdvancedColorEnabled = 1u << 1;
    private const uint WideColorEnforced = 1u << 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int left;
        public int top;
        public int right;
        public int bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFOEXW
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        public fixed char szDevice[CCHDEVICENAME];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_RATIONAL
    {
        public uint Numerator;
        public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_SOURCE_INFO
    {
        public LUID adapterId;
        public uint id;
        public uint modeInfoIdx;
        public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_TARGET_INFO
    {
        public LUID adapterId;
        public uint id;
        public uint modeInfoIdx;
        public uint outputTechnology;
        public uint rotation;
        public uint scaling;
        public DISPLAYCONFIG_RATIONAL refreshRate;
        public uint scanLineOrdering;
        public int targetAvailable;
        public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_INFO
    {
        public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo;
        public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo;
        public uint flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_DEVICE_INFO_HEADER
    {
        public int type;
        public uint size;
        public LUID adapterId;
        public uint id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_SOURCE_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        public fixed char viewGdiDeviceName[CCHDEVICENAME];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        public uint value;
        public uint colorEncoding;
        public uint bitsPerColorChannel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        public uint value;
        public uint colorEncoding;
        public uint bitsPerColorChannel;
        public int activeColorMode;
    }

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint hwnd, uint dwFlags);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromPoint(POINT pt, uint dwFlags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfoW(nint hMonitor, MONITORINFOEXW* lpmi);

    [LibraryImport("gdi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateDCW(string pwszDriver, string? pwszDevice, string? pszPort, nint pdm);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint hdc);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetICMProfileW(nint hdc, uint* pBufSize, char* pszFilename);

    [LibraryImport("user32.dll")]
    private static partial int GetDisplayConfigBufferSizes(uint flags, uint* numPathArrayElements,
        uint* numModeInfoArrayElements);

    [LibraryImport("user32.dll")]
    private static partial int QueryDisplayConfig(uint flags, uint* numPathArrayElements,
        DISPLAYCONFIG_PATH_INFO* pathArray, uint* numModeInfoArrayElements, void* modeInfoArray,
        nint currentTopologyId);

    [LibraryImport("user32.dll")]
    private static partial int DisplayConfigGetDeviceInfo(DISPLAYCONFIG_DEVICE_INFO_HEADER* requestPacket);

    #endregion

    #region Public API

    /// <summary>
    /// The ICC profile Windows has for the display <paramref name="windowHandle" /> is on.
    /// </summary>
    /// <returns>The profile file's bytes, or null when the display has none or it can't be read.</returns>
    public static byte[]? Read(nint windowHandle)
    {
        try
        {
            if (!TryGetDeviceName(windowHandle, out var deviceName))
            {
                return null;
            }

            var dc = CreateDCW(deviceName, null, null, 0);
            if (dc == 0)
            {
                return null;
            }

            string? path;
            try
            {
                path = GetProfilePath(dc);
            }
            finally
            {
                DeleteDC(dc);
            }

            return path is null ? null : File.ReadAllBytes(path);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(DisplayColorProfile), nameof(Read), e);
            return null;
        }
    }

    /// <summary>
    /// Whether Windows already color-manages the display <paramref name="windowHandle" /> is on, so converting to its
    /// profile would convert twice: its active color mode is not SDR (Windows 11 24H2 and later), or else advanced
    /// color (HDR) or wide color (Auto Color Management) is on.
    /// </summary>
    /// <returns>True too when it can't be told, since converting twice is worse than not converting.</returns>
    public static bool IsSystemColorManaged(nint windowHandle)
    {
        try
        {
            if (!TryGetDeviceName(windowHandle, out var deviceName)
                || !TryGetActivePaths(out var paths, out var pathCount))
            {
                return true;
            }

            // A duplicated display has one target per monitor showing the same source; if any of them is managed, the
            // window is shown managed there
            var foundTarget = false;
            for (var i = 0; i < pathCount; i++)
            {
                ref var path = ref paths[i];
                if (!IsSource(path.sourceInfo, deviceName))
                {
                    continue;
                }

                foundTarget = true;
                if (IsTargetManaged(path.targetInfo.adapterId, path.targetInfo.id))
                {
                    return true;
                }
            }

            return !foundTarget;
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(DisplayColorProfile), nameof(IsSystemColorManaged), e);
            return true;
        }
    }

    #endregion

    #region Helpers

    /// <summary>
    /// The GDI device name, such as \\.\DISPLAY1, of the monitor <paramref name="windowHandle" /> is on, or of the
    /// primary monitor for 0.
    /// </summary>
    private static bool TryGetDeviceName(nint windowHandle, out string deviceName)
    {
        deviceName = "";
        // The primary monitor always has the origin
        var monitor = windowHandle == 0
            ? MonitorFromPoint(default, MONITOR_DEFAULTTOPRIMARY)
            : MonitorFromWindow(windowHandle, MONITOR_DEFAULTTOPRIMARY);
        if (monitor == 0)
        {
            return false;
        }

        var info = new MONITORINFOEXW { cbSize = (uint)sizeof(MONITORINFOEXW) };
        if (!GetMonitorInfoW(monitor, &info))
        {
            return false;
        }

        deviceName = new string(info.szDevice);
        return deviceName.Length > 0;
    }

    private static string? GetProfilePath(nint dc)
    {
        var size = (uint)MAX_PATH;
        var buffer = stackalloc char[MAX_PATH];
        if (GetICMProfileW(dc, &size, buffer))
        {
            return new string(buffer);
        }

        // A path longer than MAX_PATH says how long it is
        if (size <= MAX_PATH)
        {
            return null;
        }

        var larger = new char[size];
        fixed (char* p = larger)
        {
            return GetICMProfileW(dc, &size, p) ? new string(p) : null;
        }
    }

    /// <summary>
    /// Whether Windows color-manages the display target: its active color mode is not SDR, or before Windows 11 24H2,
    /// advanced or wide color is on. True when neither query answers.
    /// </summary>
    private static bool IsTargetManaged(LUID adapterId, uint targetId)
    {
        var info2 = new DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2
        {
            header = Header(DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO_2,
                (uint)sizeof(DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2), adapterId, targetId)
        };
        if (DisplayConfigGetDeviceInfo(&info2.header) == ERROR_SUCCESS)
        {
            return info2.activeColorMode != DISPLAYCONFIG_ADVANCED_COLOR_MODE_SDR;
        }

        // Before Windows 11 24H2
        var info = new DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO
        {
            header = Header(DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO,
                (uint)sizeof(DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO), adapterId, targetId)
        };
        if (DisplayConfigGetDeviceInfo(&info.header) == ERROR_SUCCESS)
        {
            return (info.value & (AdvancedColorEnabled | WideColorEnforced)) != 0;
        }

        return true;
    }

    /// <summary>
    /// Whether the path's source is the GDI device <paramref name="deviceName" />, such as \\.\DISPLAY1.
    /// </summary>
    private static bool IsSource(DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo, string deviceName)
    {
        var source = new DISPLAYCONFIG_SOURCE_DEVICE_NAME
        {
            header = Header(DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME,
                (uint)sizeof(DISPLAYCONFIG_SOURCE_DEVICE_NAME), sourceInfo.adapterId, sourceInfo.id)
        };
        if (DisplayConfigGetDeviceInfo(&source.header) != ERROR_SUCCESS)
        {
            return false;
        }

        var name = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(source.viewGdiDeviceName);
        return name.Equals(deviceName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The active display paths, each a source (what Windows draws, such as \\.\DISPLAY1) shown on a target (a
    /// monitor), which the advanced color queries ask about.
    /// </summary>
    private static bool TryGetActivePaths(out DISPLAYCONFIG_PATH_INFO[] paths, out uint pathCount)
    {
        paths = [];
        pathCount = 0;
        int result;
        var attempts = 0;
        do
        {
            uint count, modeCount;
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, &count, &modeCount) != ERROR_SUCCESS)
            {
                return false;
            }

            paths = new DISPLAYCONFIG_PATH_INFO[count];
            // ulong, as DISPLAYCONFIG_MODE_INFO is 8-byte aligned
            var modes = new ulong[modeCount * (DisplayConfigModeInfoSize / sizeof(ulong))];
            fixed (DISPLAYCONFIG_PATH_INFO* pathsPointer = paths)
            fixed (ulong* modesPointer = modes)
            {
                result = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, &count, pathsPointer, &modeCount, modesPointer,
                    0);
            }

            pathCount = count;
            // The display configuration changed between the two calls
        } while (result == ERROR_INSUFFICIENT_BUFFER && ++attempts < 3);

        return result == ERROR_SUCCESS;
    }

    private static DISPLAYCONFIG_DEVICE_INFO_HEADER Header(int type, uint size, LUID adapterId, uint id) =>
        new() { type = type, size = size, adapterId = adapterId, id = id };

    #endregion
}
