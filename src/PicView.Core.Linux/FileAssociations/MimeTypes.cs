using System.Globalization;
using PicView.Core.DebugTools;

namespace PicView.Core.Linux.FileAssociations;

/// <summary>
/// The file type names the desktop gives to file extensions, such as <c>image/jpeg</c> for <c>.jpg</c>, read from the
/// shared MIME database.
/// </summary>
/// <param name="dataFolders">The XDG data folders, the most important first. Ones without a database are passed over.</param>
public sealed class MimeTypes(IEnumerable<string> dataFolders)
{
    // The weight a pattern without one has
    private const int DefaultWeight = 50;

    private readonly Dictionary<string, (int Weight, string Type)> _types = Read(dataFolders);

    /// <summary>
    /// The type of files with this extension, given with or without its period, or null when the desktop knows none.
    /// </summary>
    public string? For(string extension) =>
        _types.TryGetValue(extension.TrimStart('.').ToLowerInvariant(), out var found) ? found.Type : null;

    private static Dictionary<string, (int Weight, string Type)> Read(IEnumerable<string> dataFolders)
    {
        var types = new Dictionary<string, (int Weight, string Type)>(StringComparer.Ordinal);
        foreach (var folder in dataFolders)
        {
            var path = Path.Combine(folder, "mime", "globs2");
            if (!File.Exists(path))
            {
                continue;
            }

            try
            {
                foreach (var line in File.ReadLines(path))
                {
                    Add(types, line);
                }
            }
            catch (Exception ex)
            {
                DebugHelper.LogDebug(nameof(MimeTypes), nameof(Read), ex);
            }
        }

        return types;
    }

    // A line is weight:type:pattern, with flags after another colon. Only patterns that are an extension count
    private static void Add(Dictionary<string, (int Weight, string Type)> types, string line)
    {
        var parts = line.Split(':');
        if (parts.Length < 3 || line.StartsWith('#') || !parts[2].StartsWith("*.", StringComparison.Ordinal))
        {
            return;
        }

        var extension = parts[2][2..];
        if (extension.Length is 0 || extension.AsSpan().ContainsAny('*', '?', '['))
        {
            return;
        }

        var weight = int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var read)
            ? read
            : DefaultWeight;
        // The first of the same weight stays, as the more important folder comes first
        if (!types.TryGetValue(extension, out var known) || known.Weight < weight)
        {
            types[extension] = (weight, parts[1]);
        }
    }
}
