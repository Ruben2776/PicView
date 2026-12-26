using System.Buffers.Binary;
using PicView.Core.Metadata;

namespace PicView.Core.ImageDecoding;

/// <summary>What becomes of a frame's area before the next frame is drawn.</summary>
public enum ApngDisposal : byte
{
    /// <summary>The frame stays.</summary>
    None,

    /// <summary>The area is cleared to transparent.</summary>
    Background,

    /// <summary>The area goes back to what it was before the frame.</summary>
    Previous
}

/// <summary>How a frame is put on the picture.</summary>
public enum ApngBlend : byte
{
    /// <summary>It replaces its area, alpha included.</summary>
    Source,

    /// <summary>It is drawn over its area.</summary>
    Over
}

/// <summary>One frame of an <see cref="ApngFile"/>: where it goes, for how long, and where its data lies.</summary>
public sealed class ApngFrame
{
    public required int X { get; init; }
    public required int Y { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }

    /// <summary>The time the file gives the frame, which may be zero.</summary>
    public required TimeSpan Duration { get; init; }

    public required ApngDisposal Disposal { get; init; }
    public required ApngBlend Blend { get; init; }

    /// <summary>The pieces of the frame's compressed pixels in the file.</summary>
    internal List<(long Offset, int Length)> Data { get; } = [];
}

/// <summary>
/// The frames of an animated PNG. Each is ordinary PNG image data in chunks of its own, so <see cref="WriteFrame"/> can
/// give any of them as a PNG that a decoder without animation support reads. The pixel data stays in the file until then.
/// </summary>
public sealed class ApngFile
{
    private const int HeaderLength = 13;
    private const int FrameControlLength = 26;
    private const int SequenceNumberLength = 4;

    /// <summary>The length field and the type in front of a chunk's data.</summary>
    private const int ChunkStart = 8;

    private const int CrcLength = 4;

    private readonly byte[] _header;

    /// <summary>The chunks every frame needs to decode as the file means it, such as the palette, as they are stored.</summary>
    private readonly byte[] _shared;

    private readonly Stream _stream;

    private ApngFile(Stream stream, byte[] header, byte[] shared, IReadOnlyList<ApngFrame> frames)
    {
        _stream = stream;
        _header = header;
        _shared = shared;
        Frames = frames;
        Width = BinaryPrimitives.ReadInt32BigEndian(header);
        Height = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(4));
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>
    /// The frames in playing order; at least one. A file that is cut short or damaged gives the ones before the damage.
    /// </summary>
    public IReadOnlyList<ApngFrame> Frames { get; }

    /// <summary>
    /// Reads the frames of the animated PNG in <paramref name="stream"/>, which stays the caller's and has to stay open
    /// for <see cref="WriteFrame"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">The stream is not an animated PNG, or holds no whole frame.</exception>
    public static ApngFile Read(Stream stream)
    {
        if (!PngTextChunkReader.IsPng(stream))
        {
            throw new InvalidDataException("The provided stream is not a PNG.");
        }

        stream.Position = PngTextChunkReader.Signature.Length;
        var header = ReadHeader(stream);
        var width = BinaryPrimitives.ReadInt32BigEndian(header);
        var height = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(4));

        using var shared = new MemoryStream();
        var frames = new List<ApngFrame>();
        // The frame whose data is being read. It joins the others once the data is known to be whole
        ApngFrame? current = null;
        var isAnimated = false;
        var sawImage = false;
        var isWhole = false;

        Span<byte> start = stackalloc byte[ChunkStart];
        while (TryReadChunkStart(stream, start, out var length))
        {
            ReadOnlySpan<byte> type = start[4..];
            var data = stream.Position;
            if (type.SequenceEqual("IEND"u8))
            {
                isWhole = true;
                break;
            }

            if (type.SequenceEqual("acTL"u8))
            {
                isAnimated = true;
            }
            else if (type.SequenceEqual("fcTL"u8))
            {
                AddWhole(frames, current);
                current = ReadFrameControl(stream, length, width, height, isFirst: frames.Count is 0);
                if (current is null)
                {
                    // Not a frame of this picture. What follows would build on it
                    break;
                }
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                sawImage = true;
                // Without a frame control before it, this is the still for viewers that cannot animate
                current?.Data.Add((data, length));
            }
            else if (type.SequenceEqual("fdAT"u8))
            {
                if (length > SequenceNumberLength)
                {
                    current?.Data.Add((data + SequenceNumberLength, length - SequenceNumberLength));
                }
            }
            else if (!sawImage && IsShared(type))
            {
                shared.Write(start);
                CopyTo(stream, shared, length + CrcLength);
            }

            stream.Position = data + length + CrcLength;
        }

        if (isWhole)
        {
            AddWhole(frames, current);
        }

        if (!isAnimated || frames.Count is 0)
        {
            throw new InvalidDataException("The provided PNG holds no animation frame.");
        }

