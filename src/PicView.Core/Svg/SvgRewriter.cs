using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using PicView.Core.ImageTransformations;
using PicView.Core.Svg.Parsing;

namespace PicView.Core.Svg;

/// <summary>
///     Writes an SVG turned, flipped or resized and still an SVG. Only the root tag's size and <c>viewBox</c> change, and
///     a group with the turn goes around the drawing; every other character of the file stays as it was.
/// </summary>
public static class SvgRewriter
{
    private const string Width = "width";
    private const string Height = "height";
    private const string ViewBox = "viewBox";
    private const string PreserveAspectRatio = "preserveAspectRatio";
    private const string Style = "style";

    /// <summary>
    ///     Whether the file states a size to turn or resize it by: a <c>viewBox</c>, or a width and height that are not
    ///     percentages. False for text that is not an SVG.
    /// </summary>
    public static bool StatesSize(string svgText)
    {
        try
        {
            return TryResolve(SvgOutline.ReadRootAttributes(svgText), out _, out _);
        }
        catch (XmlException)
        {
            return false;
        }
    }

    /// <summary>
    ///     Turns, then mirrors, then resizes the SVG in <paramref name="file" />, which may be gzipped. False when it
    ///     states no size (see <see cref="StatesSize" />) and something has to change.
    /// </summary>
    /// <param name="file">The file's bytes.</param>
    /// <param name="orientation">The turn and flip to write.</param>
    /// <param name="width">The width in pixels, or 0 to take it from <paramref name="height" />.</param>
    /// <param name="height">The height in pixels, or 0 to take it from <paramref name="width" />. Both 0 is no resize.</param>
    /// <param name="ignoreAspectRatio">
    ///     Stretch to <paramref name="width" /> by <paramref name="height" /> when both are given, instead of fitting
    ///     within them.
    /// </param>
    /// <param name="gzip">Whether to write it gzipped, as an <c>.svgz</c>.</param>
    /// <param name="written">The new file; <paramref name="file" /> itself when nothing changes.</param>
    /// <exception cref="XmlException">The file is not well-formed XML, or not an SVG.</exception>
    /// <exception cref="InvalidDataException">The decompressed file is too large.</exception>
    public static bool TryRewrite(byte[] file, Orientation orientation, uint width, uint height,
        bool ignoreAspectRatio, bool gzip, out byte[] written)
    {
        var isGzipped = SvgFileReader.IsGzip(file);
        var plain = isGzipped ? SvgFileReader.Gunzip(file, SvgFileReader.MaxBytes) : file;
        if (orientation != Orientation.Upright || width > 0 || height > 0)
        {
            var source = SvgFileText.Decode(plain);
            if (!TryRewrite(source.Text, orientation, width, height, ignoreAspectRatio, out var text))
            {
                written = file;
                return false;
            }

            if (!ReferenceEquals(text, source.Text))
            {
                plain = (source with { Text = text }).Encode();
                written = gzip ? Gzip(plain) : plain;
                return true;
            }
        }

        written = isGzipped == gzip ? file : gzip ? Gzip(plain) : plain;
        return true;
    }

