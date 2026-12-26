namespace PicView.Core.Linux;

/// <summary>
/// The folders of the freedesktop.org base directory specification, the user's own first.
/// </summary>
internal static class XdgFolders
{
    /// <summary>
    /// Where desktops and applications keep settings: <c>~/.config</c>, then the system's.
    /// </summary>
    public static IReadOnlyList<string> Config() => Of("XDG_CONFIG_HOME", [".config"], "XDG_CONFIG_DIRS", "/etc/xdg");

    /// <summary>
    /// Where applications keep shared data, such as desktop entries and icons: <c>~/.local/share</c>, then the system's.
    /// </summary>
    public static IReadOnlyList<string> Data() =>
        Of("XDG_DATA_HOME", [".local", "share"], "XDG_DATA_DIRS", "/usr/local/share:/usr/share");

    /// <summary>
    /// The user's home folder, or null when there is none.
    /// </summary>
    public static string? Home()
    {
        var home = Environment.GetEnvironmentVariable("HOME");
        if (string.IsNullOrWhiteSpace(home))
        {
            home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        return string.IsNullOrWhiteSpace(home) ? null : home;
    }

    // The specification says to pass over a folder that is not a full path
    private static List<string> Of(string userVariable, string[] userDefault, string systemVariable, string systemDefault)
    {
        var folders = new List<string>();
        var user = Environment.GetEnvironmentVariable(userVariable);
        if (!string.IsNullOrWhiteSpace(user) && Path.IsPathRooted(user))
        {
            folders.Add(user);
        }
        else if (Home() is { } home)
        {
            folders.Add(Path.Combine([home, .. userDefault]));
        }

        var system = Environment.GetEnvironmentVariable(systemVariable);
        folders.AddRange((string.IsNullOrWhiteSpace(system) ? systemDefault : system)
            .Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(Path.IsPathRooted));
        return folders;
    }
}
