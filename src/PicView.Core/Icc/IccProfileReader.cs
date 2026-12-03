using System.Buffers.Binary;
using System.Text;
using PicView.Core.DebugTools;

namespace PicView.Core.Icc;

/// <summary>
/// Reads and sanity-checks ICC profile files. Never throws.
/// </summary>
public static class IccProfileReader
{
    private const int SignatureOffset = 36;
    private const int MinimumLengthForSignature = 40;
    private const int HeaderAndTagCountLength = 132;
    private const int ColorSpaceOffset = 16;
    private const int TagCountOffset = 128;
    private const int TagTableOffset = 132;
    private const int TagEntryLength = 12;

    public static IccReadResult Read(string path)
    {
        byte[] bytes;
        try
        {
            if (!File.Exists(path))
            {
                return new IccReadResult(null, IccRejection.Missing);
            }

            bytes = File.ReadAllBytes(path);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(IccProfileReader), nameof(Read), e);
            return new IccReadResult(null, IccRejection.Missing);
        }

        return Read(bytes, Path.GetFileNameWithoutExtension(path));
    }

    /// <summary>
    /// Checks profile bytes already in memory, such as a display's profile.
    /// </summary>
    /// <param name="bytes">The profile; kept by the result, not copied.</param>
    /// <param name="fallbackDescription">The description when the profile has none.</param>
    public static IccReadResult Read(byte[] bytes, string fallbackDescription)
    {
        if (bytes.Length < MinimumLengthForSignature)
        {
            return new IccReadResult(null, IccRejection.Truncated);
        }

        if (!bytes.AsSpan(SignatureOffset, 4).SequenceEqual("acsp"u8))
        {
            return new IccReadResult(null, IccRejection.NotIcc);
        }

        var declaredSize = BinaryPrimitives.ReadUInt32BigEndian(bytes);
        if (bytes.Length < HeaderAndTagCountLength || bytes.Length < declaredSize)
        {
            return new IccReadResult(null, IccRejection.Truncated);
        }

        var colorSpace = ReadColorSpace(bytes);
        var description = ReadDescription(bytes);
        if (string.IsNullOrWhiteSpace(description))
        {
            description = fallbackDescription;
        }

        return new IccReadResult(new IccProfile(bytes, colorSpace, description), IccRejection.None);
    }

    private static IccDataColorSpace ReadColorSpace(ReadOnlySpan<byte> bytes)
    {
        var signature = bytes.Slice(ColorSpaceOffset, 4);
        if (signature.SequenceEqual("RGB "u8))
        {
            return IccDataColorSpace.Rgb;
        }

        if (signature.SequenceEqual("CMYK"u8))
        {
            return IccDataColorSpace.Cmyk;
        }

        return signature.SequenceEqual("GRAY"u8) ? IccDataColorSpace.Gray : IccDataColorSpace.Other;
    }

    private static string? ReadDescription(ReadOnlySpan<byte> bytes)
    {
        var tagCount = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(TagCountOffset, 4));
        for (uint i = 0; i < tagCount; i++)
        {
            var entry = TagTableOffset + (long)i * TagEntryLength;
            if (entry + TagEntryLength > bytes.Length)
            {
                return null;
            }

            var entrySpan = bytes.Slice((int)entry, TagEntryLength);
            if (!entrySpan[..4].SequenceEqual("desc"u8))
            {
                continue;
            }

            var offset = BinaryPrimitives.ReadUInt32BigEndian(entrySpan[4..]);
            var size = BinaryPrimitives.ReadUInt32BigEndian(entrySpan[8..]);
            if (offset > bytes.Length || size > bytes.Length - offset)
            {
                return null;
            }

            return ParseDescriptionTag(bytes.Slice((int)offset, (int)size));
        }

        return null;
    }

    private static string? ParseDescriptionTag(ReadOnlySpan<byte> tag)
    {
        if (tag.Length < 12)
        {
            return null;
        }

        var type = tag[..4];
        if (type.SequenceEqual("desc"u8))
        {
            // v2 textDescriptionType: sig, reserved, ASCII count (including the null), ASCII text
            var count = BinaryPrimitives.ReadUInt32BigEndian(tag[8..]);
            var available = (uint)(tag.Length - 12);
            var length = (int)Math.Min(count, available);
            var text = tag.Slice(12, length);
            var nul = text.IndexOf((byte)0);
            if (nul >= 0)
            {
                text = text[..nul];
            }

            return Encoding.ASCII.GetString(text).Trim();
        }

        if (!type.SequenceEqual("mluc"u8) || tag.Length < 28)
        {
            return null;
        }

        // v4 multiLocalizedUnicodeType: first record is lang(2) country(2) length(4) offset(4), UTF-16BE
        var records = BinaryPrimitives.ReadUInt32BigEndian(tag[8..]);
        if (records == 0)
        {
            return null;
        }

        var stringLength = BinaryPrimitives.ReadUInt32BigEndian(tag[20..]);
        var stringOffset = BinaryPrimitives.ReadUInt32BigEndian(tag[24..]);
        if (stringOffset > tag.Length || stringLength > tag.Length - stringOffset)
        {
            return null;
        }

        return Encoding.BigEndianUnicode.GetString(tag.Slice((int)stringOffset, (int)stringLength)).Trim('\0', ' ');
    }
}
