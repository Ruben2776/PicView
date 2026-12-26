using PicView.Core.DebugTools;
using PicView.Core.FileAssociations;
using PicView.Core.FileHandling;

namespace PicView.Core.Linux.FileAssociations;

/// <summary>
/// Makes PicView the application the desktop opens a file type with. A desktop goes by the type and not by the extension,
/// so the extensions of one type are chosen together. Needs PicView's desktop entry, which the installer and the package
/// put in place.
/// </summary>
/// <param name="configFolders">The XDG config folders, the user's first.</param>
/// <param name="dataFolders">The XDG data folders, the user's first.</param>
/// <param name="currentDesktop">The names of the running desktop, as in <c>XDG_CURRENT_DESKTOP</c>.</param>
/// <param name="makeDefault">Makes PicView the default of a type. Returns whether it worked.</param>
public sealed class LinuxFileAssociationService(
    IReadOnlyList<string> configFolders,
    IReadOnlyList<string> dataFolders,
    string currentDesktop,
    Func<string, bool> makeDefault) : IFileAssociationService
{
    private const string DesktopId = "picview.desktop";
    private const string ListName = "mimeapps.list";
    private const int XdgMimeTimeoutMs = 10_000;

    private readonly Lazy<MimeTypes> _types = new(() => new MimeTypes(dataFolders));

    public LinuxFileAssociationService() : this(XdgFolders.Config(), XdgFolders.Data(),
        Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? string.Empty, MakeDefault)
    {
    }

    /// <inheritdoc />
    public bool IsAvailable =>
        dataFolders.Any(static folder => File.Exists(Path.Combine(folder, "applications", DesktopId)));

    /// <summary>
    /// The common file types the desktop knows, with the extensions of one type as one entry. Ticked are the ones PicView
    /// opens now, and the others are left as they are until the user chooses them.
    /// </summary>
    public IReadOnlyList<FileTypeGroup> FileTypes()
    {
        var lists = ReadLists();
        var entryOfType = new Dictionary<string, Entry>(StringComparer.Ordinal);
        var groups = new List<FileTypeGroup>();
        foreach (var group in FileTypeGroupHelper.GetFileTypes())
        {
            var entries = new List<Entry>();
            foreach (var item in group.FileTypes)
            {
                var added = new Entry(item.Description);
                foreach (var extension in item.Extension.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries))
                {
                    if (_types.Value.For(extension) is { } type)
                    {
                        entryOfType.TryAdd(type, added);
                        entryOfType[type].Add(extension, type);
                    }
                }

                if (added.Extensions.Count > 0)
                {
                    entries.Add(added);
                }
            }

            if (entries.Count > 0)
            {
                groups.Add(new FileTypeGroup(group.Name, entries.Select(entry => entry.ToItem(lists)), null));
            }

            group.Dispose();
        }

        return groups;
    }

    /// <inheritdoc />
    public Task<bool> RegisterFileAssociation(string extension, string description) => Task.Run(() =>
        _types.Value.For(extension) is { } type && (IsDefault(ReadLists(), type) || makeDefault(type)));

    /// <summary>
    /// Takes PicView out of the user's own lists, so the desktop falls back to the application it had before or to its own
    /// choice. The rest of the lists stays as it is.
    /// </summary>
    public async Task<bool> UnregisterFileAssociation(string extension)
    {
        if (_types.Value.For(extension) is not { } type)
        {
            return false;
        }

        try
        {
            foreach (var path in ListPaths(true).Where(File.Exists))
            {
                var text = await File.ReadAllTextAsync(path).ConfigureAwait(false);
                var without = MimeAppsList.WithoutDefault(text, type, DesktopId);
                if (!string.Equals(text, without, StringComparison.Ordinal))
                {
                    await AtomicFile.WriteAllTextAsync(path, without).ConfigureAwait(false);
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(LinuxFileAssociationService), nameof(UnregisterFileAssociation), ex);
            return false;
        }
    }

    /// <inheritdoc />
    public Task<bool> IsFileAssociated(string extension) =>
        Task.Run(() => _types.Value.For(extension) is { } type && IsDefault(ReadLists(), type));

    // The first list that has a default for the type decides
    private static bool IsDefault(IReadOnlyList<string> lists, string type) =>
        lists.Select(text => MimeAppsList.DefaultFor(text, type)).FirstOrDefault(static id => id is not null) is DesktopId;

    private List<string> ReadLists()
    {
        var lists = new List<string>();
        foreach (var path in ListPaths(false))
        {
            try
            {
                if (File.Exists(path))
                {
                    lists.Add(File.ReadAllText(path));
                }
            }
            catch (Exception ex)
            {
                DebugHelper.LogDebug(nameof(LinuxFileAssociationService), nameof(ReadLists), ex);
            }
        }

        return lists;
    }

    // In the order desktops read them: a folder's list for the running desktop, then its common one
    private IEnumerable<string> ListPaths(bool onlyTheUsers)
    {
        var names = currentDesktop
            .Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(static desktop => $"{desktop.ToLowerInvariant()}-{ListName}")
            .Append(ListName)
            .ToArray();
        var folders = Folders(configFolders)
            .Concat(Folders(dataFolders).Select(static folder => Path.Combine(folder, "applications")));
        return folders.SelectMany(folder => names.Select(name => Path.Combine(folder, name)));

        IEnumerable<string> Folders(IReadOnlyList<string> all) => onlyTheUsers ? all.Take(1) : all;
    }

    private static bool MakeDefault(string type)
    {
        // xdg-mime does not make the folder it writes to
        Directory.CreateDirectory(XdgFolders.Config()[0]);
        return LinuxProcess.RunCapture("xdg-mime", ["default", DesktopId, type], XdgMimeTimeoutMs, out _, out _);
    }

    // The extensions of one description, and the types they are
    private sealed class Entry(string description)
    {
        private readonly HashSet<string> _types = new(StringComparer.Ordinal);

        public List<string> Extensions { get; } = [];

        public void Add(string extension, string type)
        {
            _types.Add(type);
            if (!Extensions.Contains(extension, StringComparer.Ordinal))
            {
                Extensions.Add(extension);
            }
        }

        public FileTypeItem ToItem(IReadOnlyList<string> lists) =>
            new(description, [.. Extensions], _types.All(type => IsDefault(lists, type)) ? true : null);
    }
}
