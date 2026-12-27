using System.Text;

namespace PicView.Core.Linux.DragAndDrop;

/// <summary>
/// The files a program is given in a drag, as Linux desktops pass them.
/// </summary>
public static class UriList
{
    /// <summary>
    /// The name of the format.
    /// </summary>
    public const string MimeType = "text/uri-list";

    /// <summary>
    /// The list with one file in it: its address and the line break that ends each one.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    public static byte[] Of(string path) => Encoding.UTF8.GetBytes($"{new Uri(path).AbsoluteUri}\r\n");
}
