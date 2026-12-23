using System.Buffers;
using System.Xml;

namespace PicView.Core.Svg.Parsing;

/// <summary>An attribute of the root tag, by its place in the text.</summary>
/// <param name="Name">The name as written, with its prefix.</param>
/// <param name="Start">Where the name starts.</param>
/// <param name="ValueStart">Where the value starts, after its quote.</param>
/// <param name="End">Just past the closing quote.</param>
internal readonly record struct SvgRootAttribute(string Name, int Start, int ValueStart, int End);

/// <summary>Where the children of the root are in the text.</summary>
/// <param name="First">Where the first child starts, whatever it is.</param>
/// <param name="Definitions">Where the first child starts that is drawn or holds what the drawing uses, as defs do.</param>
/// <param name="Drawing">Where the first child starts that is drawn.</param>
/// <param name="End">Where the root's end tag starts.</param>
internal readonly record struct SvgChildren(int First, int Definitions, int Drawing, int End);

/// <summary>
///     Where the parts of an SVG's text are that <see cref="SvgRewriter" /> changes: the root tag's attributes, and where
///     its drawing starts and ends. The whole file is read, so malformed XML throws an <see cref="XmlException" />. No
///     external DTD or entity is ever read, and what internal entities may expand to is capped.
/// </summary>
internal sealed class SvgOutline
{
    private const long MaxEntityCharacters = 10_000_000;
    private const string TransformOrigin = "transform-origin";

    private static readonly XmlReaderSettings Settings = new()
    {
        // Parsed, not ignored: Illustrator names its namespaces by entities its own DOCTYPE declares
        DtdProcessing = DtdProcessing.Parse,
        XmlResolver = null,
        MaxCharactersFromEntities = MaxEntityCharacters
    };

    /// <summary>
    ///     Children of the root that describe the file. Those before the drawing stay outside its group: a title names the
    ///     document only as a child of the root.
    /// </summary>
    private static readonly HashSet<string> DescriptiveElements = new(StringComparer.Ordinal)
    {
        "title", "desc", "metadata"
    };

    /// <summary>
    ///     Children of the root that draw nothing themselves, but hold what the drawing uses.
    /// </summary>
    private static readonly HashSet<string> DefinitionElements = new(StringComparer.Ordinal) { "defs", "style" };

    /// <summary>What a selector has when it depends on an element's place among its siblings.</summary>
    private static readonly SearchValues<string> SiblingSelectors = SearchValues.Create(
        ["+", "~", ":nth-", ":first-", ":last-", ":only-"], StringComparison.OrdinalIgnoreCase);

    /// <summary>Attributes whose percentage is a share of the viewport.</summary>
    private static readonly HashSet<string> ViewportLengths = new(StringComparer.Ordinal)
    {
        "x", "y", "width", "height", "cx", "cy", "r", "rx", "ry", "x1", "y1", "x2", "y2", "fx", "fy", "fr", "dx", "dy",
        "stroke-width", "stroke-dasharray", "stroke-dashoffset", "markerWidth", "markerHeight"
    };

    private readonly string _text;
    private readonly List<int> _lineStarts;

    private SvgOutline(string text)
    {
        _text = text;
        _lineStarts = LineStarts(text);
    }

    /// <summary>The root's unprefixed attributes by name, with their values as XML reads them.</summary>
    public required IReadOnlyDictionary<string, string> Attributes { get; init; }

    /// <summary>The root's prefix with its colon, as <c>svg:</c>; empty for none.</summary>
    public required string Prefix { get; init; }

    /// <summary>The root tag's attributes as they stand in the text.</summary>
    public IReadOnlyList<SvgRootAttribute> RootAttributes { get; private set; } = [];

    /// <summary>Just past the root tag's name, where an attribute can be added.</summary>
    public int RootNameEnd { get; private set; }

    /// <summary>Where the root's children are; null when none of them is drawn.</summary>
    public SvgChildren? Children { get; private set; }

    /// <summary>
    ///     Whether something in the file is measured as a share of the viewport. It may also be true for a percentage that
    ///     is not, such as in a style sheet.
    /// </summary>
    public bool MeasuresViewport { get; private set; }

    /// <summary>
    ///     Whether a selector in a style sheet has a <c>&gt;</c>, as in <c>svg &gt; path</c>, which a group in between
    ///     breaks.
    /// </summary>
    public bool HasChildSelector { get; private set; }

