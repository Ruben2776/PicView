using System.Collections.Frozen;

namespace PicView.Core.FileHandling;

/// <summary>
/// Class that contains information about supported file extensions.
/// </summary>
public static class SupportedFiles
{
    /// <summary>
    /// List of supported file extensions.
    /// </summary>
    public static readonly string[] FileExtensions =
    [
        ".jpg",
        ".jpeg",
        ".jpe",
        ".png",
        ".apng",
        ".bmp",
        ".gif",
        ".jfif",
        ".ico",
        ".webp",
        ".wbmp",
        ".avif",
        ".psd",
        ".psb",
        ".tif",
        ".tiff",
        ".dds",
        ".tga",
        ".heic",
        ".heif",
        ".livp",
        ".hdr",
        ".xcf",
        ".jxl",
        ".jp2",
        ".qoi",
        ".thm",
        ".b64",
        ".svg",
        ".svgz",
        ".3fr",
        ".arw",
        ".cr2",
        ".cr3",
        ".crw",
        ".dcr",
        ".dng",
        ".erf",
        ".kdc",
        ".mdc",
        ".mef",
        ".mos",
        ".mrw",
        ".nef",
        ".nrw",
        ".orf",
        ".pef",
        ".raf",
        ".raw",
        ".rw2",
        ".srf",
        ".x3f",
        ".fpx",
        ".pcd",
        ".flif",
        ".pgm",
        ".ppm",
        ".cut",
        ".exr",
        ".dib",
        ".emf",
        ".wmf",
        ".wpg",
        ".pcx",
        ".xbm",
        ".xpm"
    ];

    /// <summary>
    /// List of supported archive file extensions.
    /// </summary>
    public static readonly string[] FileExtensionsArchives =
    [
        ".zip", ".7zip", ".7z", ".rar", ".cbr", ".cb7", ".cbt", ".cbz",
        ".xz", ".bzip2", ".gzip", ".tar", ".wim", ".iso", ".cab"
    ];

    private static readonly FrozenSet<string> SupportedExtensionsSet =
        FileExtensions.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> SupportedExtensionsSetLookup =
        SupportedExtensionsSet.GetAlternateLookup<ReadOnlySpan<char>>();

    private static readonly FrozenSet<string> ArchiveExtensionsSet =
        FileExtensionsArchives.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> ArchiveExtensionsSetLookup =
        ArchiveExtensionsSet.GetAlternateLookup<ReadOnlySpan<char>>();

    public static List<string> ConvertFilesToGlobFormat() =>
        FileExtensions.Select(ext => $"*{ext}").ToList();

    public static List<string> ConvertArchivesToGlobFormat() =>
        FileExtensionsArchives.Select(ext => $"*{ext}").ToList();

    // Ignores case, since cameras write IMG_1234.JPG
    private static bool IsCommonExtension(ReadOnlySpan<char> extension) =>
        extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".bmp", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".gif", StringComparison.OrdinalIgnoreCase) ||
        extension.Equals(".jfif", StringComparison.OrdinalIgnoreCase);

    /// <param name="file">File to check</param>
    extension(string file)
    {
        public bool IsCommon() => IsCommonExtension(Path.GetExtension(file.AsSpan()));

        /// <summary>
        /// Extension method to check if a file is supported.
        /// </summary>
        /// <returns>True if file is supported, False otherwise</returns>
        public bool IsSupported() =>
            SupportedExtensionsSetLookup.Contains(Path.GetExtension(file.AsSpan()));

        /// <summary>
        /// Extension method to check if a file is a supported archive.
        /// </summary>
        /// <returns>True if file is a supported archive, False otherwise</returns>
        public bool IsArchive() =>
            ArchiveExtensionsSetLookup.Contains(Path.GetExtension(file.AsSpan()));
    }

    /// <param name="fileInfo">FileInfo to check</param>
    extension(FileInfo fileInfo)
    {
        public bool IsCommon() => IsCommonExtension(Path.GetExtension(fileInfo.FullName.AsSpan()));
        
        /// <summary>
        /// Extension method to check if a `FileInfo` is supported.
        /// </summary>
        /// <returns>True if `FileInfo` is supported, False otherwise</returns>
        public bool IsSupported() =>
            SupportedExtensionsSetLookup.Contains(Path.GetExtension(fileInfo.FullName.AsSpan()));

        /// <summary>
        /// Extension method to check if a `FileInfo` is a supported archive.
        /// </summary>
        /// <returns>True if `FileInfo` is a supported archive, False otherwise</returns>
        public bool IsArchive() =>
            ArchiveExtensionsSetLookup.Contains(Path.GetExtension(fileInfo.FullName.AsSpan()));
    }
}