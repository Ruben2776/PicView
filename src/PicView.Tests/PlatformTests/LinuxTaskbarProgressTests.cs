#if LINUX
using System.Globalization;
using PicView.Core.Linux.Taskbar;

namespace PicView.Tests.PlatformTests;

[Collection("Sequential")]
public class LinuxTaskbarProgressTests
{
    [Theory]
    [InlineData(0UL, 10UL, 0.0)]
    [InlineData(5UL, 10UL, 0.5)]
    [InlineData(10UL, 10UL, 1.0)]
    [InlineData(15UL, 10UL, 1.0)]
    [InlineData(3UL, 8UL, 0.375)]
    public void TryGetFraction_NormalizesAndClampsProgress(ulong progress, ulong maximum, double expected)
    {
        Assert.True(LinuxTaskbarProgress.TryGetFraction(progress, maximum, out var fraction));
        Assert.Equal(expected, fraction, precision: 12);
    }

    [Theory]
    [InlineData(0UL, 0UL)]
    [InlineData(5UL, 0UL)]
    public void TryGetFraction_RejectsZeroMaximum(ulong progress, ulong maximum)
    {
        Assert.False(LinuxTaskbarProgress.TryGetFraction(progress, maximum, out var fraction));
        Assert.Equal(0.0, fraction);
    }

    [Theory]
    [InlineData("/usr/share/applications/picview.desktop", "picview.desktop")]
    [InlineData("picview.desktop", "picview.desktop")]
    [InlineData("  /home/user/.local/share/applications/picview.desktop  ", "picview.desktop")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("/usr/share/applications/picview.png", null)]
    [InlineData(null, null)]
    public void ToDesktopFileId_AcceptsOnlyDesktopFileNames(string? path, string? expected)
    {
        Assert.Equal(expected, LinuxTaskbarProgress.ToDesktopFileId(path));
    }

    [Fact]
    public void ResolveDesktopFileId_PrefersGioThenBamfThenDefault()
    {
        Assert.Equal("gio.desktop",
            LinuxTaskbarProgress.ResolveDesktopFileId("/tmp/gio.desktop", "/tmp/bamf.desktop"));
        Assert.Equal("bamf.desktop",
            LinuxTaskbarProgress.ResolveDesktopFileId("not-a-desktop-file", "/tmp/bamf.desktop"));
        Assert.Equal("picview.desktop",
            LinuxTaskbarProgress.ResolveDesktopFileId(null, "not-a-desktop-file"));
    }

    [Fact]
    public void FormatGvariantProperties_UsesInvariantDecimals()
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");

            Assert.Equal("{'progress': <0.25>, 'progress-visible': <true>}",
                LinuxTaskbarProgress.FormatGvariantProperties(0.25, visible: true));
            Assert.Equal("{'progress': <0>, 'progress-visible': <false>}",
                LinuxTaskbarProgress.FormatGvariantProperties(0, visible: false));
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [Fact]
    public void BuildGdbusArguments_EmitsUnityLauncherEntryUpdateSignal()
    {
        var arguments = LinuxTaskbarProgress.BuildGdbusArguments("application://picview.desktop", 0.5, true);

        Assert.Equal(
            [
                "emit",
                "--session",
                "--object-path",
                "/com/canonical/unity/launcherentry/1",
                "--signal",
                "com.canonical.Unity.LauncherEntry.Update",
                "'application://picview.desktop'",
                "{'progress': <0.5>, 'progress-visible': <true>}"
            ],
            arguments);
    }

    [Fact]
    public void Emit_InvokesGdbusWithDesktopUri()
    {
        string? ranCommand = null;
        IReadOnlyList<string>? ranArguments = null;

        var emitted = LinuxTaskbarProgress.Emit("picview.desktop", 0.75, visible: true, (command, arguments) =>
        {
            ranCommand = command;
            ranArguments = arguments;
            return true;
        });

        Assert.True(emitted);
        Assert.Equal("gdbus", ranCommand);
        Assert.NotNull(ranArguments);
        Assert.Contains("'application://picview.desktop'", ranArguments);
        Assert.Contains("{'progress': <0.75>, 'progress-visible': <true>}", ranArguments);
    }

    [Fact]
    public void Emit_ReturnsFalseWhenGdbusFails()
    {
        Assert.False(LinuxTaskbarProgress.Emit("picview.desktop", 0.5, visible: false, (_, _) => false));
    }
}
#endif