    /// <summary>
    ///     Whether a selector in a style sheet goes by an element's place among its siblings, as <c>:nth-child(2)</c>, which
    ///     a group around only some of them breaks.
    /// </summary>
    public bool HasSiblingSelector { get; private set; }

    /// <summary>The unprefixed attributes of the root, read without the rest of the file.</summary>
    /// <exception cref="XmlException">The text up to the root's tag is malformed, or the root is not an SVG.</exception>
    public static IReadOnlyDictionary<string, string> ReadRootAttributes(string text)
    {
        using var reader = OpenAtRoot(text);
        return ReadAttributes(reader);
    }

    /// <exception cref="XmlException">The text is malformed, or its root is not an SVG.</exception>
    public static SvgOutline Read(string text)
    {
        using var reader = OpenAtRoot(text);
        var name = reader.Name;
        var outline = new SvgOutline(text)
        {
            Attributes = ReadAttributes(reader),
            Prefix = reader.Prefix.Length > 0 ? reader.Prefix + ":" : string.Empty
        };
        outline.ReadRest(reader, outline.ReadRootTag(outline.TagStart(reader) + 1 + name.Length));
        return outline;
    }

    /// <summary>The start of the line <paramref name="position" /> is on.</summary>
    public int LineStart(int position)
    {
        var index = _lineStarts.BinarySearch(position);
        return _lineStarts[index >= 0 ? index : ~index - 1];
    }

