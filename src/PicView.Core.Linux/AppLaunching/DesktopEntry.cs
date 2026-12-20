using System.Text;

namespace PicView.Core.Linux.AppLaunching;

/// <summary>
///     A freedesktop.org desktop entry read from an applications directory
///     (https://specifications.freedesktop.org/desktop-entry-spec/latest/).
/// </summary>
public sealed class DesktopEntry
{
    public string DesktopFilePath { get; private init; } = string.Empty;

    public string Name { get; private init; } = string.Empty;

    public string Exec { get; private init; } = string.Empty;

    public string Icon { get; private init; } = string.Empty;

    public string[] MimeTypes { get; private init; } = [];

    public bool NoDisplay { get; private init; }

    public bool Hidden { get; private init; }

    public bool Terminal { get; private init; }

    public static bool TryLoad(string desktopFilePath, out DesktopEntry entry)
    {
        entry = null!;
        try
        {
            if (!File.Exists(desktopFilePath))
            {
                return false;
            }

            var parsed = Parse(desktopFilePath, File.ReadLines(desktopFilePath));
            if (parsed is null)
            {
                return false;
            }

            entry = parsed;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    ///     Expands the <c>Exec</c> key for a single file into the command line that should be started.
    /// </summary>
    public string[] GetLaunchArguments(string filePath)
    {
        var tokens = TokenizeExec(Exec);
        var arguments = new List<string>(tokens.Count + 2);
        foreach (var token in tokens)
        {
            ExpandToken(token, filePath, arguments);
        }

        return arguments.ToArray();
    }

    internal static DesktopEntry? Parse(string desktopFilePath, IEnumerable<string> lines)
    {
        string? name = null, exec = null, icon = null, type = null, mimeType = null;
        var noDisplay = false;
        var hidden = false;
        var terminal = false;
        var inDesktopEntry = false;
        var groupSeen = false;

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                inDesktopEntry = string.Equals(line, "[Desktop Entry]", StringComparison.Ordinal);
                if (inDesktopEntry)
                {
                    groupSeen = true;
                }

                continue;
            }

            if (!inDesktopEntry)
            {
                continue;
            }

            var separator = line.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            var key = line[..separator].Trim();
            var value = Unescape(line[(separator + 1)..].Trim());
            switch (key)
            {
                case "Type":
                    type = value;
                    break;
                case "Name":
                    name = value;
                    break;
                case "Exec":
                    exec = value;
                    break;
                case "Icon":
                    icon = value;
                    break;
                case "MimeType":
                    mimeType = value;
                    break;
                case "NoDisplay":
                    noDisplay = IsTrue(value);
                    break;
                case "Hidden":
                    hidden = IsTrue(value);
                    break;
                case "Terminal":
                    terminal = IsTrue(value);
                    break;
            }
        }

        if (!groupSeen || !string.Equals(type, "Application", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(exec))
        {
            return null;
        }

        var mimeTypes = string.IsNullOrWhiteSpace(mimeType)
            ? []
            : mimeType.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return new DesktopEntry
        {
            DesktopFilePath = desktopFilePath,
            Name = name,
            Exec = exec,
            Icon = icon ?? string.Empty,
            MimeTypes = mimeTypes,
            NoDisplay = noDisplay,
            Hidden = hidden,
            Terminal = terminal
        };
    }

    private static bool IsTrue(string value) =>
        string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "1", StringComparison.Ordinal);

    private static string Unescape(string value)
    {
        if (!value.Contains('\\', StringComparison.Ordinal))
        {
            return value;
        }

        var builder = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c != '\\' || i + 1 >= value.Length)
            {
                builder.Append(c);
                continue;
            }

            var next = value[++i];
            builder.Append(next switch
            {
                's' => ' ',
                'n' => '\n',
                't' => '\t',
                'r' => '\r',
                '\\' => '\\',
                _ => next
            });
        }

        return builder.ToString();
    }

    private static List<string> TokenizeExec(string exec)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        var hasToken = false;

        for (var i = 0; i < exec.Length; i++)
        {
            var c = exec[i];
            if (inQuotes)
            {
                if (c == '\\' && i + 1 < exec.Length && exec[i + 1] is '"' or '`' or '$' or '\\')
                {
                    current.Append(exec[++i]);
                }
                else if (c == '"')
                {
                    inQuotes = false;
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (char.IsWhiteSpace(c))
            {
                if (hasToken)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                    hasToken = false;
                }
            }
            else if (c == '"')
            {
                inQuotes = true;
                hasToken = true;
            }
            else if (c == '\\' && i + 1 < exec.Length)
            {
                current.Append(exec[++i]);
                hasToken = true;
            }
            else
            {
                current.Append(c);
                hasToken = true;
            }
        }

        if (hasToken)
        {
            tokens.Add(current.ToString());
        }

        return tokens;
    }

    private void ExpandToken(string token, string filePath, List<string> arguments)
    {
        // Field codes that stand for the file itself expand to the path as its own argument
        if (token is "%f" or "%F" or "%u" or "%U")
        {
            arguments.Add(filePath);
            return;
        }

        // "%i" expands to two arguments: --icon <icon>, or nothing when no icon is declared
        if (string.Equals(token, "%i", StringComparison.Ordinal))
        {
            if (!string.IsNullOrEmpty(Icon))
            {
                arguments.Add("--icon");
                arguments.Add(Icon);
            }

            return;
        }

        if (!token.Contains('%', StringComparison.Ordinal))
        {
            arguments.Add(token);
            return;
        }

        var builder = new StringBuilder(token.Length);
        for (var i = 0; i < token.Length; i++)
        {
            var c = token[i];
            if (c != '%' || i + 1 >= token.Length)
            {
                builder.Append(c);
                continue;
            }

            var code = token[++i];
            switch (code)
            {
                case '%':
                    builder.Append('%');
                    break;
                case 'f':
                case 'F':
                case 'u':
                case 'U':
                    builder.Append(filePath);
                    break;
                case 'i':
                    builder.Append(Icon);
                    break;
                case 'c':
                    builder.Append(Name);
                    break;
                case 'k':
                    builder.Append(DesktopFilePath);
                    break;
                // Unknown and deprecated field codes are removed
            }
        }

        if (builder.Length > 0)
        {
            arguments.Add(builder.ToString());
        }
    }
}