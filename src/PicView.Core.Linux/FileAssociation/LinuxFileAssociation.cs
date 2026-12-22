using System.Text;
using PicView.Core.FileAssociations;

namespace PicView.Core.Linux.FileAssociation;

/// <summary>
///     Registers file extensions for PicView with freedesktop.org desktop integration: the application's
///     desktop entry declares the handled MIME types and the user's mimeapps.list names PicView as their
///     handler.
///     (https://specifications.freedesktop.org/desktop-entry-spec/latest/ and
///     https://specifications.freedesktop.org/mime-apps-spec/latest/)
/// </summary>
public static class LinuxFileAssociation
{
    internal const string DesktopFileId = "picview.desktop";

    private const string DesktopEntryGroup = "Desktop Entry";
    private const string DefaultApplicationsGroup = "Default Applications";
    private const string AddedAssociationsGroup = "Added Associations";
    private const string MimeTypeKey = "MimeType";

    // The MIME types shared-mime-info resolves each extension to, so the entries written here match the
    // type the desktop queries for a file. Extensions PicView opens without a registered type are absent.
    private static readonly Dictionary<string, string> MimeTypesByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        // Normal formats
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".jpe"] = "image/jpeg",
        [".jfif"] = "image/jpeg",
        [".png"] = "image/png",
        [".bmp"] = "image/bmp",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".wbmp"] = "image/vnd.wap.wbmp",
        [".avif"] = "image/avif",
        [".ico"] = "image/vnd.microsoft.icon",
        // Graphics
        [".svg"] = "image/svg+xml",
        [".svgz"] = "image/svg+xml-compressed",
        [".psd"] = "image/vnd.adobe.photoshop",
        [".psb"] = "image/vnd.adobe.photoshop",
        [".xcf"] = "image/x-xcf",
        [".tif"] = "image/tiff",
        [".tiff"] = "image/tiff",
        [".heic"] = "image/heif",
        [".heif"] = "image/heif",
        [".jxl"] = "image/jxl",
        [".jp2"] = "image/jp2",
        [".hdr"] = "image/vnd.radiance",
        [".qoi"] = "image/qoi",
        [".dds"] = "image/x-dds",
        [".tga"] = "image/x-tga",
        [".exr"] = "image/x-exr",
        // Raw camera formats
        [".raw"] = "image/x-panasonic-rw",
        [".3fr"] = "image/x-hasselblad-3fr",
        [".arw"] = "image/x-sony-arw",
        [".cr2"] = "image/x-canon-cr2",
        [".cr3"] = "image/x-canon-cr3",
        [".crw"] = "image/x-canon-crw",
        [".dcr"] = "image/x-kodak-dcr",
        [".kdc"] = "image/x-kodak-kdc",
        [".dng"] = "image/x-adobe-dng",
        [".erf"] = "image/x-epson-erf",
        [".mdc"] = "image/x-minolta-mdc",
        [".nef"] = "image/x-nikon-nef",
        [".mef"] = "image/x-mamiya-mef",
        [".mos"] = "image/x-leaf-mos",
        [".mrw"] = "image/x-minolta-mrw",
        [".nrw"] = "image/x-nikon-nrw",
        [".orf"] = "image/x-olympus-orf",
        [".pef"] = "image/x-pentax-pef",
        [".srf"] = "image/x-sony-srf",
        [".x3f"] = "image/x-sigma-x3f",
        [".fpx"] = "image/x-kodak-fpx",
        [".pcd"] = "image/x-photo-cd",
        [".wmf"] = "image/wmf",
        [".emf"] = "image/emf",
        // Uncommon formats
        [".wpg"] = "application/x-wpg",
        [".pcx"] = "image/vnd.zbrush.pcx",
        [".xbm"] = "image/x-xbitmap",
        [".xpm"] = "image/x-xpixmap",
        [".ppm"] = "image/x-portable-pixmap",
        [".pbm"] = "image/x-portable-bitmap",
        // Archives
        [".zip"] = "application/zip",
        [".rar"] = "application/vnd.rar",
        [".gzip"] = "application/gzip",
        [".cbr"] = "application/vnd.comicbook-rar",
        [".cbz"] = "application/vnd.comicbook+zip",
        [".cb7"] = "application/x-cb7"
    };

    /// <summary>
    ///     Makes PicView the default handler for <paramref name="extension" /> by adding its MIME type to a
    ///     user-level desktop entry and naming picview.desktop first in the user's mimeapps.list.
    /// </summary>
    /// <returns>True when the extension is supported and the entries were written.</returns>
    public static bool Register(string extension, string description)
    {
        if (!TryGetMimeType(extension, out var mimeType))
        {
            return false;
        }

        try
        {
            if (!TryUpdateDesktopEntry(mimeType, associate: true, out var desktopEntryChanged))
            {
                return false;
            }

            if (!TryUpdateMimeAppsList(mimeType, associate: true))
            {
                return false;
            }

            if (desktopEntryChanged)
            {
                RefreshDesktopDatabase();
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    ///     Removes PicView as a handler for <paramref name="extension" /> from the user's mimeapps.list and
    ///     from the MIME types declared by a user-level desktop entry.
    /// </summary>
    /// <returns>True when the extension is supported and the entries were updated.</returns>
    public static bool Unregister(string extension)
    {
        if (!TryGetMimeType(extension, out var mimeType))
        {
            return false;
        }

        try
        {
            if (!TryUpdateMimeAppsList(mimeType, associate: false))
            {
                return false;
            }

            if (!TryUpdateDesktopEntry(mimeType, associate: false, out var desktopEntryChanged))
            {
                return false;
            }

            if (desktopEntryChanged)
            {
                RefreshDesktopDatabase();
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    ///     Whether the default application for <paramref name="extension" />'s MIME type is PicView, as
    ///     recorded in the first mimeapps.list that sets a default for it.
    /// </summary>
    public static bool IsAssociated(string extension)
    {
        if (!TryGetMimeType(extension, out var mimeType))
        {
            return false;
        }

        try
        {
            foreach (var path in GetMimeAppsSearchPaths())
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                var lines = File.ReadAllLines(path);
                var defaults = ReadListValue(lines, DefaultApplicationsGroup, mimeType);
                if (defaults is { Count: > 0 })
                {
                    return string.Equals(defaults[0], DesktopFileId, StringComparison.OrdinalIgnoreCase);
                }
            }
        }
        catch (Exception)
        {
            // Unreadable files are treated as having no entry.
        }

        return false;
    }

    internal static bool TryGetMimeType(string? extension, out string mimeType)
    {
        mimeType = string.Empty;
        var normalized = NormalizeExtension(extension);
        if (normalized is null || !MimeTypesByExtension.TryGetValue(normalized, out var found))
        {
            return false;
        }

        mimeType = found;
        return true;
    }

    internal static string? NormalizeExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return null;
        }

        var normalized = extension.Trim().ToLowerInvariant();
        if (normalized[0] != '.')
        {
            normalized = "." + normalized;
        }

        return normalized.Length > 1 ? normalized : null;
    }

    #region Desktop entry

    private static bool TryUpdateDesktopEntry(string mimeType, bool associate, out bool changed)
    {
        changed = false;
        var userEntryPath = Path.Combine(GetApplicationsDirectory(), DesktopFileId);
        List<string> lines;

        if (File.Exists(userEntryPath))
        {
            lines = [.. File.ReadAllLines(userEntryPath)];
        }
        else if (TryFindBaseDesktopEntry(out var baseLines) && FindGroup(baseLines, DesktopEntryGroup) >= 0)
        {
            lines = [.. baseLines];
        }
        else if (associate)
        {
            lines = CreateDefaultDesktopEntry();
        }
        else
        {
            // No desktop entry declares anything, so there is nothing to remove
            return true;
        }

        if (FindGroup(lines, DesktopEntryGroup) < 0)
        {
            if (!associate)
            {
                return true;
            }

            lines = CreateDefaultDesktopEntry();
        }

        // Leaving an installed entry untouched when it already declares the type keeps user overrides minimal
        if (!SetMimeType(lines, mimeType, associate))
        {
            return true;
        }

        if (!TryWriteLines(userEntryPath, lines))
        {
            return false;
        }

        changed = true;
        return true;
    }

    private static bool TryFindBaseDesktopEntry(out string[] lines)
    {
        foreach (var directory in GetDataDirectories())
        {
            var path = Path.Combine(directory, "applications", DesktopFileId);
            try
            {
                if (File.Exists(path))
                {
                    lines = File.ReadAllLines(path);
                    return true;
                }
            }
            catch (Exception)
            {
                // Try the next directory.
            }
        }

        lines = [];
        return false;
    }

    private static List<string> CreateDefaultDesktopEntry() =>
    [
        "[Desktop Entry]",
        "Type=Application",
        "Version=1.5",
        "Name=PicView",
        "GenericName=Image Viewer",
        "Comment=Fast, free and fully customizable picture viewer",
        $"Exec={QuoteExecArgument(GetExecutablePath())} %F",
        "Icon=picview",
        "Terminal=false",
        "Categories=Graphics;Viewer;Photography;",
        "StartupNotify=true",
        "StartupWMClass=PicView"
    ];

    private static string GetExecutablePath()
    {
        var processPath = Environment.ProcessPath;
        return string.IsNullOrWhiteSpace(processPath) ? "picview" : processPath;
    }

    /// <summary>
    ///     Quotes an absolute path for the desktop entry <c>Exec</c> key: reserved characters require double
    ///     quotes, and <c>"</c>, <c>`</c>, <c>$</c>, <c>\</c> and <c>%</c> are escaped inside them.
    /// </summary>
    internal static string QuoteExecArgument(string argument)
    {
        const string reservedCharacters = "\"'\\><~|&;$*?#()`";

        // A literal percent sign is written as %% in the Exec key
        var escaped = argument.Replace("%", "%%", StringComparison.Ordinal);
        if (!escaped.Any(character => char.IsWhiteSpace(character) || reservedCharacters.Contains(character)))
        {
            return escaped;
        }

        var builder = new StringBuilder(escaped.Length + 2);
        builder.Append('"');
        foreach (var character in escaped)
        {
            if (character is '"' or '`' or '$' or '\\')
            {
                builder.Append('\\');
            }

            builder.Append(character);
        }

        builder.Append('"');
        return builder.ToString();
    }

    /// <summary>
    ///     Adds <paramref name="mimeType" /> to, or removes it from, the <c>MimeType</c> key of the
    ///     <c>[Desktop Entry]</c> group. Returns whether the lines changed.
    /// </summary>
    private static bool SetMimeType(List<string> lines, string mimeType, bool associate)
    {
        var groupStart = FindGroup(lines, DesktopEntryGroup);
        if (groupStart < 0)
        {
            return false;
        }

        var groupEnd = FindGroupEnd(lines, groupStart);
        var mimeLineIndex = -1;
        for (var i = groupStart + 1; i < groupEnd; i++)
        {
            var separator = lines[i].IndexOf('=');
            if (separator > 0 && string.Equals(lines[i][..separator].Trim(), MimeTypeKey, StringComparison.Ordinal))
            {
                mimeLineIndex = i;
                break;
            }
        }

        var current = mimeLineIndex >= 0
            ? SplitList(lines[mimeLineIndex][(lines[mimeLineIndex].IndexOf('=') + 1)..])
            : [];

        if (associate)
        {
            if (current.Contains(mimeType, StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }

            current.Add(mimeType);
            var mimeLine = MimeTypeKey + "=" + FormatList(current);
            if (mimeLineIndex >= 0)
            {
                lines[mimeLineIndex] = mimeLine;
            }
            else
            {
                lines.Insert(groupEnd, mimeLine);
            }

            return true;
        }

        if (mimeLineIndex < 0 || current.RemoveAll(value =>
                string.Equals(value, mimeType, StringComparison.OrdinalIgnoreCase)) == 0)
        {
            return false;
        }

        if (current.Count == 0)
        {
            lines.RemoveAt(mimeLineIndex);
        }
        else
        {
            lines[mimeLineIndex] = MimeTypeKey + "=" + FormatList(current);
        }

        return true;
    }

    #endregion

    #region mimeapps.list

    private static bool TryUpdateMimeAppsList(string mimeType, bool associate)
    {
        var path = Path.Combine(GetConfigHome(), "mimeapps.list");
        var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : [];
        var defaultsChanged = UpdateAssociationList(lines, DefaultApplicationsGroup, mimeType, associate);
        var addedChanged = UpdateAssociationList(lines, AddedAssociationsGroup, mimeType, associate);
        if (!defaultsChanged && !addedChanged)
        {
            return true;
        }

        return TryWriteLines(path, lines);
    }

    /// <summary>
    ///     Updates the <paramref name="groupName" /> entry for <paramref name="mimeType" /> so that
    ///     picview.desktop is listed first, or removes it when unassociating. Returns whether the lines changed.
    /// </summary>
    private static bool UpdateAssociationList(List<string> lines, string groupName, string mimeType, bool associate)
    {
        var groupStart = FindGroup(lines, groupName);
        if (groupStart < 0)
        {
            if (!associate)
            {
                return false;
            }

            if (lines.Count > 0 && lines[^1].Trim().Length > 0)
            {
                lines.Add(string.Empty);
            }

            lines.Add($"[{groupName}]");
            lines.Add($"{mimeType}={FormatList([DesktopFileId])}");
            return true;
        }

        var groupEnd = FindGroupEnd(lines, groupStart);
        var keyLineIndex = -1;
        for (var i = groupStart + 1; i < groupEnd; i++)
        {
            var separator = lines[i].IndexOf('=');
            if (separator > 0 && string.Equals(lines[i][..separator].Trim(), mimeType, StringComparison.OrdinalIgnoreCase))
            {
                keyLineIndex = i;
                break;
            }
        }

        if (associate)
        {
            var current = keyLineIndex >= 0 ? SplitList(lines[keyLineIndex][(lines[keyLineIndex].IndexOf('=') + 1)..]) : [];
            var updated = new List<string> { DesktopFileId };
            updated.AddRange(current.Where(value =>
                !string.Equals(value, DesktopFileId, StringComparison.OrdinalIgnoreCase)));

            if (keyLineIndex >= 0 && updated.SequenceEqual(current, StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }

            var entry = $"{mimeType}={FormatList(updated)}";
            if (keyLineIndex >= 0)
            {
                lines[keyLineIndex] = entry;
            }
            else
            {
                lines.Insert(groupEnd, entry);
            }

            return true;
        }

        if (keyLineIndex < 0)
        {
            return false;
        }

        var existing = SplitList(lines[keyLineIndex][(lines[keyLineIndex].IndexOf('=') + 1)..]);
        var remaining = existing.Where(value =>
            !string.Equals(value, DesktopFileId, StringComparison.OrdinalIgnoreCase)).ToList();
        if (remaining.Count == existing.Count)
        {
            return false;
        }

        if (remaining.Count == 0)
        {
            lines.RemoveAt(keyLineIndex);
        }
        else
        {
            lines[keyLineIndex] = $"{mimeType}={FormatList(remaining)}";
        }

        return true;
    }

    private static List<string>? ReadListValue(IReadOnlyList<string> lines, string groupName, string key)
    {
        var groupStart = FindGroup(lines, groupName);
        if (groupStart < 0)
        {
            return null;
        }

        var groupEnd = FindGroupEnd(lines, groupStart);
        for (var i = groupStart + 1; i < groupEnd; i++)
        {
            var separator = lines[i].IndexOf('=');
            if (separator > 0 && string.Equals(lines[i][..separator].Trim(), key, StringComparison.OrdinalIgnoreCase))
            {
                return SplitList(lines[i][(separator + 1)..]);
            }
        }

        return null;
    }

    #endregion

    #region Shared file helpers

    private static int FindGroup(IReadOnlyList<string> lines, string groupName)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            if (line.Length >= 2 && line[0] == '[' && line[^1] == ']' &&
                string.Equals(line[1..^1], groupName, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private static int FindGroupEnd(IReadOnlyList<string> lines, int groupStart)
    {
        for (var i = groupStart + 1; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            if (line.Length >= 2 && line[0] == '[' && line[^1] == ']')
            {
                return i;
            }
        }

        return lines.Count;
    }

    private static List<string> SplitList(string value)
    {
        var items = new List<string>();
        foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.Length > 0)
            {
                items.Add(part);
            }
        }

        return items;
    }

    private static string FormatList(IEnumerable<string> values) => string.Concat(values.Select(value => value + ";"));

    private static bool TryWriteLines(string path, IReadOnlyList<string> lines)
    {
        string? tempPath = null;
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var contents = lines.Count == 0 ? string.Empty : string.Join('\n', lines) + "\n";
            tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tempPath, contents, new UTF8Encoding(false));
            File.Move(tempPath, path, overwrite: true);
            tempPath = null;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            if (tempPath is not null)
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch (Exception)
                {
                    // The temporary file could not be removed; it is harmless.
                }
            }
        }
    }

    #endregion

    #region XDG directories

    internal static string GetApplicationsDirectory() => Path.Combine(GetDataHome(), "applications");

    internal static string GetDataHome() => GetXdgDirectory("XDG_DATA_HOME", ".local", "share");

    internal static string GetConfigHome() => GetXdgDirectory("XDG_CONFIG_HOME", ".config");

    private static string GetXdgDirectory(string variable, params string[] fallback)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        if (!string.IsNullOrWhiteSpace(value) && Path.IsPathRooted(value))
        {
            return value;
        }

        var path = Environment.GetEnvironmentVariable("HOME");
        if (string.IsNullOrWhiteSpace(path))
        {
            path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        foreach (var part in fallback)
        {
            path = Path.Combine(path, part);
        }

        return path;
    }

    /// <summary>
    ///     Data directories in XDG search order: the user data home followed by <c>XDG_DATA_DIRS</c>.
    /// </summary>
    internal static IReadOnlyList<string> GetDataDirectories()
    {
        var directories = new List<string> { GetDataHome() };
        var dataDirs = Environment.GetEnvironmentVariable("XDG_DATA_DIRS");
        if (string.IsNullOrWhiteSpace(dataDirs))
        {
            dataDirs = "/usr/local/share:/usr/share";
        }

        foreach (var directory in dataDirs.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Path.IsPathRooted(directory))
            {
                directories.Add(directory);
            }
        }

        return directories;
    }

    /// <summary>
    ///     mimeapps.list locations in the precedence order of the MIME applications associations spec.
    /// </summary>
    internal static IReadOnlyList<string> GetMimeAppsSearchPaths()
    {
        var paths = new List<string> { Path.Combine(GetConfigHome(), "mimeapps.list") };

        var configDirs = Environment.GetEnvironmentVariable("XDG_CONFIG_DIRS");
        if (string.IsNullOrWhiteSpace(configDirs))
        {
            configDirs = "/etc/xdg";
        }

        foreach (var directory in configDirs.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Path.IsPathRooted(directory))
            {
                paths.Add(Path.Combine(directory, "mimeapps.list"));
            }
        }

        foreach (var directory in GetDataDirectories())
        {
            var applicationsDirectory = Path.Combine(directory, "applications");
            paths.Add(Path.Combine(applicationsDirectory, "mimeapps.list"));
            paths.Add(Path.Combine(applicationsDirectory, "defaults.list"));
        }

        return paths;
    }

    private static void RefreshDesktopDatabase()
    {
        try
        {
            LinuxProcess.RunCapture("update-desktop-database", ["-q", GetApplicationsDirectory()], 3000,
                out _, out _);
        }
        catch (Exception)
        {
            // The tool is optional; the written entries are valid without the refreshed cache.
        }
    }

    #endregion
}
