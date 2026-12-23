using System.Text.Json;
using ImageMagick;
using PicView.Core.DebugTools;
using PicView.Core.ImageDecoding;

namespace PicView.Core.Metadata;

/// <summary>
/// Finds the AI Metadata of an image (Stable Diffusion and others) and decodes it.
/// <para>
/// PNG keeps them in text chunks, which are read straight from the file. JPEG and WebP keep
/// them in the EXIF UserComment, which the caller has already decoded, or in the JPEG comment
/// segment.
/// </para>
/// </summary>
public static class SdMetadataReader
{
    /// <summary>
    /// Reads whatever AI Metadata the image carries, or null when it has none.
    /// </summary>
    /// <param name="fileInfo">The image file. PNG text chunks are read from it directly.</param>
    /// <param name="exifUserComment">Decoded EXIF UserComment, where JPEG and WebP output lands.</param>
    /// <param name="imageComment">The image's comment attribute, e.g. the JPEG COM segment.</param>
    public static SdMetadata? Read(FileInfo? fileInfo, string? exifUserComment = null, string? imageComment = null)
    {
        try
        {
            var container = SdContainer.Other;

            if (fileInfo is { Exists: true })
            {
                // One stream serves both the file type and the text chunks
                using var stream = new FileStream(fileInfo.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
                container = SniffContainer(stream);
                var chunks = PngTextChunkReader.Read(stream);
                if (chunks is not null)
                {
                    var fromChunks = ReadFromPngChunks(chunks);
                    if (fromChunks is not null)
                    {
                        var (metadata, keyword) = fromChunks.Value;
                        metadata.Source = SdSource.PngText;
                        metadata.Container = container;
                        metadata.PngKeyword = keyword;
                        return metadata;
                    }
                }
            }

            var fromExif = ReadFromText(exifUserComment);
            if (fromExif is not null)
            {
                fromExif.Source = SdSource.ExifUserComment;
                fromExif.Container = container;
                fromExif.IsAnimatedWebP = container is SdContainer.WebP && fileInfo is not null &&
                                          ImageAnalyzer.IsAnimated(fileInfo);
                return fromExif;
            }

            var fromComment = ReadFromText(imageComment);
            if (fromComment is not null)
            {
                fromComment.Source = SdSource.ImageComment;
                fromComment.Container = container;
            }

            return fromComment;
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(SdMetadataReader), nameof(Read), e);
            return null;
        }
    }

