using System.Diagnostics;
using PicView.Core.DebugTools;

namespace PicView.Core.Linux;

/// <summary>
///     Runs child processes without deadlocking on redirected standard output or error streams.
/// </summary>
internal static class LinuxProcess
{
    /// <summary>
    ///     Runs a command to completion and captures both output streams.
    ///     If the command does not exit within <paramref name="timeoutMs" /> it is killed and the call fails.
    /// </summary>
    /// <returns>True when the process started and exited with code 0.</returns>
    public static bool RunCapture(string fileName, IReadOnlyList<string> arguments, int timeoutMs,
        out string standardOutput, out string standardError)
    {
        standardOutput = string.Empty;
        standardError = string.Empty;
        try
        {
            var startInfo = CreateStartInfo(fileName, arguments);
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return false;
            }

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(timeoutMs))
            {
                Kill(process);
                return false;
            }

            DrainOutput(stdoutTask, stderrTask, out standardOutput, out standardError);
            return process.ExitCode == 0;
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(LinuxProcess), nameof(RunCapture), ex);
            return false;
        }
    }

    /// <summary>
    ///     Starts a desktop application and waits only long enough to catch an early startup failure.
    ///     Applications such as file managers keep running after opening their window, so still running
    ///     after <paramref name="timeoutMs" /> is treated as a successful launch and the process is left alive.
    /// </summary>
    /// <returns>
    ///     True when the application is still running after the timeout or exited with code 0;
    ///     false when it could not be started or exited with a non-zero code.
    /// </returns>
    public static bool WaitForEarlyFailure(string fileName, IReadOnlyList<string> arguments, int timeoutMs,
        out string standardOutput, out string standardError)
    {
        standardOutput = string.Empty;
        standardError = string.Empty;
        try
        {
            var startInfo = CreateStartInfo(fileName, arguments);
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return false;
            }

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(timeoutMs))
            {
                // The streaming tasks may fault when the process object is disposed while still running.
                Observe(stdoutTask);
                Observe(stderrTask);
                return true;
            }

            DrainOutput(stdoutTask, stderrTask, out standardOutput, out standardError);
            return process.ExitCode == 0;
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(LinuxProcess), nameof(WaitForEarlyFailure), ex);
            return false;
        }
    }

    private static ProcessStartInfo CreateStartInfo(string fileName, IReadOnlyList<string> arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }

    private static void DrainOutput(Task<string> stdoutTask, Task<string> stderrTask,
        out string standardOutput, out string standardError)
    {
        standardOutput = string.Empty;
        standardError = string.Empty;

        // Both streams are read concurrently while the process runs; this bounded wait only covers
        // the case where an inherited pipe is still held open after the process itself exited.
        try
        {
            Task.WaitAll([stdoutTask, stderrTask], 1000);
        }
        catch (AggregateException)
        {
            // A failed read leaves the corresponding output empty.
        }

        if (stdoutTask.IsCompletedSuccessfully)
        {
            standardOutput = stdoutTask.Result;
        }

        if (stderrTask.IsCompletedSuccessfully)
        {
            standardError = stderrTask.Result;
        }

        Observe(stdoutTask);
        Observe(stderrTask);
    }

    private static void Observe(Task task)
    {
        if (task.IsCompleted)
        {
            _ = task.Exception;
            return;
        }

        _ = task.ContinueWith(static t => _ = t.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception)
        {
            // The process may have exited in the meantime.
        }

        try
        {
            process.WaitForExit(1000);
        }
        catch (Exception)
        {
            // Best effort reap.
        }
    }
}