using System.Diagnostics;

namespace PicView.Core.Linux.AppLaunching;

public static class AppLauncher
{
    /// <summary>
    /// Launches the specified application with the given file
    /// </summary>
    /// <param name="appPath">Full path to the application, or to a .desktop entry</param>
    /// <param name="filePath">Path to the file to open</param>
    /// <returns>True if the app was launched successfully</returns>
    public static Task<bool> LaunchAppWithFileAsync(string appPath, string filePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(appPath) || string.IsNullOrWhiteSpace(filePath))
            {
                return Task.FromResult(false);
            }

            string fileName;
            string[] arguments;
            if (appPath.EndsWith(".desktop", StringComparison.OrdinalIgnoreCase) && DesktopEntry.TryLoad(appPath, out var entry))
            {
                var launchArguments = entry.GetLaunchArguments(filePath);
                if (launchArguments.Length == 0)
                {
                    return Task.FromResult(false);
                }

                fileName = launchArguments[0];
                arguments = launchArguments[1..];
            }
            else
            {
                fileName = appPath;
                arguments = [filePath];
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = false,
                CreateNoWindow = false
            };
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo);
            return Task.FromResult(process is not null);
        }
        catch (Exception)
        {
            return Task.FromResult(false);
        }
    }

    /// <summary>
    /// Launches the default application for the file type
    /// </summary>
    /// <param name="filePath">Path to the file to open</param>
    /// <returns>True if the file was opened successfully</returns>
    public static async Task<bool> OpenWithDefaultAppAsync(string filePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = "xdg-open",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            startInfo.ArgumentList.Add(filePath);

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return false;
            }

            // Drain both streams while waiting so a chatty handler cannot fill a pipe buffer and block.
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            // xdg-open normally hands the file off to the desktop handler and exits quickly.
            // Some handlers keep the launcher alive until the application closes, in which
            // case the file has already been opened and waiting is no longer useful.
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                await Task.WhenAll(stdoutTask, stderrTask).WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
                return process.ExitCode == 0;
            }
            catch (OperationCanceledException)
            {
                // The process is still running; it owns the child application, so leave it alive.
                Observe(stdoutTask);
                Observe(stderrTask);
                return true;
            }
            catch (TimeoutException)
            {
                // The process exited but a descendant still holds the output pipe open.
                Observe(stdoutTask);
                Observe(stderrTask);
                return process.ExitCode == 0;
            }
            catch (Exception)
            {
                // Stream read failure does not change the launcher's exit status.
                Observe(stdoutTask);
                Observe(stderrTask);
                return process.HasExited && process.ExitCode == 0;
            }
        }
        catch (Exception)
        {
            return false;
        }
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
}