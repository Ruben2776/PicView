using System.Globalization;
using System.Text;

namespace PicView.Core.Svg.Parsing;

/// <summary>
///     An SVG file's text and what it takes to write it back with every byte the same: its encoding and whether it starts
///     with a byte order mark. The XML declaration is not read. A file that is neither marked nor valid UTF-8 is read as
///     Latin-1, which maps each byte to one character and back, so a file in another single-byte encoding keeps its bytes
///     too as long as only ASCII is added.
/// </summary>
internal readonly record struct SvgFileText(string Text, Encoding Encoding, bool HasMark)
{
    private static readonly Encoding[] MarkedEncodings =
    [
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true),
        new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true),
        new UnicodeEncoding(bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: true)
    ];

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Reads uncompressed bytes.</summary>
    public static SvgFileText Decode(byte[] bytes)
    {
        foreach (var encoding in MarkedEncodings)
        {
            var mark = encoding.Preamble;
            if (bytes.AsSpan().StartsWith(mark))
            {
                return new SvgFileText(encoding.GetString(bytes, mark.Length, bytes.Length - mark.Length), encoding,
                    HasMark: true);
            }
        }

        try
        {
            return new SvgFileText(Utf8.GetString(bytes), Utf8, HasMark: false);
        }
        catch (DecoderFallbackException)
        {
            return new SvgFileText(Encoding.Latin1.GetString(bytes), Encoding.Latin1, HasMark: false);
        }
    }

    /// <summary>The bytes of <see cref="Text" />, uncompressed.</summary>
    public byte[] Encode()
    {
        var bytes = Encoding.GetBytes(ReferenceEquals(Encoding, Encoding.Latin1) ? WithReferences(Text) : Text);
        return HasMark ? [.. Encoding.Preamble, .. bytes] : bytes;
    }

    // A character Latin-1 does not have was a reference in the file, in an attribute value that was read and written
    // again, so it is written as one
    private static string WithReferences(string text)
    {
        if (!text.AsSpan().ContainsAnyExceptInRange('\0', '\u00FF'))
        {
            return text;
        }

        var written = new StringBuilder(text.Length + 16);
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value > 0xFF)
            {
                written.Append(CultureInfo.InvariantCulture, $"&#x{rune.Value:X};");
            }
            else
            {
                written.Append((char)rune.Value);
            }
        }

        return written.ToString();
    }
}
