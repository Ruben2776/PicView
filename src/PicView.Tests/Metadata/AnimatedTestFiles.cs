using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using ImageMagick;

namespace PicView.Tests.Metadata;

/// <summary>One frame of <see cref="AnimatedTestFiles.WriteApng"/>: an area of one color, with its fcTL values.</summary>
internal sealed record ApngTestFrame(MagickColor Color, int X = 0, int Y = 0, uint Width = 16, uint Height = 16,
    ushort DelayNumerator = 1, ushort DelayDenominator = 10, byte Disposal = 0, byte Blend = 0);

/// <summary>
/// Writes small animated files: of two frames, with A1111 AI Metadata where each format keeps it, or an animated PNG
/// of any frames.
/// </summary>
internal static class AnimatedTestFiles
{
    private const int SignatureLength = 8;

    /// <summary>
    /// Writes an animated PNG with <paramref name="parameters"/> in its <c>parameters</c> text chunk. ImageMagick
    /// writes none, so the animation's chunks are added here around two stills it wrote.
    /// </summary>
    internal static void WritePng(string path, string parameters)
    {
        var first = Chunks(Still(MagickColors.Red));
        var second = Chunks(Still(MagickColors.Blue));
        var sequence = 0u;

        using var stream = File.Create(path);
        stream.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        SdTestFiles.WriteChunk(stream, "IHDR", first.Single(chunk => chunk.Type is "IHDR").Data);
        // Two frames, played forever
        SdTestFiles.WriteChunk(stream, "acTL", BigEndian(2, 0));
        SdTestFiles.WriteChunk(stream, "fcTL", FrameControl(sequence++));
        foreach (var chunk in first.Where(chunk => chunk.Type is "IDAT"))
        {
            SdTestFiles.WriteChunk(stream, "IDAT", chunk.Data);
        }

        SdTestFiles.WriteChunk(stream, "fcTL", FrameControl(sequence++));
        foreach (var chunk in second.Where(chunk => chunk.Type is "IDAT"))
        {
            SdTestFiles.WriteChunk(stream, "fdAT", [.. BigEndian(sequence++), .. chunk.Data]);
        }

        SdTestFiles.WriteChunk(stream, "tEXt", [.. "parameters\0"u8, .. Encoding.Latin1.GetBytes(parameters)]);
        SdTestFiles.WriteChunk(stream, "IEND", []);
    }

    /// <summary>
    /// Writes an animated PNG of <paramref name="frames"/> on a 16x16 canvas.
    /// </summary>
    /// <param name="hiddenStill">The color of a still stored in front of the first frame, which is no part of the
    /// animation: what a viewer that cannot animate shows.</param>
    /// <param name="usePalette">Whether the pixels are indexes into one palette, with its transparency, that all
    /// frames share.</param>
    internal static void WriteApng(string path, IReadOnlyList<ApngTestFrame> frames, MagickColor? hiddenStill = null,
        bool usePalette = false)
    {
        const uint canvasSize = 16;
        const byte rgba = 6;
        const byte indexed = 3;

        var palette = usePalette ? frames.Select(frame => frame.Color).Distinct().ToList() : null;
        using var stream = File.Create(path);
        stream.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        SdTestFiles.WriteChunk(stream, "IHDR",
            [.. BigEndian(canvasSize, canvasSize), 8, usePalette ? indexed : rgba, 0, 0, 0]);
        SdTestFiles.WriteChunk(stream, "acTL", BigEndian((uint)frames.Count, 0));
        if (palette is not null)
        {
            SdTestFiles.WriteChunk(stream, "PLTE", [.. palette.SelectMany(color => new[] { color.R, color.G, color.B })]);
            SdTestFiles.WriteChunk(stream, "tRNS", [.. palette.Select(color => color.A)]);
        }

        if (hiddenStill is not null)
        {
            SdTestFiles.WriteChunk(stream, "IDAT", Pixels(hiddenStill, canvasSize, canvasSize, palette));
        }

        var sequence = 0u;
        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames[i];
            var delay = new byte[4];
            BinaryPrimitives.WriteUInt16BigEndian(delay, frame.DelayNumerator);
            BinaryPrimitives.WriteUInt16BigEndian(delay.AsSpan(2), frame.DelayDenominator);
            SdTestFiles.WriteChunk(stream, "fcTL",
            [
                .. BigEndian(sequence++, frame.Width, frame.Height, (uint)frame.X, (uint)frame.Y), .. delay,
                frame.Disposal, frame.Blend
            ]);

            var pixels = Pixels(frame.Color, frame.Width, frame.Height, palette);
            if (i is 0 && hiddenStill is null)
            {
                SdTestFiles.WriteChunk(stream, "IDAT", pixels);
            }
            else
            {
                SdTestFiles.WriteChunk(stream, "fdAT", [.. BigEndian(sequence++), .. pixels]);
            }
        }