    /// <summary>
    /// Looks for AI Metadata hidden in the pixel data. This decodes the image, so it
    /// is far more expensive than <see cref="Read"/> and is meant to run only after that has
    /// come up empty. Returns null when the image carries no hidden payload.
    /// </summary>
    public static SdMetadata? ReadStealth(FileInfo? fileInfo, CancellationToken cancellationToken = default)
    {
        if (fileInfo is not { Exists: true })
        {
            return null;
        }

        try
        {
            using var image = new MagickImage(fileInfo);
            cancellationToken.ThrowIfCancellationRequested();

            var payload = StealthPngInfoReader.Read(image, cancellationToken);
            if (payload is null)
            {
                return null;
            }

            var metadata = ParseUnknownPayload(payload.Text) ??
                           SdMetadataParser.ParseA1111(payload.Text);

            metadata.Source = SdSource.Pixels;
            metadata.Container = SniffContainer(fileInfo);
            metadata.StealthDetail = payload.Compressed ? $"{payload.Mode}, compressed" : payload.Mode;
            return metadata;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(SdMetadataReader), nameof(ReadStealth), e);
            return null;
        }
    }

    private static (SdMetadata Metadata, string Keyword)? ReadFromPngChunks(Dictionary<string, string> chunks)
    {
        // Automatic1111, Forge, SD.Next and most of their forks.
        if (TryGet(chunks, "parameters", out var parameters))
        {
            var fromParameters = ParseUnknownPayload(parameters);
            if (fromParameters is not null)
            {
                return (fromParameters, "parameters");
            }
        }

        // InvokeAI.
        if (TryGet(chunks, "invokeai_metadata", out var invokeAi))
        {
            var parsed = SdMetadataParser.ParseInvokeAi(invokeAi);
            if (parsed is not null)
            {
                return (parsed, "invokeai_metadata");
            }
        }

        // NovelAI splits its metadata across Description and Comment.
        if (TryGet(chunks, "Software", out var software) &&
            software.Contains("NovelAI", StringComparison.OrdinalIgnoreCase))
        {
            chunks.TryGetValue("Description", out var description);
            chunks.TryGetValue("Comment", out var novelAiComment);
            var parsed = SdMetadataParser.ParseNovelAi(description, novelAiComment);
            if (parsed is not null)
            {
                return (parsed, "Description");
            }
        }

        // ComfyUI writes the API graph to "prompt" and the editor graph to "workflow".
        if (TryGet(chunks, "prompt", out var prompt))
        {
            chunks.TryGetValue("workflow", out var workflow);
            var parsed = SdMetadataParser.ParseComfyUi(prompt, workflow);
            if (parsed is not null)
            {
                return (parsed, "prompt");
            }
        }

        // Older InvokeAI, and anything else that dropped a payload in a comment chunk. Editors such as GIMP write a
        // Comment chunk too, so these count only when they look like AI Metadata, as a UserComment does
        if (TryGet(chunks, "sd-metadata", out var sdMetadata) && ReadFromText(sdMetadata) is { } legacy)
        {
            return (legacy, "sd-metadata");
        }

        if (TryGet(chunks, "Comment", out var comment) && ReadFromText(comment) is { } fromComment)
        {
            return (fromComment, "Comment");
        }

        return null;
    }

    /// <summary>
    /// Decodes a payload whose producer is not known from the chunk name it arrived under.
    /// </summary>
    internal static SdMetadata? ParseUnknownPayload(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        if (payload.TrimStart().StartsWith('{'))
        {
            return ParseNovelAiWrapper(payload) ??
                   SdMetadataParser.ParseInvokeAi(payload) ??
                   SdMetadataParser.ParseComfyUi(payload, null);
        }

        return SdMetadataParser.ParseA1111(payload);
    }

    /// <summary>
    /// NovelAI's stealth payload is a JSON object holding its PNG text chunks by name
    /// (Description, Software, Comment...), rather than the chunks themselves.
    /// </summary>
    private static SdMetadata? ParseNovelAiWrapper(string payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var chunks = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var property in root.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String)
                {
                    chunks[property.Name] = property.Value.GetString() ?? string.Empty;
                }
            }

            if (!TryGet(chunks, "Software", out var software) ||
                !software.Contains("NovelAI", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            chunks.TryGetValue("Description", out var description);
            chunks.TryGetValue("Comment", out var comment);
            return SdMetadataParser.ParseNovelAi(description, comment);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Decodes an EXIF or JPEG comment. Unlike a PNG chunk these are not SD-specific, so a
    /// payload only counts when it actually looks like AI Metadata — otherwise every
    /// camera comment would show up as a prompt.
    /// </summary>
    internal static SdMetadata? ReadFromText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.TrimStart();

        if (trimmed.StartsWith('{'))
        {
            return SdMetadataParser.ParseInvokeAi(text) ?? SdMetadataParser.ParseComfyUi(text, null);
        }

        if (!text.Contains("Steps:", StringComparison.OrdinalIgnoreCase) &&
            !text.Contains("Negative prompt:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return SdMetadataParser.ParseA1111(text);
    }

    /// <summary>
    /// True when <paramref name="text"/>, read the way <paramref name="source"/> is read, comes back as
    /// A1111 data holding exactly the given prompt, negative prompt and settings. Used to refuse edits
    /// that would be stored as something other than what the user typed.
    /// </summary>
    internal static bool ReadsBackAs(SdSource source, string text, string? prompt, string? negativePrompt,
        string? settings)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parsed = source == SdSource.PngText ? ParseUnknownPayload(text) : ReadFromText(text);
        return parsed is { Format: SdFormat.A1111 } &&
            string.Equals(SdMetadataParser.Normalize(parsed.Prompt), SdMetadataParser.Normalize(prompt),
                StringComparison.Ordinal) &&
            string.Equals(SdMetadataParser.Normalize(parsed.NegativePrompt), SdMetadataParser.Normalize(negativePrompt),
                StringComparison.Ordinal) &&
            string.Equals(SdMetadataParser.Normalize(parsed.Settings), SdMetadataParser.Normalize(settings),
                StringComparison.Ordinal);
    }

    /// <summary>Identifies the file type from its first bytes: PNG signature, FF D8 FF, or RIFF....WEBP.</summary>
    private static SdContainer SniffContainer(FileInfo? fileInfo)
    {
        if (fileInfo is not { Exists: true })
        {
            return SdContainer.Other;
        }

        try
        {
            using var stream = new FileStream(fileInfo.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
            return SniffContainer(stream);
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(SdMetadataReader), nameof(SniffContainer), e);
        }

        return SdContainer.Other;
    }

    /// <summary>Identifies the file type from the first bytes of <paramref name="stream"/>.</summary>
    private static SdContainer SniffContainer(Stream stream)
    {
        try
        {
            Span<byte> buffer = stackalloc byte[12];
            stream.Position = 0;
            var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            ReadOnlySpan<byte> header = buffer[..read];
            ReadOnlySpan<byte> jpegSignature = [0xFF, 0xD8, 0xFF];

            if (header.StartsWith(PngTextChunkReader.Signature))
            {
                return SdContainer.Png;
            }

            if (header.StartsWith(jpegSignature))
            {
                return SdContainer.Jpeg;
            }

            if (header.Length == 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..].SequenceEqual("WEBP"u8))
            {
                return SdContainer.WebP;
            }
        }
        catch (Exception e)
        {
            DebugHelper.LogDebug(nameof(SdMetadataReader), nameof(SniffContainer), e);
        }

        return SdContainer.Other;
    }

    private static bool TryGet(Dictionary<string, string> chunks, string key, out string value)
    {
        if (chunks.TryGetValue(key, out var found) && !string.IsNullOrWhiteSpace(found))
        {
            value = found;
            return true;
        }

        value = string.Empty;
        return false;
    }
}
