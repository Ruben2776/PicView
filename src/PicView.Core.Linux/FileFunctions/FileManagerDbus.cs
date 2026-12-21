using System.Globalization;
using System.Text;

namespace PicView.Core.Linux.FileFunctions;

/// <summary>
///     Calls the freedesktop.org File Manager D-Bus interface
///     (<c>org.freedesktop.FileManager1</c>) shared by Nautilus, Dolphin, Nemo, Caja, Thunar and others.
/// </summary>
internal static class FileManagerDbus
{
    private const int TimeoutSeconds = 5;
    private const int TimeoutMs = TimeoutSeconds * 1000;

    public static bool ShowItems(string uri) =>
        TryGdbus("ShowItems", uri) || TryDbusSend("ShowItems", uri);

    public static bool ShowProperties(string uri) =>
        TryGdbus("ShowItemProperties", uri) || TryDbusSend("ShowItemProperties", uri);

    /// <summary>
    ///     Quotes a value as a GVariant text literal for the gdbus command line.
    /// </summary>
    internal static string QuoteGvariantString(string value)
    {
        var builder = new StringBuilder(value.Length + 2);
        builder.Append('\'');
        foreach (var c in value)
        {
            if (c is '\\' or '\'')
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        builder.Append('\'');
        return builder.ToString();
    }

    private static bool TryGdbus(string method, string uri)
    {
        // gdbus ships with glib and takes the URI list as a GVariant array plus an empty startup id.
        var arguments = new[]
        {
            "call",
            "--session",
            "--timeout",
            TimeoutSeconds.ToString(CultureInfo.InvariantCulture),
            "--dest",
            "org.freedesktop.FileManager1",
            "--object-path",
            "/org/freedesktop/FileManager1",
            "--method",
            $"org.freedesktop.FileManager1.{method}",
            $"[{QuoteGvariantString(uri)}]",
            "''"
        };
        return LinuxProcess.RunCapture("gdbus", arguments, TimeoutMs + 1000, out _, out _);
    }

    private static bool TryDbusSend(string method, string uri)
    {
        // dbus-send splits array:string values on commas; encode them so the URI stays one element.
        var argument = "array:string:" + uri.Replace(",", "%2C", StringComparison.Ordinal);
        var arguments = new[]
        {
            "--session",
            "--print-reply",
            $"--reply-timeout={TimeoutMs}",
            "--dest=org.freedesktop.FileManager1",
            "/org/freedesktop/FileManager1",
            $"org.freedesktop.FileManager1.{method}",
            argument,
            "string:"
        };
        return LinuxProcess.RunCapture("dbus-send", arguments, TimeoutMs + 1000, out _, out _);
    }
}