        SdTestFiles.WriteChunk(stream, "IEND", []);
    }

    /// <summary>
    /// Makes the still PNG at <paramref name="path"/> state <paramref name="frames"/> animation frames, right after its
    /// header.
    /// </summary>
    internal static void InsertAnimationControl(string path, uint frames)
    {
        // The signature, then the 13 bytes of IHDR with its length, type and CRC
        const int headerEnd = SignatureLength + 25;
        var png = File.ReadAllBytes(path);
        using var stream = File.Create(path);
        stream.Write(png, 0, headerEnd);
        SdTestFiles.WriteChunk(stream, "acTL", BigEndian(frames, 0));
        stream.Write(png, headerEnd, png.Length - headerEnd);
    }

    /// <summary>Writes an animated WebP with <paramref name="parameters"/> in its Exif UserComment.</summary>
    internal static void WriteWebP(string path, string parameters)
    {
        using var frames = new MagickImageCollection();
        frames.Add(new MagickImage(MagickColors.Red, 8, 8) { AnimationDelay = 20 });
        frames.Add(new MagickImage(MagickColors.Blue, 8, 8) { AnimationDelay = 20 });
        var profile = new ExifProfile();
        profile.SetValue(ExifTag.UserComment, SdTestFiles.AsciiUserComment(parameters));
        frames[0].SetProfile(profile);
        frames.Write(path, MagickFormat.WebP);
    }

    /// <summary>The types of the chunks of <paramref name="png"/>, in order.</summary>
    internal static string[] ChunkTypes(byte[] png) => [.. Chunks(png).Select(chunk => chunk.Type)];

    // The compressed rows of one color, each after its filter byte
    private static byte[] Pixels(MagickColor color, uint width, uint height, List<MagickColor>? palette)
    {
        byte[] pixel = palette is null ? [color.R, color.G, color.B, color.A] : [(byte)palette.IndexOf(color)];
        using var data = new MemoryStream();
        using (var zlib = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (var y = 0; y < height; y++)
            {
                zlib.WriteByte(0);
                for (var x = 0; x < width; x++)
                {
                    zlib.Write(pixel);
                }
            }
        }

        return data.ToArray();
    }

    // Png24, so both stills have the same color type and share one header
    private static byte[] Still(MagickColor color)
    {
        using var image = new MagickImage(color, 8, 8);
        return image.ToByteArray(MagickFormat.Png24);
    }

    private static List<(string Type, byte[] Data)> Chunks(byte[] png)
    {
        var chunks = new List<(string, byte[])>();
        var position = SignatureLength;
        while (position < png.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(position));
            chunks.Add((Encoding.ASCII.GetString(png, position + 4, 4), png[(position + 8)..(position + 8 + length)]));
            position += length + 12;
        }

        return chunks;
    }

    // An 8x8 frame at the top left, shown for a fifth of a second
    private static byte[] FrameControl(uint sequence) => [.. BigEndian(sequence, 8, 8, 0, 0), 0, 20, 0, 100, 0, 0];

    private static byte[] BigEndian(params uint[] values)
    {
        var bytes = new byte[values.Length * sizeof(uint)];
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(i * sizeof(uint)), values[i]);
        }

        return bytes;
    }
}
