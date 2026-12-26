using System.IO.Compression;
using System.Text;
using PicView.Core.Metadata;

namespace PicView.Tests.Metadata;

/// <summary>
/// Literal expectations for the A1111 text parser and the PNG text chunk reader, so they can be rewritten without
/// what they return changing.
/// </summary>
public class SdMetadataPinTests
{
    [Theory]
    // Windows line endings become \n, and each part is trimmed
    [InlineData("a\r\nb\r\nNegative prompt:  bad \r\nmore\r\nSteps: 1, Seed: 2\r\n", "a\nb", "bad \nmore",
        "Steps: 1, Seed: 2")]
    // A lone carriage return is left alone
    [InlineData("a\rb\nSteps: 1", "a\rb", null, "Steps: 1")]
    // Settings and nothing else
    [InlineData("Steps: 1, Seed: 2", null, null, "Steps: 1, Seed: 2")]
    // A negative marker below the settings line belongs to the settings
    [InlineData("a\nSteps: 1\nNegative prompt: x", "a", null, "Steps: 1\nNegative prompt: x")]
    // Only the last settings line counts
    [InlineData("a\nSteps: 1\nb\nSize: 1x1, Seed: 3", "a\nSteps: 1\nb", null, "Size: 1x1, Seed: 3")]
    // Blank lines around every part, and the marker in another case
    [InlineData("\n  a  \n\nnegative PROMPT:\n x \n\nSteps: 2\n\n", "a", "x", "Steps: 2")]
    // An empty negative prompt is no negative prompt
    [InlineData("a\nNegative prompt:   \nSteps: 2", "a", null, "Steps: 2")]
    // The negative prompt on the first line
    [InlineData("Negative prompt: x\ny\nSteps: 2", null, "x\ny", "Steps: 2")]
    // A settings line that does not start with Steps, with spaces around its pairs
    [InlineData("a\n  Size: 1x1 ,  Seed: 3  ", "a", null, "Size: 1x1 ,  Seed: 3")]
    // No settings line at all
    [InlineData("a, b: c\nNegative prompt: d", "a, b: c", "d", null)]
    [InlineData("", null, null, null)]
    [InlineData("  \r\n  ", null, null, null)]
    public void ParseA1111_SplitsIntoTheSameParts(string text, string? prompt, string? negative, string? settings)
    {
        var metadata = SdMetadataParser.ParseA1111(text);

        Assert.Equal(prompt, metadata.Prompt);
        Assert.Equal(negative, metadata.NegativePrompt);
        Assert.Equal(settings, metadata.Settings);
        Assert.Equal(text, metadata.Raw);
    }

