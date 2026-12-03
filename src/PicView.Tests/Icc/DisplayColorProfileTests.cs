#if WINDOWS
using System.Runtime.CompilerServices;
using PicView.Core.Icc;
using PicView.Core.WindowsNT.Color;

namespace PicView.Tests.Icc;

public class DisplayColorProfileTests
{
    // 0 is the primary display, as the service asks at start-up before any window exists; the other is no window
    [Theory]
    [InlineData(0)]
    [InlineData(0x7FFF_FFF0)]
    public void Read_AnyWindow_ReturnsNullOrAnIccProfile(long windowHandle)
    {
        var bytes = DisplayColorProfile.Read((nint)windowHandle);

        if (bytes is not null)
        {
            Assert.Equal(IccRejection.None, IccProfileReader.Read(bytes, "Display").Rejection);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0x7FFF_FFF0)]
    public void IsSystemColorManaged_AnyWindow_DoesNotThrow(long windowHandle)
    {
        var exception = Record.Exception(() => DisplayColorProfile.IsSystemColorManaged((nint)windowHandle));

        Assert.Null(exception);
    }

    // The sizes the Windows SDK's wingdi.h and winuser.h give, which DisplayConfigGetDeviceInfo checks the header against
    [Theory]
    [InlineData("DISPLAYCONFIG_DEVICE_INFO_HEADER", 20)]
    [InlineData("DISPLAYCONFIG_SOURCE_DEVICE_NAME", 84)]
    [InlineData("DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO", 32)]
    [InlineData("DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2", 36)]
    [InlineData("DISPLAYCONFIG_PATH_INFO", 72)]
    [InlineData("MONITORINFOEXW", 104)]
    public void NativeStruct_HasTheSdkSize(string name, int size)
    {
        var type = typeof(DisplayColorProfile).GetNestedType(name, System.Reflection.BindingFlags.NonPublic);

        Assert.NotNull(type);
        // The layout a pointer to it passes, which is what the interop hands over
        var sizeOf = typeof(Unsafe).GetMethod(nameof(Unsafe.SizeOf))!.MakeGenericMethod(type);
        Assert.Equal(size, (int)sizeOf.Invoke(null, null)!);
    }
}
#endif
