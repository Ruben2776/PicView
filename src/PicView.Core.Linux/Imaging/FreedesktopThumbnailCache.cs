using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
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
    private const string ThumbnailSizeKey = "Thumb::Size";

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
    ///     at a size of at least <paramref name="requestedSize" /> pixels, or null when there is none or every
    ///     cached thumbnail is stale (its stored URI, modification time or file size no longer matches the file).
    /// </summary>
    public static string? FindThumbnail(string imagePath, int requestedSize)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return null;
        }

        var sizeDirectoryIndex = GetSizeDirectoryIndex(requestedSize);
        var thumbnailsDirectory = GetThumbnailsDirectory();
        if (sizeDirectoryIndex < 0 || thumbnailsDirectory is null)
        {
            return null;
        }

        string fullPath;
        long modifiedSeconds;
        long fileLength;
        try
        {
            fullPath = Path.GetFullPath(imagePath);
            var file = new FileInfo(fullPath);
            if (!file.Exists)
            {
                return null;
            }

            fileLength = file.Length;
            modifiedSeconds = new DateTimeOffset(file.LastWriteTimeUtc).ToUnixTimeSeconds();
        }
        catch (Exception)
        {
            return null;
        }

        var uri = BuildFileUri(fullPath);
        var fileName = ComputeThumbnailFileName(uri);

        // File managers write to different size folders depending on the display scale, so try every folder
        // that is large enough (smallest first) instead of only the smallest one.
        for (var i = sizeDirectoryIndex; i < SizeDirectories.Length; i++)
        {
            var thumbnailPath = Path.Combine(thumbnailsDirectory, SizeDirectories[i].Directory, fileName);
            if (IsThumbnailOf(thumbnailPath, uri, modifiedSeconds, fileLength))
            {
                return thumbnailPath;
            }
        }

        return null;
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
    ///     Returns the name of the smallest size directory large enough for <paramref name="requestedSize" />
    ///     pixels, or null when the request is larger than the largest size.
    /// </summary>
    internal static string? GetSizeDirectory(int requestedSize)
    {
        var index = GetSizeDirectoryIndex(requestedSize);
        return index < 0 ? null : SizeDirectories[index].Directory;
    }

    internal static int GetSizeDirectoryIndex(int requestedSize)
    {
        if (requestedSize <= 0)
        {
            requestedSize = 1;
        }

        for (var i = 0; i < SizeDirectories.Length; i++)
        {
            if (requestedSize <= SizeDirectories[i].Size)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    ///     Returns whether the PNG at <paramref name="thumbnailPath" /> exists, is readable as a PNG and its
    ///     Thumb::URI, Thumb::MTime (and Thumb::Size when present) text chunks match the source file.
    /// </summary>
    internal static bool IsThumbnailOf(string thumbnailPath, string expectedUri, long expectedModifiedSeconds,
        long expectedFileLength)
    {
        try
        {
            using var stream = new FileStream(thumbnailPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return TryReadThumbnailMetadata(stream, out var metadata) &&
                   string.Equals(metadata.Uri, expectedUri, StringComparison.Ordinal) &&
                   metadata.ModifiedSeconds == expectedModifiedSeconds &&
                   !metadata.InvalidSize &&
                   (metadata.Size is not { } size || size == expectedFileLength);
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

    private static bool TryReadThumbnailMetadata(Stream stream, out ThumbnailMetadata metadata)
    {
        metadata = default;

        Span<byte> signature = stackalloc byte[8];
        if (!TryReadExactly(stream, signature) || !signature.SequenceEqual(PngSignature))
        {
            return false;
        }

        Span<byte> header = stackalloc byte[8];
        while (TryReadExactly(stream, header))
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(header);
            var chunkEnd = stream.Position + (long)length + 4;
            if (chunkEnd > stream.Length)
            {
                return false;
            }

            var type = header[4..8];
            if (type.SequenceEqual("IEND"u8))
            {
                break;
            }

            if (type.SequenceEqual("tEXt"u8) || type.SequenceEqual("zTXt"u8) || type.SequenceEqual("iTXt"u8))
            {
                if (length > MaxTextChunkLength)
                {
                    return false;
                }

                var data = new byte[length];
                if (!TryReadExactly(stream, data))
                {
                    return false;
                }

                ReadTextChunk(data, type, ref metadata);
            }
            else
            {
                stream.Position += length;
            }

            stream.Position += 4; // CRC
        }

        return metadata.Uri is not null && metadata.ModifiedSeconds.HasValue && !metadata.InvalidSize;
    }

    private static void ReadTextChunk(byte[] data, ReadOnlySpan<byte> type, ref ThumbnailMetadata metadata)
    {
        var separator = Array.IndexOf(data, (byte)0);
        if (separator <= 0)
        {
            return;
        }

        var keyword = Encoding.Latin1.GetString(data, 0, separator);
        string? value;
        if (type.SequenceEqual("tEXt"u8))
        {
            value = ReadPlainText(data, separator);
        }
        else if (type.SequenceEqual("zTXt"u8))
        {
            value = ReadCompressedText(data, separator);
        }
        else
        {
            value = ReadInternationalText(data, separator);
        }

        if (value is not null)
        {
            metadata.SetValue(keyword, value);
        }
    }

    private static string ReadPlainText(byte[] data, int separator) =>
        separator + 1 >= data.Length
            ? string.Empty
            : Encoding.Latin1.GetString(data, separator + 1, data.Length - separator - 1);

    private static string? ReadCompressedText(byte[] data, int separator)
    {
        // zTXt: keyword, NUL, compression method (must be 0), zlib-compressed Latin-1 text.
        if (separator + 1 >= data.Length || data[separator + 1] != 0)
        {
            return null;
        }

        return TryDecompress(data.AsSpan(separator + 2), out var text) ? Encoding.Latin1.GetString(text) : null;
    }

    private static string? ReadInternationalText(byte[] data, int separator)
    {
        // iTXt: keyword, NUL, compression flag, compression method, language tag, NUL,
        // translated keyword, NUL, UTF-8 text (zlib-compressed when the compression flag is 1).
        var index = separator + 1;
        if (index + 1 >= data.Length)
        {
            return null;
        }

        var compressionFlag = data[index];
        var compressionMethod = data[index + 1];
        if (compressionFlag > 1 || (compressionFlag == 1 && compressionMethod != 0))
        {
            return null;
        }

        var languageEnd = Array.IndexOf(data, (byte)0, index + 2);
        if (languageEnd < 0)
        {
            return null;
        }

        var translatedKeywordEnd = Array.IndexOf(data, (byte)0, languageEnd + 1);
        if (translatedKeywordEnd < 0)
        {
            return null;
        }

        var textStart = translatedKeywordEnd + 1;
        if (compressionFlag == 1)
        {
            return TryDecompress(data.AsSpan(textStart), out var decompressed)
                ? Encoding.UTF8.GetString(decompressed)
                : null;
        }

        return Encoding.UTF8.GetString(data, textStart, data.Length - textStart);
    }

    private static bool TryDecompress(ReadOnlySpan<byte> compressed, out byte[] text)
    {
        text = [];
        try
        {
            using var input = new MemoryStream(compressed.ToArray(), writable: false);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[4096];
            int read;
            while ((read = zlib.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + read > MaxTextChunkLength)
                {
                    return false;
                }

                output.Write(buffer, 0, read);
            }

            text = output.ToArray();
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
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

    private struct ThumbnailMetadata
    {
        public string? Uri;
        public long? ModifiedSeconds;
        public long? Size;
        public bool InvalidSize;

        public void SetValue(string keyword, string value)
        {
            switch (keyword)
            {
                case ThumbnailUriKey:
                    Uri = value;
                    break;
                case ThumbnailMTimeKey:
                    if (TryParseSeconds(value, out var modifiedSeconds))
                    {
                        ModifiedSeconds = modifiedSeconds;
                    }

                    break;
                case ThumbnailSizeKey:
                    if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var size))
                    {
                        Size = size;
                    }
                    else
                    {
                        InvalidSize = true;
                    }

                    break;
            }
        }

        // Some thumbnailers (tumbler on Xfce) write Thumb::MTime with a fractional part; compare whole seconds.
        private static bool TryParseSeconds(string value, out long seconds)
        {
            var span = value.AsSpan();
            var dot = span.IndexOf('.');
            if (dot >= 0)
            {
                span = span[..dot];
            }

            return long.TryParse(span, NumberStyles.None, CultureInfo.InvariantCulture, out seconds);
        }
    }
}