    private static bool TryRewrite(string svg, Orientation orientation, uint width, uint height,
        bool ignoreAspectRatio, out string written)
    {
        written = svg;
        var outline = SvgOutline.Read(svg);
        if (!TryResolve(outline.Attributes, out var viewport, out var stated))
        {
            return false;
        }

        var isQuarterTurn = orientation.QuarterTurns % 2 == 1;
        var size = isQuarterTurn ? (viewport.Height, viewport.Width) : (viewport.Width, viewport.Height);
        var resized = Resize(size, width, height, ignoreAspectRatio, out var isStretched);
        if (orientation == Orientation.Upright && resized is null)
        {
            return true;
        }

        // The box of the drawing's own units that shows. It is the viewBox, but one off-center in its size, or about to be
        // stretched with its margins, takes the margins in: they would else end up on the wrong side, or not be stretched
        var original = stated ?? new Box(0, 0, viewport.Width, viewport.Height);
        var box = isStretched || (orientation != Orientation.Upright && IsOffCenter(outline.Attributes))
            ? VisibleBox(original, viewport)
            : original;
        var transform = Turn(box, orientation, out var turned);

        var edits = new Edits(svg, outline);
        if (resized is { } target)
        {
            edits.SetAttribute(Width, Format(target.Width));
            edits.SetAttribute(Height, Format(target.Height));
            edits.SetAttribute(Style, WithoutSize(outline.Attributes.GetValueOrDefault(Style)));
        }
        else if (isQuarterTurn)
        {
            // As written, so a size in millimeters stays one
            edits.SetAttribute(Width, outline.Attributes.GetValueOrDefault(Height));
            edits.SetAttribute(Height, outline.Attributes.GetValueOrDefault(Width));
            edits.SetAttribute(Style, WithSwappedSize(outline.Attributes.GetValueOrDefault(Style)));
        }

        if (stated != turned)
        {
            edits.SetAttribute(ViewBox, turned.ToString());
        }

        if (isStretched)
        {
            edits.SetAttribute(PreserveAspectRatio, "none");
        }

        // A plain group would leave a percentage measured against the new viewBox, and take the root's children out of
        // reach of its child selectors. A nested svg of the old viewBox keeps both, but PicView's own parser does not
        // draw it, so it is written only where it is needed. A selector on the root by its id, its class or :root does not
        // find the nested svg (ADR-0043)
        var isNested = (outline.MeasuresViewport && (turned.Width, turned.Height) != (original.Width, original.Height)) ||
                       (outline.HasChildSelector && orientation != Orientation.Upright);
        if (isNested || orientation != Orientation.Upright)
        {
            edits.WrapDrawing(orientation == Orientation.Upright ? null : transform, isNested ? original : null);
        }

        written = edits.Apply();
        return true;
    }

    /// <summary>
    ///     The viewport the root's attributes give, and its viewBox, if it has one. An attribute that cannot be read is
    ///     left out, as a browser does.
    /// </summary>
    private static bool TryResolve(IReadOnlyDictionary<string, string> attributes, out SvgViewport viewport,
        out Box? viewBox)
    {
        viewBox = null;
        var readable = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in (ReadOnlySpan<string>)[Width, Height])
        {
            if (attributes.TryGetValue(name, out var length) && SvgLength.TryParse(length, out _, out _))
            {
                readable[name] = length;
            }
        }

        var numbers = new List<double>(4);
        if (attributes.TryGetValue(ViewBox, out var text) && SvgScanner.TryReadNumberList(text, numbers) &&
            numbers.Count == 4)
        {
            readable[ViewBox] = text;
            viewBox = new Box(numbers[0], numbers[1], numbers[2], numbers[3]);
        }

        if (attributes.TryGetValue(PreserveAspectRatio, out var align))
        {
            readable[PreserveAspectRatio] = align;
            if (SvgViewport.TryResolve(new SvgElement("svg", readable), out viewport, out _))
            {
                return true;
            }

            readable.Remove(PreserveAspectRatio);
        }

