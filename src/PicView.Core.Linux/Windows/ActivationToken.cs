namespace PicView.Core.Linux.Windows;

/// <summary>
/// The token a desktop gives a program it starts for the user, as when a file is opened from a file manager. It lets the
/// program bring one window to the front.
/// </summary>
public static class ActivationToken
{
    private const string Variable = "XDG_ACTIVATION_TOKEN";

    /// <summary>
    /// The token this process was started with, or null when it got none. It is good for one window, so it is taken
    /// out of the environment, where the programs PicView starts would find it.
    /// </summary>
    public static string? Take()
    {
        var token = Environment.GetEnvironmentVariable(Variable);
        Environment.SetEnvironmentVariable(Variable, null);
        return string.IsNullOrWhiteSpace(token) ? null : token;
    }
}