    [Theory]
    [InlineData("Steps: 20", true)]
    [InlineData("  steps:1", true)]
    [InlineData("Size: 1x1, Seed: 3", true)]
    [InlineData("Size: 1x1 ,   Seed: 3", true)]
    [InlineData("Model hash: abc, Clip skip: 2", true)]
    [InlineData("Size: 1x1", false)]
    [InlineData("(a cat:1.2), (a hat:0.8), detailed", false)]
    [InlineData("a cat: big, a hat", false)]
    [InlineData("1girl: a, Seed: 3", false)]
    [InlineData("Key!: a, Other: b", false)]
    [InlineData("Size:1x1, Seed:3", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    public void IsSettingsLine_TakesTwoKeyValuePairsOrSteps(string line, bool expected)
    {
        Assert.Equal(expected, SdMetadataParser.IsSettingsLine(line));
    }

    [Fact]
    public void ParseComfyUi_KeepsTheFirstOfTwoSeeds()
    {
        const string graph =
            """{ "3": { "class_type": "KSampler", "inputs": { "seed": 1, "noise_seed": 2, "steps": 20, "cfg": 7.5, "sampler_name": "euler", "scheduler": "normal", "denoise": 1 } } }""";

        var metadata = SdMetadataParser.ParseComfyUi(graph, null);

        Assert.NotNull(metadata);
        Assert.Equal("Steps: 20, CFG scale: 7.5, Sampler: euler, Scheduler: normal, Denoise: 1, Seed: 1",
            metadata.Settings);
    }

    [Fact]
    public void ParseInvokeAi_IndentsTheRawJson()
    {
        var metadata = SdMetadataParser.ParseInvokeAi("""{"positive_prompt":"a cat","steps":5}""");

        Assert.NotNull(metadata);
        Assert.Equal("{\n  \"positive_prompt\": \"a cat\",\n  \"steps\": 5\n}",
            metadata.Raw.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public void ParseComfyUi_RawIsTheWorkflowWhenThereIsOne()
    {
        const string graph =
            """{ "3": { "class_type": "KSampler", "inputs": { "steps": 20 } } }""";

        var withWorkflow = SdMetadataParser.ParseComfyUi(graph, """{"nodes":[1]}""");
        var withoutWorkflow = SdMetadataParser.ParseComfyUi(graph, null);
        var withBrokenWorkflow = SdMetadataParser.ParseComfyUi(graph, "not json");

        Assert.Equal("{\n  \"nodes\": [\n    1\n  ]\n}", Lf(withWorkflow!.Raw));
        Assert.Equal(
            "{\n  \"3\": {\n    \"class_type\": \"KSampler\",\n    \"inputs\": {\n      \"steps\": 20\n    }\n  }\n}",
            Lf(withoutWorkflow!.Raw));
        Assert.Equal("not json", withBrokenWorkflow!.Raw);
    }

    [Fact]
    public void ParseNovelAi_RawIsTheIndentedCommentOrTheCommentAsItIs()
    {
        var parsed = SdMetadataParser.ParseNovelAi("a cat", """{"steps":28}""");
        var notJson = SdMetadataParser.ParseNovelAi("a cat", "plain comment");
        var noComment = SdMetadataParser.ParseNovelAi("a cat", null);

        Assert.Equal("{\n  \"steps\": 28\n}", Lf(parsed!.Raw));
        Assert.Equal("plain comment", notJson!.Raw);
        Assert.Equal("a cat", noComment!.Raw);
    }

    [Fact]
    public void PngTextChunkReader_ReadsEveryKindOfTextChunk()
    {
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        SdTestFiles.WriteChunk(png, "IHDR", new byte[13]);

        // tEXt is Latin-1
        SdTestFiles.WriteChunk(png, "tEXt", [.. "Plain"u8, 0, .. Encoding.Latin1.GetBytes("café")]);
        // zTXt: keyword, null, compression method, deflated Latin-1
        SdTestFiles.WriteChunk(png, "zTXt", [.. "Deflated"u8, 0, 0, .. Deflate(Encoding.Latin1.GetBytes("naïve"))]);
        // iTXt: keyword, null, flag, method, language, null, translated keyword, null, UTF-8
        SdTestFiles.WriteChunk(png, "iTXt",
            [.. "International"u8, 0, 0, 0, .. "en"u8, 0, .. "Title"u8, 0, .. "日本語"u8]);
        SdTestFiles.WriteChunk(png, "iTXt",
            [.. "Packed"u8, 0, 1, 0, 0, 0, .. Deflate("日本語 packed"u8.ToArray())]);
        // Image data between the text chunks is stepped over
        SdTestFiles.WriteChunk(png, "IDAT", new byte[5000]);
        // An empty text, and a keyword seen before
        SdTestFiles.WriteChunk(png, "tEXt", [.. "Empty"u8, 0]);
        SdTestFiles.WriteChunk(png, "tEXt", [.. "plain"u8, 0, .. "second"u8]);
        // Chunks that hold no entry: no keyword, no separator, an unknown compression method, a cut-off iTXt
        SdTestFiles.WriteChunk(png, "tEXt", [0, .. "no keyword"u8]);
        SdTestFiles.WriteChunk(png, "tEXt", [.. "no separator"u8]);
        SdTestFiles.WriteChunk(png, "zTXt", [.. "BadMethod"u8, 0, 1, .. Deflate("x"u8.ToArray())]);
        SdTestFiles.WriteChunk(png, "zTXt", [.. "NotDeflated"u8, 0, 0, 1, 2, 3]);
        SdTestFiles.WriteChunk(png, "iTXt", [.. "NoLanguageEnd"u8, 0, 0, 0, .. "en"u8]);
        SdTestFiles.WriteChunk(png, "iTXt", [.. "Short"u8, 0, 0]);
        SdTestFiles.WriteChunk(png, "tEXt", []);
        SdTestFiles.WriteChunk(png, "IEND", []);
        // Nothing after IEND is read
        SdTestFiles.WriteChunk(png, "tEXt", [.. "AfterEnd"u8, 0, .. "x"u8]);
        png.Position = 0;

        var chunks = PngTextChunkReader.Read(png);

        Assert.NotNull(chunks);
        Assert.Equal(5, chunks.Count);
        Assert.Equal("café", chunks["Plain"]);
        Assert.Equal("naïve", chunks["Deflated"]);
        Assert.Equal("日本語", chunks["International"]);
        Assert.Equal("日本語 packed", chunks["Packed"]);
        Assert.Equal(string.Empty, chunks["Empty"]);
    }

    [Fact]
    public void Read_NamesTheContainerOfEachFileType()
    {
        const string payload = "a cat\nSteps: 20, Sampler: Euler";
        var png = SdTestFiles.WritePng(("parameters", payload, false));
        var jpeg = SdTestFiles.WriteJpegWithUserComment(SdTestFiles.AsciiUserComment(payload));
        try
        {
            Assert.Equal(SdContainer.Png, SdMetadataReader.Read(new FileInfo(png))!.Container);
            Assert.Equal(SdContainer.Jpeg, SdMetadataReader.Read(new FileInfo(jpeg), payload)!.Container);
            Assert.Equal(SdContainer.Other, SdMetadataReader.Read(null, payload)!.Container);
            Assert.Equal(SdContainer.Other,
                SdMetadataReader.Read(new FileInfo(Path.Combine(Path.GetTempPath(), "picview-no-such-file.png")),
                    payload)!.Container);
        }
        finally
        {
            File.Delete(png);
            File.Delete(jpeg);
        }
    }

    private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }
}
