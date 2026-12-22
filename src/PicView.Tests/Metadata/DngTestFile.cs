using System.Buffers.Binary;
using System.Text;
using ImageMagick;

namespace PicView.Tests.Metadata;

/// <summary>
/// Writes a small camera RAW file. ImageMagick reads camera RAW but writes none, so it writes the pixels as an
/// uncompressed gray TIFF, and the tags that make a TIFF a DNG are added to it here.
/// </summary>
internal static class DngTestFile
{
    public const string Make = "PicView";
    public const string Model = "Test Camera";

    private const int Size = 64;
    private const int EntryLength = 12;

    private const ushort AsciiType = 2;
    private const ushort ByteType = 1;
    private const ushort ShortType = 3;
    private const ushort LongType = 4;

    /// <summary>
    /// Writes a DNG to <paramref name="path"/>.
    /// </summary>
    /// <param name="dateTaken">The date taken, as Exif writes it (yyyy:MM:dd HH:mm:ss), or null for none.</param>
    public static void Write(string path, string? dateTaken)
    {
        var tiff = WriteGrayTiff();
        var directory = (int)BinaryPrimitives.ReadUInt32LittleEndian(tiff.AsSpan(4));
        var count = BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(directory));

        // A TIFF directory lists its tags in ascending order
        var entries = new SortedDictionary<ushort, byte[]>();
        for (var i = 0; i < count; i++)
        {
            var entry = tiff.AsSpan(directory + sizeof(ushort) + i * EntryLength, EntryLength).ToArray();
            entries[BinaryPrimitives.ReadUInt16LittleEndian(entry)] = entry;
        }

        using var file = new MemoryStream();
        file.Write(tiff);

        Add(254, LongType, 1, [0, 0, 0, 0]); // NewSubfileType: the main image
        Add(262, ShortType, 1, [0x23, 0x80]); // PhotometricInterpretation: color filter array
        AddText(271, Make);
        AddText(272, Model);
        entries.Remove(306); // DateTime
        if (dateTaken is not null)
        {
            AddText(306, dateTaken);
        }

        Add(33421, ShortType, 2, [2, 0, 2, 0]); // CFARepeatPatternDim
        Add(33422, ByteType, 4, [0, 1, 1, 2]); // CFAPattern: RGGB
        Add(50706, ByteType, 4, [1, 4, 0, 0]); // DNGVersion
        AddText(50708, Make + " " + Model); // UniqueCameraModel

        // The new directory goes at the end, and the header points to it instead of the first one
        AlignToWord();
        var newDirectory = (uint)file.Length;
        Span<byte> number = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt16LittleEndian(number, (ushort)entries.Count);
        file.Write(number[..sizeof(ushort)]);
        foreach (var entry in entries.Values)
        {
            file.Write(entry);
        }

        number.Clear();
        file.Write(number); // No further directory

        var dng = file.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(dng.AsSpan(4), newDirectory);
        File.WriteAllBytes(path, dng);
        return;

        void AddText(ushort tag, string text) =>
            Add(tag, AsciiType, (uint)text.Length + 1, Encoding.ASCII.GetBytes(text + '\0'));

        void Add(ushort tag, ushort type, uint valueCount, byte[] value)
        {
            var entry = new byte[EntryLength];
            BinaryPrimitives.WriteUInt16LittleEndian(entry, tag);
            BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(2), type);
            BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(4), valueCount);
            if (value.Length <= sizeof(uint))
            {
                value.CopyTo(entry, 8);
            }
            else
            {
                // Too long for the entry, which holds its offset instead
                AlignToWord();
                BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(8), (uint)file.Length);
                file.Write(value);
            }

            entries[tag] = entry;
        }

        void AlignToWord()
        {
            if (file.Length % 2 is 1)
            {
                file.WriteByte(0);
            }
        }
    }

    private static byte[] WriteGrayTiff()
    {
        using var image = new MagickImage(MagickColors.Gray, Size, Size)
        {
            Format = MagickFormat.Tiff,
            Depth = 8,
            ColorType = ColorType.Grayscale
        };
        image.Settings.Compression = CompressionMethod.NoCompression;
        image.Settings.Endian = Endian.LSB;
        return image.ToByteArray();
    }
}