        return new ApngFile(stream, header, shared.ToArray(), frames);
    }

    /// <summary>
    /// Replaces the content of <paramref name="destination"/> with the frame at <paramref name="index"/> as a PNG of the
    /// frame's own size, on its own: not drawn over the frames before it.
    /// </summary>
    public void WriteFrame(int index, MemoryStream destination)
    {
        var frame = Frames[index];

        var header = new byte[HeaderLength];
        _header.CopyTo(header, 0);
        BinaryPrimitives.WriteInt32BigEndian(header, frame.Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), frame.Height);

        destination.SetLength(0);
        destination.Write(PngTextChunkReader.Signature);
        WriteChunkStart(destination, "IHDR"u8, HeaderLength);
        destination.Write(header);
        WriteCrc(destination, HeaderLength);
        destination.Write(_shared);

        var length = 0;
        foreach (var piece in frame.Data)
        {
            length = checked(length + piece.Length);
        }

        WriteChunkStart(destination, "IDAT"u8, length);
        foreach (var piece in frame.Data)
        {
            _stream.Position = piece.Offset;
            CopyTo(_stream, destination, piece.Length);
        }

        WriteCrc(destination, length);
        WriteChunkStart(destination, "IEND"u8, 0);
        WriteCrc(destination, 0);
    }

    private static byte[] ReadHeader(Stream stream)
    {
        Span<byte> start = stackalloc byte[ChunkStart];
        if (!TryReadChunkStart(stream, start, out var length) || length is not HeaderLength ||
            !start[4..].SequenceEqual("IHDR"u8))
        {
            throw new InvalidDataException("The provided PNG does not start with its header.");
        }

        var header = new byte[HeaderLength];
        stream.ReadExactly(header);
        stream.Position += CrcLength;
        if (BinaryPrimitives.ReadInt32BigEndian(header) <= 0 ||
            BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(4)) <= 0)
        {
            throw new InvalidDataException("The provided PNG states no size.");
        }

        return header;
    }

    /// <summary>
    /// Reads the length and type of the next chunk. False at the end of the file, and for a chunk that runs past it.
    /// </summary>
    private static bool TryReadChunkStart(Stream stream, Span<byte> start, out int length)
    {
        length = 0;
        if (stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) < start.Length)
        {
            return false;
        }

        var stated = BinaryPrimitives.ReadUInt32BigEndian(start);
        if (stated > int.MaxValue - CrcLength || stated + CrcLength > stream.Length - stream.Position)
        {
            return false;
        }

        length = (int)stated;
        return true;
    }

    /// <returns>Null when the chunk is damaged, or its area is empty or leaves the picture.</returns>
    private static ApngFrame? ReadFrameControl(Stream stream, int length, int canvasWidth, int canvasHeight, bool isFirst)
    {
        if (length < FrameControlLength)
        {
            return null;
        }

        Span<byte> data = stackalloc byte[FrameControlLength];
        stream.ReadExactly(data);
        // The sequence number comes first. The order of the chunks in the file is the same
        long width = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        long height = BinaryPrimitives.ReadUInt32BigEndian(data[8..]);
        long x = BinaryPrimitives.ReadUInt32BigEndian(data[12..]);
        long y = BinaryPrimitives.ReadUInt32BigEndian(data[16..]);
        if (width is 0 || height is 0 || x + width > canvasWidth || y + height > canvasHeight)
        {
            return null;
        }

        const int hundredths = 100;
        var numerator = BinaryPrimitives.ReadUInt16BigEndian(data[20..]);
        var denominator = BinaryPrimitives.ReadUInt16BigEndian(data[22..]);
        var disposal = data[24] <= (byte)ApngDisposal.Previous ? (ApngDisposal)data[24] : ApngDisposal.None;
        if (isFirst && disposal is ApngDisposal.Previous)
        {
            // There is nothing before the first frame to go back to
            disposal = ApngDisposal.Background;
        }

        return new ApngFrame
        {
            X = (int)x,
            Y = (int)y,
            Width = (int)width,
            Height = (int)height,
            Duration = TimeSpan.FromSeconds(numerator / (double)(denominator is 0 ? hundredths : denominator)),
            Disposal = disposal,
            Blend = data[25] is (byte)ApngBlend.Over ? ApngBlend.Over : ApngBlend.Source
        };
    }

    private static void AddWhole(List<ApngFrame> frames, ApngFrame? frame)
    {
        if (frame is { Data.Count: > 0 })
        {
            frames.Add(frame);
        }
    }

    /// <summary>Whether the chunk says how to read the pixels: the palette, transparency and color space.</summary>
    private static bool IsShared(ReadOnlySpan<byte> type) =>
        type.SequenceEqual("PLTE"u8) || type.SequenceEqual("tRNS"u8) || type.SequenceEqual("gAMA"u8) ||
        type.SequenceEqual("cHRM"u8) || type.SequenceEqual("iCCP"u8) || type.SequenceEqual("sRGB"u8) ||
        type.SequenceEqual("cICP"u8) || type.SequenceEqual("sBIT"u8);

    private static void WriteChunkStart(MemoryStream destination, ReadOnlySpan<byte> type, int length)
    {
        Span<byte> start = stackalloc byte[ChunkStart];
        BinaryPrimitives.WriteInt32BigEndian(start, length);
        type.CopyTo(start[4..]);
        destination.Write(start);
    }

    /// <summary>Ends the chunk whose last <paramref name="length"/> bytes of data were just written.</summary>
    private static void WriteCrc(MemoryStream destination, int length)
    {
        // Over the type and the data
        var covered = length + 4;
        var chunk = destination.GetBuffer().AsSpan((int)destination.Length - covered, covered);
        Span<byte> crc = stackalloc byte[CrcLength];
        BinaryPrimitives.WriteUInt32BigEndian(crc, PngCrc.Compute(chunk));
        destination.Write(crc);
    }

    /// <summary>Appends the next <paramref name="length"/> bytes of <paramref name="source"/>.</summary>
    private static void CopyTo(Stream source, MemoryStream destination, int length)
    {
        var position = (int)destination.Length;
        destination.SetLength(position + (long)length);
        source.ReadExactly(destination.GetBuffer(), position, length);
        destination.Position = destination.Length;
    }
}
