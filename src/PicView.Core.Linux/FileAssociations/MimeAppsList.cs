using System.Text;

namespace PicView.Core.Linux.FileAssociations;

/// <summary>
/// Reads and edits the text of a <c>mimeapps.list</c>, where a desktop keeps which application opens which file type
/// (freedesktop.org MIME applications associations).
/// </summary>
public static class MimeAppsList
{
    private const string DefaultsSection = "[Default Applications]";

    /// <summary>
    /// The desktop entry the text names as the default of <paramref name="mimeType"/>, the first when there are several,
    /// or null. A type listed twice has the later line, as desktops read it.
    /// </summary>
    public static string? DefaultFor(string text, string mimeType)
    {
        string? found = null;
        var isInDefaults = false;
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            if (IsDefaultOf(line, mimeType, ref isInDefaults, out var valueStart))
            {
                found = Entries(line[valueStart..]).FirstOrDefault();
            }
        }

        return found;
    }

    /// <summary>
    /// The text without <paramref name="desktopId"/> as a default of <paramref name="mimeType"/>. The other defaults of
    /// the type stay, as does all else, to the letter. A line left without any is dropped.
    /// </summary>
    public static string WithoutDefault(string text, string mimeType, string desktopId)
    {
        var result = new StringBuilder(text.Length);
        var isInDefaults = false;
        var start = 0;
        while (start < text.Length)
        {
            var lineFeed = text.IndexOf('\n', start);
            var end = lineFeed < 0 ? text.Length : lineFeed + 1;
            var line = text.AsSpan(start, end - start);
            start = end;

            var content = line.TrimEnd("\r\n");
            if (!IsDefaultOf(content, mimeType, ref isInDefaults, out var valueStart))
            {
                result.Append(line);
                continue;
            }

            var value = content[valueStart..];
            var entries = Entries(value);
            if (!entries.Contains(desktopId, StringComparer.Ordinal))
            {
                result.Append(line);
                continue;
            }

            var others = entries.Where(entry => !string.Equals(entry, desktopId, StringComparison.Ordinal)).ToArray();
            if (others.Length is 0)
            {
                continue;
            }

            var indent = value.Length - value.TrimStart().Length;
            result.Append(content[..(valueStart + indent)]).AppendJoin(';', others);
            if (value.TrimEnd().EndsWith(';'))
            {
                result.Append(';');
            }

            result.Append(line[content.Length..]);
        }

        return result.ToString();
    }

    // Whether the line, without its line break, gives the defaults of the type, and where they start. Follows the
    // sections, so it takes every line in turn
    private static bool IsDefaultOf(ReadOnlySpan<char> line, string mimeType, ref bool isInDefaults, out int valueStart)
    {
        valueStart = 0;
        var trimmed = line.Trim();
        if (trimmed.StartsWith('['))
        {
            isInDefaults = trimmed.SequenceEqual(DefaultsSection);
            return false;
        }

        var equals = line.IndexOf('=');
        if (!isInDefaults || equals < 0 || !line[..equals].Trim().Equals(mimeType, StringComparison.Ordinal))
        {
            return false;
        }

        valueStart = equals + 1;
        return true;
    }

    private static string[] Entries(ReadOnlySpan<char> value) => value.ToString()
        .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
