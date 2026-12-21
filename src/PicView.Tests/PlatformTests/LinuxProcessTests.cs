#if LINUX
using System.Diagnostics;
using PicView.Core.Linux;

namespace PicView.Tests.PlatformTests;

public class LinuxProcessTests
{
    [Fact]
    public void RunCapture_DrainsLargeStdoutAndStderrWithoutDeadlock()
    {
        const string script = "head -c 200000 /dev/zero | tr '\\0' x; head -c 200000 /dev/zero | tr '\\0' y >&2";

        var success = LinuxProcess.RunCapture("/bin/sh", ["-c", script], 10_000, out var stdout, out var stderr);

        Assert.True(success);
        Assert.Equal(200_000, stdout.Length);
        Assert.Equal(200_000, stderr.Length);
    }

    [Fact]
    public void RunCapture_TimesOutAndKillsProcess()
    {
        var stopwatch = Stopwatch.StartNew();

        var success = LinuxProcess.RunCapture("/bin/sh", ["-c", "sleep 5"], 200, out _, out _);

        Assert.False(success);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(4), $"Returned after {stopwatch.Elapsed}");
    }

    [Fact]
    public void WaitForEarlyFailure_DetectsImmediateFailureAndRunningApplication()
    {
        Assert.False(LinuxProcess.WaitForEarlyFailure("/bin/sh", ["-c", "echo boom >&2; exit 2"], 1000,
            out _, out var stderr));
        Assert.Contains("boom", stderr);

        // Still running after the timeout is a successful launch; the process is left alive.
        Assert.True(LinuxProcess.WaitForEarlyFailure("/bin/sh", ["-c", "sleep 1"], 200, out _, out _));
    }
}
#endif