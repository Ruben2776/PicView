using System.Buffers.Binary;
using System.Text;
using ImageMagick;

namespace PicView.Tests.Metadata;

/// <summary>
/// Writes small animated files of two frames, with A1111 AI Metadata where each format keeps it.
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