    private static XmlReader OpenAtRoot(string text)
    {
        var context = new XmlParserContext(null, new LenientNamespaces(), null, XmlSpace.None);
        var reader = XmlReader.Create(new StringReader(text), Settings, context);
        try
        {
            reader.MoveToContent();
            if (!string.Equals(reader.LocalName, "svg", StringComparison.Ordinal))
            {
                throw new XmlException("The root element is not svg.");
            }

            return reader;
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    private static Dictionary<string, string> ReadAttributes(XmlReader reader)
    {
        var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.MoveToNextAttribute())
        {
            if (reader.Prefix.Length == 0)
            {
                attributes[reader.LocalName] = reader.Value;
            }
        }

        reader.MoveToElement();
        return attributes;
    }

    // Finds the attributes of the root tag, whose name ends at position, and returns where the tag ends. The reader has
    // accepted the tag, so each attribute is a name, an equals sign and a quoted value
    private int ReadRootTag(int position)
    {
        RootNameEnd = position;
        var attributes = new List<SvgRootAttribute>();
        while (true)
        {
            while (char.IsWhiteSpace(_text[position]))
            {
                position++;
            }

            if (_text[position] is '>' or '/')
            {
                RootAttributes = attributes;
                return _text.IndexOf('>', position) + 1;
            }

            var equals = _text.IndexOf('=', position);
            var quote = _text.AsSpan(equals).IndexOfAny('"', '\'') + equals;
            var end = _text.IndexOf(_text[quote], quote + 1) + 1;
            attributes.Add(new SvgRootAttribute(_text[position..equals].TrimEnd(), position, quote + 1, end));
            position = end;
        }
    }

    // Reads the root's content for where its drawing is and what the drawing depends on
    private void ReadRest(XmlReader reader, int rootTagEnd)
    {
        var svgNamespace = reader.NamespaceURI;
        int? first = null;
        int? definitions = null;
        int? drawing = null;
        var isInStyleSheet = false;
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    var isSvg = string.Equals(reader.NamespaceURI, svgNamespace, StringComparison.Ordinal);
                    if (drawing is null && reader.Depth == 1)
                    {
                        // An element an entity expands to is not in the root's own text, so all its content is taken
                        var tag = TagStart(reader);
                        var start = tag >= rootTagEnd && _text.AsSpan(tag + 1).StartsWith(reader.Name)
                            ? tag
                            : rootTagEnd;
                        first ??= start;
                        if (isSvg && !DescriptiveElements.Contains(reader.LocalName))
                        {
                            definitions ??= start;
                            drawing = DefinitionElements.Contains(reader.LocalName) ? null : start;
                        }
                    }

                    if (isSvg)
                    {
                        isInStyleSheet = !reader.IsEmptyElement &&
                                         string.Equals(reader.LocalName, "style", StringComparison.Ordinal);
                        MeasuresViewport = MeasuresViewport || IsMeasuredByViewport(reader);
                    }

                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA when isInStyleSheet:
                    ReadStyleSheet(reader.Value);
                    break;
                case XmlNodeType.EndElement:
                    isInStyleSheet = false;
                    if (reader.Depth == 0 && drawing is { } drawingStart)
                    {
                        Children = new SvgChildren(first ?? drawingStart, definitions ?? drawingStart, drawingStart,
                            TagStart(reader));
                    }

                    break;
            }
        }
    }

    private void ReadStyleSheet(string css)
    {
        MeasuresViewport = MeasuresViewport || IsStyleMeasuredByViewport(css);
        // A selector is what stands before a "{"; the same characters mean nothing in what ends otherwise, as in the data
        // of an embedded font
        var rest = css.AsSpan();
        while (rest.IndexOfAny('{', '}', ';') is var end and >= 0)
        {
            if (rest[end] == '{')
            {
                var selector = rest[..end];
                HasChildSelector = HasChildSelector || selector.Contains('>');
                HasSiblingSelector = HasSiblingSelector || selector.ContainsAny(SiblingSelectors);
            }

            rest = rest[(end + 1)..];
        }
    }

    // A transform-origin is a share of the viewport by its keywords too, as "center"
    private static bool IsStyleMeasuredByViewport(string css) =>
        css.Contains('%', StringComparison.Ordinal) || css.Contains(TransformOrigin, StringComparison.OrdinalIgnoreCase);

    private static bool IsMeasuredByViewport(XmlReader reader)
    {
        var element = reader.LocalName;
        if (element is "svg" or "symbol")
        {
            // Fills the viewport where it states no size
            return true;
        }

        if (!reader.HasAttributes || element is "stop" || IsMeasuredByBoundingBox(reader, element))
        {
            return false;
        }

        var isMeasured = false;
        while (!isMeasured && reader.MoveToNextAttribute())
        {
            isMeasured = reader.Prefix.Length == 0 && reader.LocalName switch
            {
                TransformOrigin => true,
                "style" => IsStyleMeasuredByViewport(reader.Value),
                var name => ViewportLengths.Contains(name) && reader.Value.Contains('%', StringComparison.Ordinal)
            };
        }

        reader.MoveToElement();
        return isMeasured;
    }

    // These measure their own lengths against the bounding box of what uses them, unless they say otherwise
    private static bool IsMeasuredByBoundingBox(XmlReader reader, string element)
    {
        var units = element switch
        {
            "linearGradient" or "radialGradient" => "gradientUnits",
            "pattern" => "patternUnits",
            "filter" => "filterUnits",
            "mask" => "maskUnits",
            _ => null
        };
        return units is not null &&
               !string.Equals(reader.GetAttribute(units), "userSpaceOnUse", StringComparison.Ordinal);
    }

    // Where the tag the reader is on starts. The reader gives the place of its name, after "<" or "</"
    private int TagStart(XmlReader reader)
    {
        var info = (IXmlLineInfo)reader;
        var position = Math.Min(_lineStarts[Math.Min(info.LineNumber, _lineStarts.Count) - 1] + info.LinePosition - 1,
            _text.Length - 1);
        return Math.Max(_text.LastIndexOf('<', position), 0);
    }

    // Lines as XML counts them: ended by a line feed, a carriage return, or both
    private static List<int> LineStarts(string text)
    {
        var starts = new List<int> { 0 };
        var position = 0;
        while (text.AsSpan(position).IndexOfAny('\r', '\n') is var offset and >= 0)
        {
            position += offset;
            position += text[position] == '\r' && position + 1 < text.Length && text[position + 1] == '\n' ? 2 : 1;
            starts.Add(position);
        }

        return starts;
    }

    // Gives a prefix that is not declared, as in a file edited by hand, a namespace of its own instead of throwing:
    // ImageMagick draws such a file, so it can be shown, and turned
    private sealed class LenientNamespaces() : XmlNamespaceManager(new NameTable())
    {
        public override string? LookupNamespace(string prefix) =>
            base.LookupNamespace(prefix) ?? (prefix.Length > 0 ? "undeclared:" + prefix : null);
    }
}
