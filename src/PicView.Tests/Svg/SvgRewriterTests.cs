using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using PicView.Core.ImageTransformations;
using PicView.Core.Svg;

namespace PicView.Tests.Svg;

/// <summary>What <see cref="SvgRewriter"/> writes, as text. How it renders is in <see cref="SvgRewriterRenderTests"/>.</summary>
public class SvgRewriterTests
{
    private const string Ns = "xmlns=\"http://www.w3.org/2000/svg\"";

    private static readonly Orientation Right = new(1, false);
    private static readonly Orientation Flipped = new(0, true);

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static string Rewrite(string svg, Orientation orientation = default, uint width = 0, uint height = 0,
        bool ignoreAspectRatio = false)
    {
        Assert.True(SvgRewriter.TryRewrite(Utf8(svg), orientation, width, height, ignoreAspectRatio, gzip: false,
            out var written));
        return Encoding.UTF8.GetString(written);
    }

    private static bool IsWritten(string svg, Orientation orientation, uint width = 0) =>
        SvgRewriter.TryRewrite(Utf8(svg), orientation, width, 0, ignoreAspectRatio: false, gzip: false, out _);

    private static byte[] Gzip(byte[] bytes)
    {
        using var zipped = new MemoryStream();
        using (var gzip = new GZipStream(zipped, CompressionLevel.Fastest))
        {
            gzip.Write(bytes);
        }

        return zipped.ToArray();
    }

