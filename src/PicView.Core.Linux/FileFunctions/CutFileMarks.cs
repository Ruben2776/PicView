using System.Text;

namespace PicView.Core.Linux.FileFunctions;

/// <summary>
/// What tells a file manager that a file on the clipboard was cut, so pasting moves it. Each has its own mark, put
/// next to the file itself, which is all that other programs read.
/// </summary>
public static class CutFileMarks
{
    /// <summary>
    /// The clipboard format the file managers of GNOME, Cinnamon, MATE and Xfce read.
    /// </summary>
    public const string GnomeFormat = "x-special/gnome-copied-files";

    /// <summary>
    /// The clipboard format KDE's file manager reads.
    /// </summary>
    public const string KdeFormat = "application/x-kde-cutselection";

    /// <summary>
    /// The content of <see cref="GnomeFormat"/>: the word cut and the file's address, without a line break at the end,
    /// which would count as another file.
    /// </summary>
    /// <param name="path">The full path of the cut file.</param>
    public static byte[] Gnome(string path) => Encoding.UTF8.GetBytes($"cut\n{new Uri(path).AbsoluteUri}");

    /// <summary>
    /// The content of <see cref="KdeFormat"/>, which only says that the file was cut.
    /// </summary>
    public static byte[] Kde() => "1"u8.ToArray();
}