        return SvgViewport.TryResolve(new SvgElement("svg", readable), out viewport, out _);
    }

    /// <summary>
    ///     The size a resize gives, or null when it asks for none or for the size there is. A side worked out from the
    ///     aspect may be a fraction, so the aspect stays exact.
    /// </summary>
    private static (double Width, double Height)? Resize((double Width, double Height) size, uint width, uint height,
        bool ignoreAspectRatio, out bool isStretched)
    {
        isStretched = false;
        // The asked size is whole pixels, so a size of 377.95 is asked for as 378
        if ((width == 0 || Math.Abs(width - size.Width) < 1) && (height == 0 || Math.Abs(height - size.Height) < 1))
        {
            return null;
        }

        var scaleX = width / size.Width;
        var scaleY = height / size.Height;
        if (width > 0 && height > 0 && ignoreAspectRatio)
        {
            isStretched = Math.Abs(scaleX - scaleY) > 1e-9 * scaleX;
            return (width, height);
        }

        // Both sides asked for, the height is the width's rounded to a pixel, as the Resize tool asks
        var isWidthExact = height == 0 || (width > 0 && Math.Abs(size.Height * scaleX - height) < 1);
        var scale = isWidthExact ? scaleX : width == 0 ? scaleY : Math.Min(scaleX, scaleY);
        return (size.Width * scale, size.Height * scale);
    }

    // Whether a drawing of another aspect than its size is not in the middle of it, so a turn or a flip moves it. In the
    // middle, and stretched to fill it, it is the same from every side
    private static bool IsOffCenter(IReadOnlyDictionary<string, string> attributes) =>
        attributes.TryGetValue(PreserveAspectRatio, out var align) &&
        !align.Contains("xMidYMid", StringComparison.Ordinal) && !align.Contains("none", StringComparison.Ordinal);

    // What the viewport shows, in the drawing's units
    private static Box VisibleBox(Box viewBox, SvgViewport viewport)
    {
        var matrix = viewport.Transform ?? SvgMatrix.Identity;
        var visible = new Box(-matrix.OffsetX / matrix.M11, -matrix.OffsetY / matrix.M22, viewport.Width / matrix.M11,
            viewport.Height / matrix.M22);
        // Not the viewBox with rounding in it
        var tolerance = 1e-9 * Math.Max(visible.Width, visible.Height);
        return Math.Abs(visible.Width - viewBox.Width) < tolerance &&
               Math.Abs(visible.Height - viewBox.Height) < tolerance
            ? viewBox
            : visible;
    }

    // Turns, then mirrors the box in place: its top left corner stays where it is
    private static SvgMatrix Turn(Box box, Orientation orientation, out Box turned)
    {
        var (x, y, width, height) = box;
        turned = orientation.QuarterTurns % 2 == 1 ? new Box(x, y, height, width) : box;
        var turn = orientation.QuarterTurns switch
        {
            1 => new SvgMatrix(0, 1, -1, 0, x + y + height, y - x),
            2 => new SvgMatrix(-1, 0, 0, -1, 2 * x + width, 2 * y + height),
            3 => new SvgMatrix(0, -1, 1, 0, x - y, x + y + width),
            _ => SvgMatrix.Identity
        };
        return orientation.IsFlipped ? turn.Then(new SvgMatrix(-1, 0, 0, 1, 2 * x + turned.Width, 0)) : turn;
    }

    // The style with its width named height and its height named width, and so their limits, such as max-width. A style's
    // size wins over the attributes
    private static string? WithSwappedSize(string? style)
    {
        return style is null ? null : string.Join(';', Declarations(style).Select(static declaration =>
        {
            var property = Property(declaration);
            if (!IsSize(property))
            {
                return declaration;
            }

            var isWidth = property.EndsWith(Width, StringComparison.OrdinalIgnoreCase);
            var end = declaration.IndexOf(property, StringComparison.Ordinal) + property.Length;
            return declaration[..(end - (isWidth ? Width : Height).Length)] + (isWidth ? Height : Width) +
                   declaration[end..];
        }));
    }

    // The style without a width and height or their limits, or null when nothing else is in it
    private static string? WithoutSize(string? style)
    {
        if (style is null)
        {
            return null;
        }

        var all = Declarations(style);
        var kept = all.Where(static declaration => !IsSize(Property(declaration))).ToList();
        if (kept.Count == all.Count)
        {
            return style;
        }

        var text = string.Join(';', kept).Trim();
        return text.Length == 0 ? null : text;
    }

    private static bool IsSize(string property) => property.ToLowerInvariant() is
        Width or "min-width" or "max-width" or Height or "min-height" or "max-height";

    private static string Property(string declaration)
    {
        var colon = declaration.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? string.Empty : declaration[..colon].Trim();
    }

    // Splits a style at its semicolons, but not at those in quotes or parentheses, as in a data URL
    private static List<string> Declarations(string style)
    {
        var declarations = new List<string>();
        var start = 0;
        var depth = 0;
        var quote = '\0';
        for (var i = 0; i < style.Length; i++)
        {
            var c = style[i];
            if (quote != '\0')
            {
                quote = c == quote ? '\0' : quote;
                continue;
            }

            switch (c)
            {
                case '"' or '\'':
                    quote = c;
                    break;
                case '(':
                    depth++;
                    break;
                case ')':
                    depth--;
                    break;
                case ';' when depth <= 0:
                    declarations.Add(style[start..i]);
                    start = i + 1;
                    break;
            }
        }

        declarations.Add(style[start..]);
        return declarations;
    }

    private static byte[] Gzip(byte[] bytes)
    {
        using var zipped = new MemoryStream();
        using (var gzip = new GZipStream(zipped, CompressionLevel.Optimal))
        {
            gzip.Write(bytes);
        }

        return zipped.ToArray();
    }

    // Twelve digits: finer than any renderer, without the noise the arithmetic leaves, as in 16.500000000000004
    private static string Format(double value) =>
        SvgNumber.Format(double.Parse(value.ToString("G12", CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture));

    private readonly record struct Box(double X, double Y, double Width, double Height)
    {
        /// <summary>The box as a <c>viewBox</c>.</summary>
        public override string ToString() =>
            $"{Format(X)} {Format(Y)} {Format(Width)} {Format(Height)}";
    }

    /// <summary>The changes to one SVG's text, made together so the positions found stay right.</summary>
    private sealed class Edits(string svg, SvgOutline outline)
    {
        private readonly List<(int Start, int End, string Text)> _edits = [];

        /// <summary>Sets an attribute of the root in place, adds it, or removes it for a null <paramref name="value" />.</summary>
        public void SetAttribute(string name, string? value)
        {
            foreach (var attribute in outline.RootAttributes)
            {
                if (!string.Equals(attribute.Name, name, StringComparison.Ordinal))
                {
                    continue;
                }

                if (value is null)
                {
                    var start = attribute.Start;
                    while (char.IsWhiteSpace(svg[start - 1]))
                    {
                        start--;
                    }

                    _edits.Add((start, attribute.End, string.Empty));
                }
                else if (!string.Equals(outline.Attributes[name], value, StringComparison.Ordinal))
                {
                    _edits.Add((attribute.ValueStart, attribute.End - 1, Escape(value)));
                }

                return;
            }

            if (value is not null)
            {
                _edits.Add((outline.RootNameEnd, outline.RootNameEnd, $" {name}=\"{Escape(value)}\""));
            }
        }

        /// <summary>
        ///     Puts the drawing in a group with <paramref name="transform" />, and in an svg that shows
        ///     <paramref name="viewport" /> as it stands, for each that is given. The definitions before the drawing are left
        ///     out unless they are measured against that viewport too, and the title unless a selector counts the children.
        /// </summary>
        public void WrapDrawing(SvgMatrix? transform, Box? viewport)
        {
            if (outline.Children is not { } children)
            {
                return;
            }

            var start = outline.HasSiblingSelector ? children.First
                : viewport is not null ? children.Definitions
                : children.Drawing;

            var open = new StringBuilder();
            var close = string.Empty;
            if (transform is { } m)
            {
                open.Append(
                    $"<{outline.Prefix}g transform=\"matrix({Format(m.M11)} {Format(m.M12)} {Format(m.M21)} " +
                    $"{Format(m.M22)} {Format(m.OffsetX)} {Format(m.OffsetY)})\">");
                close = $"</{outline.Prefix}g>";
            }

            if (viewport is { } box)
            {
                open.Append(
                    $"<{outline.Prefix}svg x=\"{Format(box.X)}\" y=\"{Format(box.Y)}\" width=\"{Format(box.Width)}\" " +
                    $"height=\"{Format(box.Height)}\" viewBox=\"{box}\" overflow=\"visible\">");
                close = $"</{outline.Prefix}svg>{close}";
            }

            // On lines of their own where the drawing and the root's end tag are
            var indent = string.Empty;
            if (TryGetIndent(start, out var startIndent, out var newLine))
            {
                indent = startIndent;
                open.Append(newLine).Append(indent);
            }

            _edits.Add((start, start, open.ToString()));
            if (TryGetIndent(children.End, out _, out newLine))
            {
                var lineStart = outline.LineStart(children.End);
                _edits.Add((lineStart, lineStart, indent + close + newLine));
            }
            else
            {
                _edits.Add((children.End, children.End, close));
            }
        }

        public string Apply()
        {
            var text = new StringBuilder(svg.Length + 256);
            var position = 0;
            // What is added at a place comes before what is removed from there. A stable sort, so what is added at one place
            // keeps its order
            foreach (var (start, end, replacement) in _edits.OrderBy(static edit => edit.Start)
                         .ThenBy(static edit => edit.End))
            {
                text.Append(svg, position, start - position).Append(replacement);
                position = end;
            }

            return text.Append(svg, position, svg.Length - position).ToString();
        }

        // The whitespace before position when nothing else is on its line, and the line break before it
        private bool TryGetIndent(int position, out string indent, out string newLine)
        {
            var lineStart = outline.LineStart(position);
            indent = svg[lineStart..position];
            newLine = lineStart > 1 && svg[lineStart - 2] == '\r' && svg[lineStart - 1] == '\n'
                ? "\r\n"
                : lineStart > 0 ? svg[(lineStart - 1)..lineStart] : string.Empty;
            return lineStart > 0 && string.IsNullOrWhiteSpace(indent);
        }

        private static string Escape(string value) => value.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&apos;", StringComparison.Ordinal);
    }
}
