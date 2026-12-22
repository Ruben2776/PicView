using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PicView.Core.Linux.Imaging;

/// <summary>
///     Reads thumbnails from the freedesktop.org thumbnail cache, filled by file managers and thumbnailers
///     following the Thumbnail Managing Standard ($XDG_CACHE_HOME/thumbnails). Thumbnails are only looked up;
///     none are generated here.
/// </summary>
public static class FreedesktopThumbnailCache
{
    private const string ThumbnailUriKey = "Thumb::URI";
    private const string ThumbnailMTimeKey = "Thumb::MTime";

    // Characters GLib's g_filename_to_uri leaves unescaped in the path of a file URI. The cache file name is
    // the MD5 of that URI, so matching the desktop's escaping is what makes the lookup find its thumbnails.
    private const string UriPathSafeCharacters = "!$&'()*+,-./:=@_~";

    private static readonly (string Directory, int Size)[] SizeDirectories =
    [
        ("normal", 128),
        ("large", 256),
        ("x-large", 512),
        ("xx-large", 1024)
    ];

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private const int MaxTextChunkLength = 1024 * 1024;

    /// <summary>
    ///     Returns the path of the cached thumbnail the desktop has already made for <paramref name="imagePath" />
    ///     at a size of at least <paramref name="requestedSize" /> pixels, or null when there is none or the
    ///     cached thumbnail is stale (its stored URI or modification time no longer matches the file).
    /// </summary>
    public static string? FindThumbnail(string imagePath, int requestedSize)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return null;
        }

        var sizeDirectory = GetSizeDirectory(requestedSize);
        var thumbnailsDirectory = GetThumbnailsDirectory();
        if (sizeDirectory is null || thumbnailsDirectory is null)
        {
            return null;
        }

        string fullPath;
        long modifiedSeconds;
        try
        {
            fullPath = Path.GetFullPath(imagePath);
            if (!File.Exists(fullPath))
            {
                return null;
            }

            modifiedSeconds = new DateTimeOffset(File.GetLastWriteTimeUtc(fullPath)).ToUnixTimeSeconds();
        }
        catch (Exception)
        {
            return null;
        }

        var uri = BuildFileUri(fullPath);
        var thumbnailPath = Path.Combine(thumbnailsDirectory, sizeDirectory, ComputeThumbnailFileName(uri));
        return IsThumbnailOf(thumbnailPath, uri, modifiedSeconds) ? thumbnailPath : null;
    }

    /// <summary>
    ///     Builds the file:// URI the freedesktop specification hashes for the cache file name, escaping the
    ///     path the way GLib's g_filename_to_uri does.
    /// </summary>
    internal static string BuildFileUri(string absolutePath)
    {
        var builder = new StringBuilder("file://");
        foreach (var value in Encoding.UTF8.GetBytes(absolutePath))
        {
            var character = (char)value;
            if (value < 0x80 && (char.IsAsciiLetterOrDigit(character) ||
                                 UriPathSafeCharacters.Contains(character, StringComparison.Ordinal)))
            {
                builder.Append(character);
            }
            else
            {
                builder.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Returns the cache file name for a thumbnail URI: the lowercase MD5 hash of its UTF-8 bytes, with
    ///     the .png extension the specification requires.
    /// </summary>
    internal static string ComputeThumbnailFileName(string uri)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(uri));
        return string.Concat(Convert.ToHexStringLower(hash), ".png");
    }

    /// <summary>
    ///     Returns the name of the size directory holding thumbnails large enough for
    ///     <paramref name="requestedSize" /> pixels, or null when the request is larger than the largest size.
    /// </summary>
    internal static string? GetSizeDirectory(int requestedSize)
    {
        if (requestedSize <= 0)
        {
            requestedSize = 1;
        }

        foreach (var (directory, size) in SizeDirectories)
        {
            if (requestedSize <= size)
            {
                return directory;
            }
        }

        return null;
    }

    /// <summary>
    ///     Returns whether the PNG at <paramref name="thumbnailPath" /> exists, is readable as a PNG and its
    ///     Thumb::URI and Thumb::MTime text chunks match the values expected for the source file.
    /// </summary>
    internal static bool IsThumbnailOf(string thumbnailPath, string expectedUri, long expectedModifiedSeconds)
    {
        try
        {
            using var stream = new FileStream(thumbnailPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return TryReadThumbnailMetadata(stream, out var uri, out var modifiedSeconds) &&
                   string.Equals(uri, expectedUri, StringComparison.Ordinal) &&
                   modifiedSeconds == expectedModifiedSeconds;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string? GetThumbnailsDirectory()
    {
        var cacheHome = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
        if (string.IsNullOrWhiteSpace(cacheHome) || !Path.IsPathRooted(cacheHome))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrWhiteSpace(home))
            {
                return null;
            }

            cacheHome = Path.Combine(home, ".cache");
        }

        return Path.Combine(cacheHome, "thumbnails");
    }

    private static bool TryReadThumbnailMetadata(Stream stream, out string? uri, out long? modifiedSeconds)
    {
        uri = null;
        modifiedSeconds = null;

        Span<byte> signature = stackalloc byte[8];
        if (!TryReadExactly(stream, signature) || !signature.SequenceEqual(PngSignature))
        {
            return false;
        }

        Span<byte> header = stackalloc byte[8];
        while (TryReadExactly(stream, header))
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(header);
            var isText = header[4] == (byte)'t' && header[5] == (byte)'E' && header[6] == (byte)'X' && header[7] == (byte)'t';
            if (length > MaxTextChunkLength || stream.Position + length + 4 > stream.Length)
            {
                return false;
            }

            if (isText)
            {
                var data = new byte[length];
                if (!TryReadExactly(stream, data))
                {
                    return false;
                }

                ReadTextChunk(data, ref uri, ref modifiedSeconds);
            }
            else
            {
                stream.Position += length;
            }

            stream.Position += 4; // CRC

            if (header[4] == (byte)'I' && header[5] == (byte)'E' && header[6] == (byte)'N' && header[7] == (byte)'D')
            {
                break;
            }
        }

        return uri is not null && modifiedSeconds.HasValue;
    }

    private static void ReadTextChunk(byte[] data, ref string? uri, ref long? modifiedSeconds)
    {
        var separator = Array.IndexOf(data, (byte)0);
        if (separator <= 0)
        {
            return;
        }

        var keyword = Encoding.Latin1.GetString(data, 0, separator);
        if (keyword is ThumbnailUriKey)
        {
            uri = Encoding.Latin1.GetString(data, separator + 1, data.Length - separator - 1);
        }
        else if (keyword is ThumbnailMTimeKey &&
                 long.TryParse(Encoding.Latin1.GetString(data, separator + 1, data.Length - separator - 1),
                     NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            modifiedSeconds = value;
        }
    }

    private static bool TryReadExactly(Stream stream, Span<byte> buffer)
    {
        try
        {
            stream.ReadExactly(buffer);
            return true;
        }
        catch (EndOfStreamException)
        {
            return false;
        }
    }
}