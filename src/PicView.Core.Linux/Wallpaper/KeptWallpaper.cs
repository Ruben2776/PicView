using PicView.Core.DebugTools;
using PicView.Core.FileHandling;

namespace PicView.Core.Linux.Wallpaper;

/// <summary>
/// Sets a picture that stays: a desktop on Linux reads the file it is given each time it starts, and the temp folder,
/// where PicView writes a picture with edits or in a format the desktop may not know, is emptied by then. Such a picture
/// is copied to the user's backgrounds first, which is also where GNOME puts the ones added in its settings.
/// </summary>
internal static class KeptWallpaper
{
    /// <summary>
    /// The user's own backgrounds folder.
    /// </summary>
    public static string Folder => Path.Combine(XdgFolders.Data()[0], "backgrounds");

    /// <param name="path">The picture.</param>
    /// <param name="folder">Where a copy goes.</param>
    /// <param name="name">What it is set as. A copy takes the place of the earlier one with this name.</param>
    /// <param name="set">Sets the file it is given, and returns whether the desktop took it.</param>
    public static bool Set(string path, string folder, string name, Func<string, bool> set)
    {
        if (!TempFileManager.IsInTempFolder(path))
        {
            return set(path);
        }

        Directory.CreateDirectory(folder);
        var prefix = $"picview-{name}-";
        // A new name each time, as desktops show a changed file only once its name changes
        var copy = Path.Combine(folder, $"{prefix}{Guid.NewGuid():N}{Path.GetExtension(path)}");
        File.Copy(path, copy);
        var isSet = set(copy);
        foreach (var file in isSet ? Directory.GetFiles(folder, prefix + "*") : [copy])
        {
            if (!isSet || !FilePaths.AreSame(file, copy))
            {
                Delete(file);
            }
        }

        return isSet;
    }

    private static void Delete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex)
        {
            DebugHelper.LogDebug(nameof(KeptWallpaper), nameof(Delete), ex);
        }
    }
}
