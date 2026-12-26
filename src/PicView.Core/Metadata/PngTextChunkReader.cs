using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using PicView.Core.DebugTools;

namespace PicView.Core.Metadata;

/// <summary>
/// Minimal PNG chunk walker that extracts the textual chunks (tEXt, zTXt, iTXt).
/// Stable Diffusion tooling stores its AI Metadata there, and ImageMagick's
/// ping mode does not reliably surface them, so they are read straight from the file.
/// </summary>
internal static class PngTextChunkReader
{
    internal static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// Largest single text chunk that will be decoded. ComfyUI workflows run to a few
    /// hundred KB; anything beyond this is treated as junk rather than allocated.
    /// </summary>
    private const int MaxChunkLength = 16 * 1024 * 1024;

    /// <summary>
    /// Largest text that compressed data may inflate to, the same as <see cref="MaxChunkLength"/>. A few KB of
    /// crafted data can otherwise inflate to gigabytes.
    /// </summary>
    internal const int MaxInflatedLength = MaxChunkLength;

    public static bool IsPng(Stream stream)
    {
        if (!stream.CanSeek || stream.Length < 8)
        {
            return false;
        }

        Span<byte> header = stackalloc byte[8];
        stream.Position = 0;
        stream.ReadExactly(header);
        stream.Position = 0;
        return header.SequenceEqual(Signature);
    }

    /// <summary>
    /// Reads every text chunk into a keyword/value map. Returns null when the file is not
    /// a PNG or carries no text chunks. The first occurrence of a keyword wins.
    /// </summary>
    public static Dictionary<string, string>? Read(Stream stream)
    {
        try
        {
            if (!IsPng(stream))
            {
                return null;
            }

            Dictionary<string, string>? results = null;
            stream.Position = 8;

            Span<byte> chunkHeader = stackalloc byte[8];
            while (stream.Position + 8 <= stream.Length)
            {
                stream.ReadExactly(chunkHeader);
                var length = BinaryPrimitives.ReadUInt32BigEndian(chunkHeader[..4]);
                // Compared as bytes: a PNG has one chunk per block of image data, and none of those needs a string
                ReadOnlySpan<byte> type = chunkHeader[4..];

                if (type.SequenceEqual("IEND"u8))
                {
                    break;
                }

                // 4 trailing CRC bytes follow every chunk's data.
                if (length > MaxChunkLength || stream.Position + length + 4 > stream.Length)
                {
                    break;
                }

                var isText = type.SequenceEqual("tEXt"u8);
                var isCompressedText = type.SequenceEqual("zTXt"u8);
                if (isText || isCompressedText || type.SequenceEqual("iTXt"u8))
                {
                    (string Keyword, string Text)? entry;

                    // Only the decoded strings leave this block, so the chunk is read into a pooled array. A rented
                    // array is longer than asked for, which is why every decoder is handed the slice
                    var rented = ArrayPool<byte>.Shared.Rent((int)length);
                    try
                    {
                        var data = new ArraySegment<byte>(rented, 0, (int)length);
                        stream.ReadExactly(data);

                        entry = isText ? DecodeText(data)
                            : isCompressedText ? DecodeCompressedText(data)
                            : DecodeInternationalText(data);
                    }
                    finally
                    {
                        ArrayPool<byte>.Shared.Return(rented);
                    }

                    if (entry is not null)
                    {
                        results ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        results.TryAdd(entry.Value.Keyword, entry.Value.Text);
                    }

                    stream.Position += 4;
                }
                else
                {
                    stream.Position += length + 4;
                }
            }

            return results;
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(PngTextChunkReader), nameof(Read), e);
            return null;
        }
    }

    /// <summary>tEXt: keyword, null separator, then Latin-1 text.</summary>
    private static (string Keyword, string Text)? DecodeText(ReadOnlySpan<byte> data)
    {
        var separator = data.IndexOf((byte)0);
        if (separator <= 0)
        {
            return null;
        }

        var keyword = Encoding.Latin1.GetString(data[..separator]);
        var text = Encoding.Latin1.GetString(data[(separator + 1)..]);
        return (keyword, text);
    }

    /// <summary>zTXt: keyword, null separator, compression method, then zlib-deflated Latin-1 text.</summary>
    private static (string Keyword, string Text)? DecodeCompressedText(ArraySegment<byte> chunk)
    {
        ReadOnlySpan<byte> data = chunk;
        var separator = data.IndexOf((byte)0);
        if (separator <= 0 || data.Length < separator + 2)
        {
            return null;
        }

        // 0 is the only compression method PNG defines.
        if (data[separator + 1] != 0)
        {
            return null;
        }

        var keyword = Encoding.Latin1.GetString(data[..separator]);
        var text = Inflate(chunk.Slice(separator + 2), Encoding.Latin1);
        return text is null ? null : (keyword, text);
    }

    /// <summary>
    /// iTXt: keyword, null, compression flag, compression method, language tag, null,
    /// translated keyword, null, then UTF-8 text that is deflated when the flag is set.
    /// </summary>
    private static (string Keyword, string Text)? DecodeInternationalText(ArraySegment<byte> chunk)
    {
        ReadOnlySpan<byte> data = chunk;
        var separator = data.IndexOf((byte)0);
        if (separator <= 0 || data.Length < separator + 3)
        {
            return null;
        }

        var keyword = Encoding.Latin1.GetString(data[..separator]);
        var isCompressed = data[separator + 1] != 0;
        var compressionMethod = data[separator + 2];

        var languageEnd = IndexOfNull(data, separator + 3);
        if (languageEnd < 0)
        {
            return null;
        }

        var translatedEnd = IndexOfNull(data, languageEnd + 1);
        if (translatedEnd < 0)
        {
            return null;
        }

        if (!isCompressed)
        {
            return (keyword, Encoding.UTF8.GetString(data[(translatedEnd + 1)..]));
        }

        if (compressionMethod != 0)
        {
            return null;
        }

        var text = Inflate(chunk.Slice(translatedEnd + 1), Encoding.UTF8);
        return text is null ? null : (keyword, text);
    }

    /// <summary>
    /// The index in <paramref name="data"/> of the first null byte at or after <paramref name="start"/>, or -1.
    /// </summary>
    private static int IndexOfNull(ReadOnlySpan<byte> data, int start)
    {
        var index = data[start..].IndexOf((byte)0);
        return index < 0 ? -1 : start + index;
    }

    /// <summary>
    /// Inflates <paramref name="compressed"/> into text. It takes the array rather than a span because a stream can
    /// wrap an array without copying it.
    /// </summary>
    private static string? Inflate(ArraySegment<byte> compressed, Encoding encoding)
    {
        try
        {
            using var input = new MemoryStream(compressed.Array!, compressed.Offset, compressed.Count, writable: false);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            return ReadTextAtMost(zlib, MaxInflatedLength, encoding);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(PngTextChunkReader), nameof(Inflate), e);
            return null;
        }
    }

    /// <summary>
    /// Reads <paramref name="source"/> to its end and decodes it as text, or returns null as soon as it gives more
    /// than <paramref name="maxLength"/> bytes.
    /// </summary>
    internal static string? ReadTextAtMost(Stream source, int maxLength, Encoding encoding)
    {
        using var output = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + read > maxLength)
                {
                    return null;
                }

                output.Write(buffer, 0, read);
            }

            // Decoded from the stream's own buffer, without a copy of everything that was read
            return encoding.GetString(output.GetBuffer(), 0, (int)output.Length);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