    private static string Gunzip(byte[] bytes)
    {
        using var gzip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [Fact]
    public void TryRewrite_TurnedRight_ChangesOnlyTheRootTagAndWrapsTheDrawing()
    {
        const string svg = $"""
                            <?xml version="1.0" encoding="UTF-8"?>
                            <!-- made by hand -->
                            <svg {Ns}
                                 xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape"
                                 width="100" height='50'
                                 viewBox="0 0 100 50" id="logo">
                              <title>Logo &amp; name</title>
                              <defs><path id="p" d="M0 0h1"/></defs>
                              <!-- the drawing -->
                              <rect class="a"   width="100" height="50"/>
                              <g inkscape:label="top"></g>
                            </svg>
                            <!-- the end </svg> -->
                            """;
        const string expected = $"""
                                 <?xml version="1.0" encoding="UTF-8"?>
                                 <!-- made by hand -->
                                 <svg {Ns}
                                      xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape"
                                      width="50" height='100'
                                      viewBox="0 0 50 100" id="logo">
                                   <title>Logo &amp; name</title>
                                   <defs><path id="p" d="M0 0h1"/></defs>
                                   <!-- the drawing -->
                                   <g transform="matrix(0 1 -1 0 50 0)">
                                   <rect class="a"   width="100" height="50"/>
                                   <g inkscape:label="top"></g>
                                   </g>
                                 </svg>
                                 <!-- the end </svg> -->
                                 """;

        Assert.Equal(expected, Rewrite(svg, Right));
    }

    [Theory]
    [InlineData(1, false, "matrix(0 1 -1 0 50 0)", "50", "100")]
    [InlineData(2, false, "matrix(-1 0 0 -1 100 50)", "100", "50")]
    [InlineData(3, false, "matrix(0 -1 1 0 0 100)", "50", "100")]
    [InlineData(0, true, "matrix(-1 0 0 1 100 0)", "100", "50")]
    [InlineData(1, true, "matrix(0 1 1 0 0 0)", "50", "100")]
    [InlineData(2, true, "matrix(1 0 0 -1 0 50)", "100", "50")]
    [InlineData(3, true, "matrix(0 -1 -1 0 50 100)", "50", "100")]
    public void TryRewrite_EachOrientation_TurnsThenMirrors(int quarterTurns, bool isFlipped, string transform,
        string width, string height)
    {
        Assert.Equal(
            $"<svg {Ns} width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\">" +
            $"<g transform=\"{transform}\"><path d=\"M0 0h9\"/></g></svg>",
            Rewrite($"<svg {Ns} width=\"100\" height=\"50\" viewBox=\"0 0 100 50\"><path d=\"M0 0h9\"/></svg>",
                new Orientation(quarterTurns, isFlipped)));
    }

    [Fact]
    public void TryRewrite_TurnedWithUnits_SwapsTheSizesAsWritten()
    {
        var written = Rewrite($"<svg {Ns} width=\"210mm\" height=\"29.7cm\" viewBox=\"0 0 210 297\"><g/></svg>", Right);

        Assert.StartsWith($"<svg {Ns} width=\"29.7cm\" height=\"210mm\" viewBox=\"0 0 297 210\">", written,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TryRewrite_TurnedWithOnlyAViewBox_AddsNoSize()
    {
        var written = Rewrite($"<svg {Ns} viewBox=\"10 20 100 50\"><g/></svg>", Right);

        Assert.Equal($"<svg {Ns} viewBox=\"10 20 50 100\"><g transform=\"matrix(0 1 -1 0 80 10)\"><g/></g></svg>",
            written);
    }

    [Fact]
    public void TryRewrite_TurnedWithPercentSizesAndAViewBox_KeepsThePercentSizes()
    {
        var written = Rewrite($"<svg {Ns} width=\"100%\" height=\"100%\" viewBox=\"0 0 100 50\"><g/></svg>", Right);

        Assert.StartsWith($"<svg {Ns} width=\"100%\" height=\"100%\" viewBox=\"0 0 50 100\">", written,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TryRewrite_TurnedWithOnlyAWidth_StatesItAsTheHeight()
    {
        var written = Rewrite($"<svg {Ns} width=\"200\" viewBox=\"0 0 100 50\"><g/></svg>", Right);

        Assert.StartsWith($"<svg height=\"200\" {Ns} viewBox=\"0 0 50 100\">", written, StringComparison.Ordinal);
    }

    [Fact]
    public void TryRewrite_TurnedWithNoViewBox_AddsOneFromTheSize()
    {
        var written = Rewrite($"<svg {Ns} width=\"1in\" height=\"48\"><g/></svg>", Right);

        Assert.Equal($"<svg viewBox=\"0 0 48 96\" {Ns} width=\"48\" height=\"1in\">" +
                     "<g transform=\"matrix(0 1 -1 0 48 0)\"><g/></g></svg>", written);
    }

    [Theory]
    [InlineData(50, 0, "50", "25")]
    [InlineData(0, 100, "200", "100")]
    [InlineData(300, 100, "200", "100")]
    [InlineData(50, 100, "50", "25")]
    public void TryRewrite_Resized_FitsWithinTheSizeAndKeepsTheAspect(uint width, uint height, string expectedWidth,
        string expectedHeight)
    {
        Assert.Equal($"<svg {Ns} width=\"{expectedWidth}\" height=\"{expectedHeight}\" viewBox=\"0 0 100 50\"><g/></svg>",
            Rewrite($"<svg {Ns} width=\"100\" height=\"50\" viewBox=\"0 0 100 50\"><g/></svg>", width: width,
                height: height));
    }

    [Theory]
    [InlineData(50, 0)]
    // The Resize tool asks for both sides, the other rounded either way
    [InlineData(50, 16)]
    [InlineData(50, 17)]
    public void TryRewrite_ResizedToAFractionalSide_KeepsTheAspectExact(uint width, uint height)
    {
        Assert.StartsWith($"<svg {Ns} width=\"50\" height=\"16.5\" viewBox=\"0 0 100 33\">",
            Rewrite($"<svg {Ns} width=\"100\" height=\"33\" viewBox=\"0 0 100 33\"><g/></svg>", width: width,
                height: height), StringComparison.Ordinal);
    }

    [Fact]
    public void TryRewrite_ResizedWithNoViewBox_AddsOneOfTheOldSize()
    {
        Assert.Equal($"<svg viewBox=\"0 0 100 50\" {Ns} width=\"200\" height=\"100\"><g/></svg>",
            Rewrite($"<svg {Ns} width=\"100\" height=\"50\"><g/></svg>", width: 200));
    }

    [Fact]
    public void TryRewrite_ResizedWithOnlyAViewBox_AddsTheSize()
    {
        Assert.Equal($"<svg width=\"200\" height=\"100\" {Ns} viewBox=\"0 0 100 50\"><g/></svg>",
            Rewrite($"<svg {Ns} viewBox=\"0 0 100 50\"><g/></svg>", height: 100));
    }

    [Fact]
    public void TryRewrite_ResizedWithUnits_WritesPixels()
    {
        Assert.StartsWith($"<svg {Ns} width=\"420\" height=\"594\" viewBox=\"0 0 210 297\">",
            Rewrite($"<svg {Ns} width=\"210mm\" height=\"297mm\" viewBox=\"0 0 210 297\"><g/></svg>", width: 420),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(300, 100, true, "preserveAspectRatio=\"none\" ", "300", "100")]
    // The aspect is the drawing's own, so nothing is stretched
    [InlineData(200, 100, true, "", "200", "100")]
    // A side of 0 always takes its size from the other
    [InlineData(300, 0, true, "", "300", "150")]
    public void TryRewrite_IgnoringTheAspect_StretchesOnlyWhenBothSidesAskFor(uint width, uint height, bool ignore,
        string added, string expectedWidth, string expectedHeight)
    {
        Assert.Equal(
            $"<svg {added}{Ns} width=\"{expectedWidth}\" height=\"{expectedHeight}\" viewBox=\"0 0 100 50\"><g/></svg>",
            Rewrite($"<svg {Ns} width=\"100\" height=\"50\" viewBox=\"0 0 100 50\"><g/></svg>", width: width,
                height: height, ignoreAspectRatio: ignore));
    }

    [Fact]
    public void TryRewrite_TurnedAndResized_ResizesTheTurnedDrawing()
    {
        Assert.Equal(
            $"<svg {Ns} width=\"25\" height=\"50\" viewBox=\"0 0 50 100\">" +
            "<g transform=\"matrix(0 1 -1 0 50 0)\"><g/></g></svg>",
            Rewrite($"<svg {Ns} width=\"100\" height=\"50\" viewBox=\"0 0 100 50\"><g/></svg>", Right, height: 50));
    }

    [Theory]
    [InlineData("width=\"100\" height=\"50\"", 0, 0)]
    [InlineData("width=\"100\" height=\"50\"", 100, 50)]
    [InlineData("width=\"100\" height=\"50\"", 0, 50)]
    [InlineData("width=\"100mm\" height=\"50mm\"", 378, 189)]
    [InlineData("viewBox=\"0 0 100 50\"", 100, 0)]
    public void TryRewrite_NothingToChange_ReturnsTheFileItself(string root, uint width, uint height)
    {
        var file = Utf8($"<svg {Ns} {root}><g/></svg>");

        Assert.True(SvgRewriter.TryRewrite(file, default, width, height, ignoreAspectRatio: false, gzip: false,
            out var written));

        Assert.Same(file, written);
    }

    [Theory]
    [InlineData("")]
    [InlineData("width=\"100\"")]
    [InlineData("width=\"100%\" height=\"100%\"")]
    [InlineData("width=\"10ex\" height=\"5ex\"")]
    [InlineData("width=\"0\" height=\"50\"")]
    [InlineData("viewBox=\"0 0 0 50\"")]
    public void TryRewrite_NoUsableSize_IsRefusedUnlessNothingChanges(string root)
    {
        var svg = $"<svg {Ns} {root}><g/></svg>";

        Assert.False(SvgRewriter.StatesSize(svg));
        Assert.False(IsWritten(svg, Right));
        Assert.False(IsWritten(svg, Flipped));
        Assert.False(IsWritten(svg, default, width: 200));
        Assert.True(IsWritten(svg, default));
    }

    [Theory]
    [InlineData("width=\"100\" height=\"50\"")]
    [InlineData("viewBox=\"0 0 100 50\"")]
    [InlineData("width=\"100%\" viewBox=\"0 0 100 50\"")]
    [InlineData("width=\"10ex\" height=\"5ex\" viewBox=\"0 0 100 50\"")]
    [InlineData("width=\"100\" height=\"50\" viewBox=\"none\"")]
    [InlineData("width=\"100\" height=\"50\" viewBox=\"0 0 100 50\" preserveAspectRatio=\"middle\"")]
    public void StatesSize_UsableSize_IsTrue(string root)
    {
        var svg = $"<svg {Ns} {root}><g/></svg>";

        Assert.True(SvgRewriter.StatesSize(svg));
        Assert.True(IsWritten(svg, Right));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not xml")]
    [InlineData("<svg")]
    [InlineData("<html width=\"1\" height=\"1\"/>")]
    public void StatesSize_NotAnSvg_IsFalse(string text) => Assert.False(SvgRewriter.StatesSize(text));

    [Theory]
    [InlineData("<svg width=\"1\" height=\"1\"><g></svg>")]
    [InlineData("<html width=\"1\" height=\"1\"/>")]
    public void TryRewrite_NotASoundSvg_Throws(string text) =>
        Assert.Throws<XmlException>(() => Rewrite(text, Right));

    [Fact]
    public void TryRewrite_StyleStatesASize_SwapsItOnATurnAndDropsItOnAResize()
    {
        const string svg = $"<svg {Ns} style=\"width:24px; height:auto;color:red\" viewBox=\"0 0 100 50\"><g/></svg>";

        Assert.Contains("style=\"height:24px; width:auto;color:red\"", Rewrite(svg, Right), StringComparison.Ordinal);
        Assert.Contains("style=\"color:red\"", Rewrite(svg, width: 200), StringComparison.Ordinal);
        Assert.DoesNotContain("style", Rewrite($"<svg {Ns} style=\"width:24px;height:24px\" viewBox=\"0 0 9 9\"/>",
            width: 200), StringComparison.Ordinal);
    }

    [Theory]
    // The first attribute goes and another is added in its place
    [InlineData("width=\"24\" viewBox=\"0 0 24 12\"", 1, 0, "height=\"24\" viewBox=\"0 0 12 24\"")]
    [InlineData("style=\"width:100px;height:50px\" width=\"100\" height=\"50\"", 0, 200,
        "viewBox=\"0 0 100 50\" width=\"200\" height=\"100\"")]
    public void TryRewrite_FirstAttributeRemoved_AddsTheOthersInItsPlace(string root, int quarterTurns, uint width,
        string expected)
    {
        Assert.StartsWith($"<svg {expected} {Ns}>", Rewrite($"<svg {root} {Ns}><g/></svg>",
            new Orientation(quarterTurns, false), width), StringComparison.Ordinal);
    }

    [Fact]
    public void TryRewrite_StyleLimitsTheSize_TurnsTheLimitAndDropsItOnAResize()
    {
        // As Mermaid exports: the limit would hold the drawing at its old size
        const string svg = $"<svg {Ns} width=\"100%\" style=\"max-width: 100px;color:red\" viewBox=\"0 0 100 50\"/>";

        Assert.Contains("style=\"max-height: 100px;color:red\"", Rewrite(svg, Right), StringComparison.Ordinal);
        Assert.Contains("style=\"color:red\"", Rewrite(svg, width: 300), StringComparison.Ordinal);
    }

    [Fact]
    public void TryRewrite_Latin1StyleWithAnotherCharacter_KeepsItAsAReference()
    {
        var file = Encoding.Latin1.GetBytes(
            $"<svg {Ns} style=\"width:9px;font-family:'&#x4E2D;&#x1F600;å'\" viewBox=\"0 0 9 5\"/>");

        Assert.True(SvgRewriter.TryRewrite(file, Right, 0, 0, false, gzip: false, out var written));

        Assert.Contains("style=\"height:9px;font-family:&apos;&#x4E2D;&#x1F600;å&apos;\"",
            Encoding.Latin1.GetString(written), StringComparison.Ordinal);
    }

    [Fact]
    public void TryRewrite_Svgz_IsReadAndWrittenGzipped()
    {
        var svg = Utf8($"<svg {Ns} width=\"100\" height=\"50\"><g/></svg>");

        Assert.True(SvgRewriter.TryRewrite(Gzip(svg), default, 200, 0, false, gzip: true, out var written));

        Assert.Equal($"<svg viewBox=\"0 0 100 50\" {Ns} width=\"200\" height=\"100\"><g/></svg>", Gunzip(written));
    }

    [Fact]
    public void TryRewrite_NothingToChangeButTheCompression_KeepsTheText()
    {
        // No size stated: a copy needs none
        var svg = Utf8($"<svg {Ns}><g/></svg>");

        Assert.True(SvgRewriter.TryRewrite(svg, default, 0, 0, false, gzip: true, out var zipped));
        Assert.True(SvgRewriter.TryRewrite(zipped, default, 0, 0, false, gzip: false, out var plain));

        Assert.Equal(Encoding.UTF8.GetString(svg), Gunzip(zipped));
        Assert.Equal(svg, plain);
    }

    public static TheoryData<string, bool> Encodings => new()
    {
        { "utf-8", false }, { "utf-8", true }, { "utf-16", true }, { "utf-16BE", true }, { "iso-8859-1", false }
    };

    [Theory]
    [MemberData(nameof(Encodings))]
    public void TryRewrite_AnyEncoding_KeepsTheOtherCharactersAndTheByteOrderMark(string name, bool hasMark)
    {
        var encoding = Encoding.GetEncoding(name);
        byte[] Bytes(string svg) =>
        [
            .. hasMark ? encoding.GetPreamble() : [],
            .. encoding.GetBytes($"<?xml version=\"1.0\" encoding=\"{name}\"?>{svg}")
        ];
        var file = Bytes($"<svg {Ns} width=\"9\" height=\"9\"><title>Blåbærgrød</title><g/></svg>");

        Assert.True(SvgRewriter.TryRewrite(file, default, 18, 0, false, gzip: false, out var written));

        Assert.Equal(
            Bytes($"<svg viewBox=\"0 0 9 9\" {Ns} width=\"18\" height=\"18\"><title>Blåbærgrød</title><g/></svg>"),
            written);
    }

    [Fact]
    public void TryRewrite_InternalEntities_AreKeptAsText()
    {
        const string head = "<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" " +
                            "\"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\" [\r\n" +
                            "  <!ENTITY ns_svg \"http://www.w3.org/2000/svg\">\r\n]>\r\n";

        Assert.Equal(
            head + "<svg xmlns=\"&ns_svg;\" width=\"50\" height=\"100\" viewBox=\"0 0 50 100\">\r\n\t" +
            "<g transform=\"matrix(0 1 -1 0 50 0)\">\r\n\t<g/>\r\n\t</g>\r\n</svg>",
            Rewrite(head + "<svg xmlns=\"&ns_svg;\" width=\"100\" height=\"50\" viewBox=\"0 0 100 50\">\r\n\t" +
                    "<g/>\r\n</svg>", Right));
    }

    [Fact]
    public void TryRewrite_DrawingInsideAnEntity_WrapsTheEntity()
    {
        const string head = "<!DOCTYPE svg [<!ENTITY shape \"<path d='M0 0h9'/>\">]>";

        Assert.Equal(
            head + $"<svg {Ns} width=\"9\" height=\"9\" viewBox=\"0 0 9 9\">" +
            "<g transform=\"matrix(-1 0 0 1 9 0)\">&shape;</g></svg>",
            Rewrite(head + $"<svg {Ns} width=\"9\" height=\"9\" viewBox=\"0 0 9 9\">&shape;</svg>", Flipped));
    }

    [Fact]
    public void TryRewrite_ExternalEntity_IsNotRead()
    {
        var secret = Path.GetTempFileName();
        try
        {
            File.WriteAllText(secret, "secret");
            var svg = $"<!DOCTYPE svg [<!ENTITY x SYSTEM \"{new Uri(secret)}\">]>" +
                      $"<svg {Ns} width=\"9\" height=\"9\"><title>&x;</title><g/></svg>";

            // Written with the reference as it stands, or refused; never with what it points at
            try
            {
                Assert.DoesNotContain("secret", Rewrite(svg, Right), StringComparison.Ordinal);
            }
            catch (XmlException)
            {
                // Refused
            }
        }
        finally
        {
            File.Delete(secret);
        }
    }

    [Fact]
    public void TryRewrite_EntityExpansionBomb_Throws()
    {
        var entities = new StringBuilder("<!ENTITY a0 \"aaaaaaaaaa\">");
        for (var i = 1; i < 12; i++)
        {
            entities.Append($"<!ENTITY a{i} \"{string.Concat(Enumerable.Repeat($"&a{i - 1};", 10))}\">");
        }

        Assert.Throws<XmlException>(() =>
            Rewrite($"<!DOCTYPE svg [{entities}]><svg {Ns} width=\"9\" height=\"9\"><title>&a11;</title></svg>", Right));
    }

    [Fact]
    public void TryRewrite_AwkwardRootTag_IsStillEdited()
    {
        Assert.Equal(
            "<s:svg data-x='a > b' xmlns:s = 'http://www.w3.org/2000/svg' width = '50' height='100'" +
            " viewBox='0 0 50 100' ><s:g transform=\"matrix(0 1 -1 0 50 0)\"><s:path d='M0 0h9'/></s:g></s:svg >",
            Rewrite("<s:svg data-x='a > b' xmlns:s = 'http://www.w3.org/2000/svg' width = '100' height='50'" +
                    " viewBox='0 0 100 50' ><s:path d='M0 0h9'/></s:svg >", Right));
        Assert.Equal($"<svg {Ns} width=\"50\" height=\"100\" viewBox=\"0 0 50 100\"/>",
            Rewrite($"<svg {Ns} width=\"100\" height=\"50\" viewBox=\"0 0 100 50\"/>", Right));
    }

    [Fact]
    public void TryRewrite_QuarterTurnOfPercentLengths_KeepsWhatTheyAreMeasuredAgainst()
    {
        const string body = "<rect width=\"100%\" height=\"100%\"/>";

        Assert.Equal(
            $"<svg {Ns} viewBox=\"1 2 50 100\"><g transform=\"matrix(0 1 -1 0 53 1)\">" +
            "<svg x=\"1\" y=\"2\" width=\"100\" height=\"50\" viewBox=\"1 2 100 50\" overflow=\"visible\">" +
            body + "</svg></g></svg>",
            Rewrite($"<svg {Ns} viewBox=\"1 2 100 50\">{body}</svg>", Right));
        // Measured against the same size as before
        Assert.DoesNotContain("overflow", Rewrite($"<svg {Ns} viewBox=\"0 0 100 50\">{body}</svg>", Flipped),
            StringComparison.Ordinal);
        Assert.DoesNotContain("overflow", Rewrite($"<svg {Ns} viewBox=\"0 0 50 50\">{body}</svg>", Right),
            StringComparison.Ordinal);
    }

    [Fact]
    public void TryRewrite_PercentagesOfABoundingBox_NeedNoNestedSvg()
    {
        const string body = "<linearGradient id=\"a\" x1=\"0%\" x2=\"100%\"><stop offset=\"50%\"/></linearGradient>" +
                            "<path fill=\"url(#a)\" d=\"M0 0h9v9z\"/>";

        Assert.DoesNotContain("overflow", Rewrite($"<svg {Ns} viewBox=\"0 0 100 50\">{body}</svg>", Right),
            StringComparison.Ordinal);
    }

    [Fact]
    public void TryRewrite_ChildSelector_StillMatchesInANestedSvg()
    {
        Assert.Contains("overflow=\"visible\"",
            Rewrite($"<svg {Ns} viewBox=\"0 0 9 9\"><style>svg > path {{ fill: red }}</style><path d=\"M0 0h9\"/></svg>",
                Flipped), StringComparison.Ordinal);
    }

    [Fact]
    public void TryRewrite_PercentLengthsInLeadingDefs_AreInTheNestedSvgToo()
    {
        const string defs = "<defs><clipPath id=\"c\"><rect width=\"100%\" height=\"100%\"/></clipPath></defs>";

        Assert.Equal(
            $"<svg {Ns} viewBox=\"0 0 50 100\"><title>T</title><g transform=\"matrix(0 1 -1 0 50 0)\">" +
            "<svg x=\"0\" y=\"0\" width=\"100\" height=\"50\" viewBox=\"0 0 100 50\" overflow=\"visible\">" +
            $"{defs}<g clip-path=\"url(#c)\"/></svg></g></svg>",
            Rewrite($"<svg {Ns} viewBox=\"0 0 100 50\"><title>T</title>{defs}<g clip-path=\"url(#c)\"/></svg>", Right));
    }

    [Theory]
    [InlineData("<g transform-origin=\"center\"/>")]
    [InlineData("<g style=\"transform-origin:center\"/>")]
    [InlineData("<style>g { transform-origin: center }</style><g/>")]
    public void TryRewrite_QuarterTurnWithATransformOrigin_KeepsTheViewportItIsMeasuredAgainst(string body)
    {
        Assert.Contains("overflow=\"visible\"", Rewrite($"<svg {Ns} viewBox=\"0 0 100 50\">{body}</svg>", Right),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("rect:nth-child(3) { fill: red }")]
    [InlineData("@media screen { style + rect { fill: red } }")]
    [InlineData("title ~ rect { fill: red }")]
    public void TryRewrite_SelectorsByPosition_KeepAllChildrenTogether(string css)
    {
        const string rest = "</style><rect width=\"1\"/><rect width=\"2\"/>";

        Assert.Equal(
            $"<svg {Ns} viewBox=\"0 0 9 9\"><g transform=\"matrix(-1 0 0 1 9 0)\"><title>T</title><style>{css}{rest}" +
            "</g></svg>",
            Rewrite($"<svg {Ns} viewBox=\"0 0 9 9\"><title>T</title><style>{css}{rest}</svg>", Flipped));
    }

    [Fact]
    public void TryRewrite_SelectorCharactersOutsideSelectors_AddNoNestedSvg()
    {
        const string head = "<style>@font-face { src: url(data:font/woff2;base64,AA+B/~) } a { content: '>' }</style>";

        Assert.Equal($"<svg {Ns} viewBox=\"0 0 9 9\">{head}<g transform=\"matrix(-1 0 0 1 9 0)\"><g/></g></svg>",
            Rewrite($"<svg {Ns} viewBox=\"0 0 9 9\">{head}<g/></svg>", Flipped));
    }

    [Fact]
    public void TryRewrite_UndeclaredPrefix_IsStillEdited()
    {
        // Not sound XML with namespaces, but ImageMagick draws it, so PicView shows it
        const string body = "<use xlink:href=\"#a\" inkscape:label=\"b\"/>";
        const string root = $"{Ns} sodipodi:docname=\"a.svg\" viewBox=\"0 0 9 9\"";

        Assert.True(SvgRewriter.StatesSize($"<svg {root}>{body}</svg>"));
        Assert.Equal($"<svg {root}><g transform=\"matrix(-1 0 0 1 9 0)\">{body}</g></svg>",
            Rewrite($"<svg {root}>{body}</svg>", Flipped));
    }

    [Fact]
    public void TryRewrite_UnderDanishCulture_WritesInvariantNumbers()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("da-DK");
            Assert.Contains("height=\"16.5\"", Rewrite($"<svg {Ns} viewBox=\"0 0 100 33\"/>", width: 50),
                StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
