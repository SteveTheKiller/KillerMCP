using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml.Linq;

namespace KillerMCP;

/// <summary>
/// Turns HTML into a small Word document, which KillerPDF can make a PDF from on a PC without Microsoft Edge.
/// It keeps what the elements mean: headings, lists, tables, links, text styles and embedded pictures.
/// Style sheets, scripts and everything outside the content itself are never read.
/// </summary>
internal sealed class HtmlWordDocument
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace Wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
    private static readonly XNamespace Pic = "http://schemas.openxmlformats.org/drawingml/2006/picture";

    // Letter paper with 18 mm margins, like the pages Microsoft Edge prints. Lengths are twentieths of a point.
    private const int PageWidth = 12240, PageHeight = 15840, PageMargin = 1021, TextWidth = PageWidth - 2 * PageMargin;
    private const int TextSize = 21, TableTextSize = 17;
    private const int MaximumNesting = 200, MaximumTables = 8, MaximumColumns = 200, MaximumCells = 50_000;

    // Elements whose content is not text for the reader.
    internal static readonly HashSet<string> RawElements = new(StringComparer.Ordinal) { "script", "style", "title", "textarea", "xmp", "iframe", "noembed", "noframes", "noscript" };
    private static readonly HashSet<string> SkippedElements = new(StringComparer.Ordinal) { "svg", "canvas", "video", "audio", "object", "template" };
    private static readonly HashSet<string> VoidElements = new(StringComparer.Ordinal) { "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr" };

    // Space a browser leaves around these elements.
    private static readonly Dictionary<string, int> Margins = new(StringComparer.Ordinal)
    {
        ["p"] = UsualParagraphSpace, ["pre"] = 210, ["xmp"] = 210, ["blockquote"] = 210, ["figure"] = 210, ["dl"] = 210, ["ul"] = 210, ["ol"] = 210, ["menu"] = 210,
        ["h1"] = 240, ["h2"] = 240, ["h3"] = 240, ["h4"] = 240, ["h5"] = 240, ["h6"] = 240,
    };

    private static readonly HashSet<string> Blocks = new(Margins.Keys, StringComparer.Ordinal)
    {
        "div", "section", "article", "main", "header", "footer", "nav", "aside", "address", "figcaption", "center", "details", "summary", "hgroup", "search",
        "form", "fieldset", "legend", "caption", "dt", "dd", "li",
    };

    private readonly record struct Style(int Size, bool Bold = false, bool Italic = false, bool Underline = false, bool Strike = false, bool Code = false,
        bool Mark = false, bool Link = false, bool Lines = false, bool Hidden = false, bool Centered = false, string? Position = null, int Indent = 0, string? Font = null);

    private sealed record OpenElement(string Name, Style Before, string? Address = null, StringBuilder? LinkText = null);

    /// <summary>Numbering is 1, a, A, i or I, as in HTML, and null for a list with dots.</summary>
    private sealed class ListState
    {
        public string? Numbering;
        public int Next = 1, Step = 1;
        // A list that counts down to 1 starts at the number of its entries, which is known at its end.
        public bool FromEnd;
        public int Entries;
        public readonly List<(XElement Marker, int Number)> Waiting = [];
    }

    /// <summary>The page itself or one table cell. Nothing inside a cell can close an element outside it.</summary>
    private sealed class Container(XElement element, Style before)
    {
        public readonly XElement Element = element;
        public readonly Style Before = before;
        public readonly List<OpenElement> Open = [];
        public readonly Stack<ListState> Lists = new();
        public string? Marker;
        /// <summary>The list that writes this marker's number at its end.</summary>
        public (ListState List, int Number)? Counted;
        public XElement? LastSpacing;
        public int Gap;
        public bool AfterTable;
        // Widths of the text so far, in twentieths of a point. A word ends where KillerPDF can start a new line.
        public int Word, LongestWord, Line, LongestLine;
    }

    private sealed class Table(Style before)
    {
        public readonly Style Before = before;
        public readonly List<XElement> Rows = [];
        public readonly List<(int Column, int Span, int Remaining)> Merged = [];
        public readonly Dictionary<int, (int Word, int Line)> Widths = [];
        public XElement? Row;
        public int Column, Columns, CellColumn, CellSpan;
        public bool CellOpen, InHead, GroupHidden, RowHidden;
    }

    private readonly XElement body = new(W + "body");
    private readonly Stack<Container> containers = new();
    private readonly Stack<Table> tables = new();
    private readonly List<(string Name, byte[] Data)> pictures = [];
    private readonly HashSet<Rune> unusual = [];
    private Style style = new(TextSize);
    private XElement? paragraph;
    private Style? space;
    private bool lineStart = true, dropLineEnd, japanese, unclosedSelect;
    private int breaks, column, cells, ignoredTables, paragraphSpace;

    private Container Current => containers.Peek();

    /// <summary>How many pictures and embedded parts could not be used.</summary>
    public int LeftOut { get; private set; }

    /// <summary>The characters that not every font has, to look for in the finished PDF.</summary>
    public IReadOnlySet<Rune> Unusual => unusual;

    /// <summary>The space around a paragraph in twentieths of a point, as browsers leave it when a page does not say.</summary>
    public const int UsualParagraphSpace = 210;

    /// <exception cref="InvalidOperationException">KillerPDF cannot draw this content. The message says why.</exception>
    public static HtmlWordDocument Read(string html, int paragraphSpace = UsualParagraphSpace)
    {
        // Japanese and Chinese share most characters, so the kana decide which font draws them.
        var document = new HtmlWordDocument { paragraphSpace = paragraphSpace, japanese = Decode(html).AsSpan().ContainsAnyInRange('\u3040', '\u30FF') };
        document.containers.Push(new Container(document.body, document.style));
        document.Parse(html);
        while (document.tables.Count > 0) document.CloseTable();
        while (document.Current.Open.Count > 0) document.CloseInnermost();
        document.EndParagraph();
        return document;
    }

    // The tokenizer. It accepts anything a browser does and never fails on broken markup.

    private void Parse(string html)
    {
        var position = 0;
        while (position < html.Length)
        {
            var open = html.IndexOf('<', position);
            if (open < 0) { AddText(Decode(html[position..])); return; }
            if (open > position) AddText(Decode(html[position..open]));
            var next = open + 1 < html.Length ? html[open + 1] : '\0';
            if (next is '!' or '?')
            {
                var comment = string.CompareOrdinal(html, open, "<!--", 0, 4) == 0;
                position = comment ? After(html, "-->", open + 2) : After(html, ">", open);
            }
            else if (char.IsAsciiLetter(next)) position = OpenTag(html, open + 1);
            else if (next == '/' && open + 2 < html.Length)
            {
                position = After(html, ">", open);
                if (char.IsAsciiLetter(html[open + 2])) Close(Name(html, open + 2));
            }
            else { AddText("<"); position = open + 1; }
        }
    }

    internal static int After(string html, string mark, int from) => html.IndexOf(mark, from, StringComparison.Ordinal) is >= 0 and var found ? found + mark.Length : html.Length;

    internal static string Name(string html, int from)
    {
        var end = from;
        while (end < html.Length && !IsSpace(html[end]) && html[end] is not ('/' or '>')) end++;
        return html[from..end].ToLowerInvariant();
    }

    private static bool IsSpace(char value) => value is ' ' or '\t' or '\n' or '\r' or '\f';

    private int OpenTag(string html, int position)
    {
        var name = Name(html, position);
        if (Attributes(html, position + name.Length, out var attributes, out var closed) is not { } next) return html.Length;
        position = next;

        if (RawElements.Contains(name))
        {
            var end = html.IndexOf("</" + name, position, StringComparison.OrdinalIgnoreCase);
            var text = html[position..(end < 0 ? html.Length : end)];
            if (name is "textarea" or "xmp")
            {
                Open(name, attributes);
                AddText(name == "xmp" ? text : Decode(text));
                Close(name);
            }
            else if (name == "iframe" && !style.Hidden) LeftOut++;
            return end < 0 ? html.Length : After(html, ">", end);
        }
        if (SkippedElements.Contains(name))
        {
            if (name != "template" && !style.Hidden) LeftOut++;
            return closed && name == "svg" ? position : SkipElement(html, name, position);
        }
        if (name == "select" && !unclosedSelect)
        {
            var end = html.IndexOf("</select", position, StringComparison.OrdinalIgnoreCase);
            // One without an end would take the rest of the page with it, so its options stay ordinary text.
            if (end < 0) unclosedSelect = true;
            else
            {
                if (!style.Hidden && !IsHidden(attributes)) AddChoices(html[position..end], attributes);
                return After(html, ">", end);
            }
        }
        Open(name, attributes);
        return position;
    }

    /// <summary>Reads a tag's attributes and returns where the tag ends, or null when the page ends first.</summary>
    internal static int? Attributes(string html, int position, out Dictionary<string, string> attributes, out bool closed)
    {
        attributes = new Dictionary<string, string>(StringComparer.Ordinal);
        closed = false;
        while (true)
        {
            while (position < html.Length && (IsSpace(html[position]) || html[position] == '/')) { closed = html[position] == '/'; position++; }
            if (position >= html.Length) return null;
            if (html[position] == '>') return position + 1;
            closed = false;
            var start = position++;
            while (position < html.Length && !IsSpace(html[position]) && html[position] is not ('=' or '/' or '>')) position++;
            var attribute = html[start..position].ToLowerInvariant();
            while (position < html.Length && IsSpace(html[position])) position++;
            var value = string.Empty;
            if (position < html.Length && html[position] == '=')
            {
                position++;
                while (position < html.Length && IsSpace(html[position])) position++;
                if (position >= html.Length) return null;
                var end = position;
                if (html[position] is '"' or '\'')
                {
                    end = html.IndexOf(html[position], position + 1);
                    if (end < 0) return null;
                    value = html[(position + 1)..end];
                    position = end + 1;
                }
                else
                {
                    while (end < html.Length && !IsSpace(html[end]) && html[end] != '>') end++;
                    value = html[position..end];
                    position = end;
                }
            }
            attributes.TryAdd(attribute, Decode(value, attribute: true));
        }
    }

    // What browsers read for the numbers 128 to 159, which old pages use as Windows characters.
    private const string WindowsCharacters = "\u20AC\u0081\u201A\u0192\u201E\u2026\u2020\u2021\u02C6\u2030\u0160\u2039\u0152\u008D\u017D\u008F\u0090\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u02DC\u2122\u0161\u203A\u0153\u009D\u017E\u0178";

    // The names that browsers also read without a semicolon.
    private static readonly HashSet<string> OpenNames = new(("amp lt gt quot nbsp iexcl cent pound curren yen brvbar sect uml copy ordf laquo not shy reg macr deg plusmn sup2 sup3 acute micro para middot cedil sup1 ordm raquo frac14 frac12 frac34 iquest "
        + "Agrave Aacute Acirc Atilde Auml Aring AElig Ccedil Egrave Eacute Ecirc Euml Igrave Iacute Icirc Iuml ETH Ntilde Ograve Oacute Ocirc Otilde Ouml times Oslash Ugrave Uacute Ucirc Uuml Yacute THORN szlig "
        + "agrave aacute acirc atilde auml aring aelig ccedil egrave eacute ecirc euml igrave iacute icirc iuml eth ntilde ograve oacute ocirc otilde ouml divide oslash ugrave uacute ucirc uuml yacute thorn yuml").Split(' '), StringComparer.Ordinal);

    // Names from HTML5 that .NET doesn't know, as far as pages are likely to use them.
    private static readonly Dictionary<string, string> NewNames = new(StringComparer.Ordinal)
    {
        ["AMP"] = "&", ["LT"] = "<", ["GT"] = ">", ["QUOT"] = "\"", ["COPY"] = "\u00A9", ["REG"] = "\u00AE", ["TRADE"] = "\u2122", ["Tab"] = "\t", ["NewLine"] = "\n",
        ["excl"] = "!", ["num"] = "#", ["dollar"] = "$", ["percnt"] = "%", ["lpar"] = "(", ["rpar"] = ")", ["ast"] = "*", ["plus"] = "+", ["comma"] = ",", ["period"] = ".", ["sol"] = "/",
        ["colon"] = ":", ["semi"] = ";", ["equals"] = "=", ["quest"] = "?", ["commat"] = "@", ["lbrack"] = "[", ["lsqb"] = "[", ["bsol"] = "\\", ["rbrack"] = "]", ["rsqb"] = "]", ["Hat"] = "^",
        ["lowbar"] = "_", ["grave"] = "`", ["lbrace"] = "{", ["lcub"] = "{", ["verbar"] = "|", ["vert"] = "|", ["rbrace"] = "}", ["rcub"] = "}", ["hyphen"] = "\u2010", ["dash"] = "\u2010",
        ["half"] = "\u00BD", ["frac13"] = "\u2153", ["frac23"] = "\u2154", ["frac18"] = "\u215B", ["frac38"] = "\u215C", ["frac58"] = "\u215D", ["frac78"] = "\u215E", ["div"] = "\u00F7", ["pm"] = "\u00B1",
        ["centerdot"] = "\u00B7", ["bullet"] = "\u2022", ["leq"] = "\u2264", ["geq"] = "\u2265", ["approx"] = "\u2248", ["numero"] = "\u2116", ["copysr"] = "\u2117",
        ["check"] = "\u2713", ["checkmark"] = "\u2713", ["cross"] = "\u2717", ["star"] = "\u2606", ["starf"] = "\u2605", ["bigstar"] = "\u2605", ["phone"] = "\u260E", ["female"] = "\u2640", ["male"] = "\u2642",
        ["leftarrow"] = "\u2190", ["uparrow"] = "\u2191", ["rightarrow"] = "\u2192", ["downarrow"] = "\u2193", ["square"] = "\u25A1", ["squ"] = "\u25A1", ["blacksquare"] = "\u25AA", ["cir"] = "\u25CB",
        ["Abreve"] = "\u0102", ["abreve"] = "\u0103", ["Aogon"] = "\u0104", ["aogon"] = "\u0105", ["Cacute"] = "\u0106", ["cacute"] = "\u0107", ["Ccaron"] = "\u010C", ["ccaron"] = "\u010D",
        ["Dcaron"] = "\u010E", ["dcaron"] = "\u010F", ["Dstrok"] = "\u0110", ["dstrok"] = "\u0111", ["Eogon"] = "\u0118", ["eogon"] = "\u0119", ["Ecaron"] = "\u011A", ["ecaron"] = "\u011B",
        ["Gbreve"] = "\u011E", ["gbreve"] = "\u011F", ["Idot"] = "\u0130", ["imath"] = "\u0131", ["inodot"] = "\u0131", ["Lstrok"] = "\u0141", ["lstrok"] = "\u0142", ["Nacute"] = "\u0143", ["nacute"] = "\u0144",
        ["Ncaron"] = "\u0147", ["ncaron"] = "\u0148", ["Odblac"] = "\u0150", ["odblac"] = "\u0151", ["Rcaron"] = "\u0158", ["rcaron"] = "\u0159", ["Sacute"] = "\u015A", ["sacute"] = "\u015B",
        ["Scedil"] = "\u015E", ["scedil"] = "\u015F", ["Tcedil"] = "\u0162", ["tcedil"] = "\u0163", ["Tcaron"] = "\u0164", ["tcaron"] = "\u0165", ["Uring"] = "\u016E", ["uring"] = "\u016F",
        ["Udblac"] = "\u0170", ["udblac"] = "\u0171", ["Zacute"] = "\u0179", ["zacute"] = "\u017A", ["Zdot"] = "\u017B", ["zdot"] = "\u017C", ["Zcaron"] = "\u017D", ["zcaron"] = "\u017E",
    };

    /// <summary>
    /// Turns character references into characters, as browsers do. An address with "&amp;copy=2" in it keeps its text,
    /// because in an attribute a name without a semicolon only counts when no letter, digit or equals sign follows.
    /// </summary>
    internal static string Decode(string text, bool attribute = false)
    {
        var from = text.IndexOf('&');
        if (from < 0) return text;
        var decoded = new StringBuilder(text.Length);
        var copied = 0;
        for (; from >= 0; from = text.IndexOf('&', from))
        {
            var end = from + 1;
            if (end < text.Length && text[end] == '#') end++;
            while (end < text.Length && char.IsAsciiLetterOrDigit(text[end])) end++;
            var name = text[(from + 1)..end];
            string? found = null;
            if (name.StartsWith('#'))
            {
                if (Character(name, out var length) is { } character) (found, end) = (character, from + 1 + length);
            }
            else if (end < text.Length && text[end] == ';') found = NewNames.GetValueOrDefault(name) ?? Known(name);
            if (found is not null) { if (end < text.Length && text[end] == ';') end++; }
            else
            {
                var length = Math.Min(name.Length, 6);
                while (length > 0 && !OpenNames.Contains(name[..length])) length--;
                var after = from + 1 + length;
                if (length > 0 && !(attribute && after < text.Length && (text[after] == '=' || char.IsAsciiLetterOrDigit(text[after])))) (found, end) = (Known(name[..length]), after);
            }
            if (found is not null)
            {
                decoded.Append(text, copied, from - copied).Append(found);
                copied = end;
            }
            from = end;
        }
        return decoded.Append(text, copied, text.Length - copied).ToString();

        static string? Known(string name) => WebUtility.HtmlDecode("&" + name + ";") is var known && known != "&" + name + ";" ? known : null;

        // Reads "#146" or "#x92" and what follows it, and says how much of that is the number.
        static string? Character(string name, out int length)
        {
            var hexadecimal = name.Length > 1 && name[1] is 'x' or 'X';
            var first = length = hexadecimal ? 2 : 1;
            while (length < name.Length && (hexadecimal ? char.IsAsciiHexDigit(name[length]) : char.IsAsciiDigit(name[length]))) length++;
            if (!int.TryParse(name.AsSpan(first, length - first), hexadecimal ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0 || !Rune.IsValid(number)) return null;
            return number is >= 128 and <= 159 ? WindowsCharacters[number - 128].ToString() : new Rune(number).ToString();
        }
    }

    /// <summary>Shows what a list to choose from shows: the chosen entry, or every entry of a list that is always open.</summary>
    private void AddChoices(string html, Dictionary<string, string> attributes)
    {
        var open = attributes.ContainsKey("multiple") || Number(attributes, "size") > 1;
        var entries = new List<string>();
        var chosen = 0;
        StringBuilder? entry = null;
        for (var position = 0; position < html.Length;)
        {
            var tag = html.IndexOf('<', position);
            entry?.Append(Decode(html[position..(tag < 0 ? html.Length : tag)]));
            if (tag < 0) break;
            var closing = tag + 1 < html.Length && html[tag + 1] == '/';
            var name = Name(html, tag + (closing ? 2 : 1));
            if (name is not ("option" or "optgroup")) { position = After(html, ">", tag); continue; }
            if (entry is not null) entries.Add(entry.ToString());
            entry = null;
            if (Attributes(html, tag + (closing ? 2 : 1) + name.Length, out var own, out _) is not { } next) break;
            position = next;
            if (closing || IsHidden(own)) continue;
            var label = own.GetValueOrDefault("label", "");
            if (name == "optgroup") { if (open) entries.Add(label); continue; }
            if (own.ContainsKey("selected")) chosen = entries.Count;
            // A label is shown in place of the text.
            if (label.Length > 0) entries.Add(label);
            else entry = new StringBuilder();
        }
        if (entry is not null) entries.Add(entry.ToString());
        if (open) foreach (var line in entries) { Open("div", []); AddText(line); Close("div"); }
        else if (chosen < entries.Count) AddText(entries[chosen]);
    }

    internal static int SkipElement(string html, string name, int position)
    {
        for (var depth = 1; depth > 0;)
        {
            position = html.IndexOf('<', position);
            if (position < 0 || position + 1 >= html.Length) return html.Length;
            var closing = html[position + 1] == '/';
            if (string.CompareOrdinal(html, position, "<!--", 0, 4) == 0) { position = After(html, "-->", position + 2); continue; }
            var end = After(html, ">", position);
            // Only a drawing can close itself. HTML ignores the slash elsewhere.
            if (Name(html, position + (closing ? 2 : 1)) == name && (closing || name != "svg" || html[end - 2] != '/')) depth += closing ? -1 : 1;
            position = end;
        }
        return position;
    }

    // Elements.

    private static bool IsHidden(Dictionary<string, string> attributes) =>
        attributes.ContainsKey("hidden") || attributes.TryGetValue("style", out var css) && string.Concat(css.Where(letter => !char.IsWhiteSpace(letter))).Contains("display:none", StringComparison.OrdinalIgnoreCase);

    private void Open(string name, Dictionary<string, string> attributes)
    {
        var hidden = IsHidden(attributes) || name == "datalist" || name == "dialog" && !attributes.ContainsKey("open");
        if (name is "table" or "thead" or "tbody" or "tfoot" or "tr" or "td" or "th") { OpenTablePart(name, attributes, hidden); return; }
        if (VoidElements.Contains(name))
        {
            if (!hidden && !style.Hidden) OpenVoid(name, attributes);
            return;
        }

        if (Blocks.Contains(name))
        {
            CloseOpen(["p"], []);
            if (name == "li") CloseOpen(["li"], ["ul", "ol", "menu"]);
            if (name is "dt" or "dd") CloseOpen(["dt", "dd"], ["dl"]);
            EndParagraph();
            LeaveSpace(Margin(name));
        }
        // A link ends the one before it, and what comes after a hidden link is shown again.
        if (name == "a") CloseOpen(["a"], []);
        var before = style;
        if (hidden) style = style with { Hidden = true };
        StringBuilder? linkText = null;
        string? address = null;
        switch (name)
        {
            case "h1": style = style with { Bold = true, Size = 36 }; break;
            case "h2": style = style with { Bold = true, Size = 32 }; break;
            case "h3": style = style with { Bold = true, Size = 25 }; break;
            case "h4": style = style with { Bold = true, Size = 21 }; break;
            case "h5": style = style with { Bold = true, Size = 17 }; break;
            case "h6": style = style with { Bold = true, Size = 14 }; break;
            case "b" or "strong" or "dt" or "summary" or "legend": style = style with { Bold = true }; break;
            case "i" or "em" or "cite" or "dfn" or "var" or "address": style = style with { Italic = true }; break;
            case "u" or "ins": style = style with { Underline = true }; break;
            case "s" or "strike" or "del": style = style with { Strike = true }; break;
            case "code" or "kbd" or "samp" or "tt": style = style with { Code = true }; break;
            case "pre" or "xmp" or "textarea": style = style with { Code = true, Lines = true }; column = 0; dropLineEnd = true; break;
            case "q": if (Current.Open.Count < MaximumNesting) AddText(InQuote() ? "\u2018" : "\u201C"); break;
            case "mark": style = style with { Mark = true }; break;
            case "sub": style = style with { Position = "subscript" }; break;
            case "sup": style = style with { Position = "superscript" }; break;
            case "small": style = style with { Size = Math.Max(12, style.Size * 5 / 6) }; break;
            case "big": style = style with { Size = Math.Min(72, style.Size * 6 / 5) }; break;
            case "center" or "caption": style = style with { Centered = true }; break;
            case "blockquote" or "dd" or "figure": style = Indented(); break;
            case "ul" or "ol" or "menu":
                style = Indented();
                int? first = name == "ol" && attributes.TryGetValue("start", out var start) && int.TryParse(start, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var from) ? from : null;
                var down = name == "ol" && attributes.ContainsKey("reversed");
                var numbering = name != "ol" ? null : attributes.GetValueOrDefault("type") is "a" or "A" or "i" or "I" ? attributes["type"] : "1";
                if (Current.Open.Count < MaximumNesting) Current.Lists.Push(new ListState { Numbering = numbering, Next = first ?? (down ? 0 : 1), Step = down ? -1 : 1, FromEnd = down && first is null });
                break;
            case "li":
                if (Current.Marker is not null) { Paragraph(); EndParagraph(); }
                if (Current.Open.Count < MaximumNesting && Current.Lists.TryPeek(out var list) && !style.Hidden)
                {
                    if (list.Numbering is not null && attributes.TryGetValue("value", out var value) && int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)) (list.Next, list.FromEnd) = (number, false);
                    Current.Marker = list.Numbering is { } kind ? Numbered(kind, list.Next) + "." : Current.Lists.Count % 2 == 1 ? "\u2022" : "\u25E6";
                    Current.Counted = list.FromEnd ? (list, list.Next) : null;
                    list.Entries++;
                    list.Next = unchecked(list.Next + list.Step);
                }
                break;
            case "a":
                address = !style.Hidden && attributes.TryGetValue("href", out var href) ? Address(href.Trim()) : null;
                if (address is not null) { style = style with { Link = true }; linkText = new StringBuilder(); }
                break;
        }
        // Deeper elements still show their text, only without a style of their own.
        if (Current.Open.Count < MaximumNesting) Current.Open.Add(new OpenElement(name, before, address, linkText));
        else style = before;
    }

    /// <summary>True inside one quote, or three, where the next one gets single marks.</summary>
    private bool InQuote() => Current.Open.Count(element => element.Name == "q") % 2 == 1;

    private static readonly (int Value, string Text)[] Romans =
        [(1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I")];

    /// <summary>A list number as a browser shows it: a number that has no letters or Roman form stays a number.</summary>
    private static string Numbered(string numbering, int number)
    {
        var text = string.Empty;
        if (numbering is "a" or "A" && number > 0)
            for (var rest = number; rest > 0; rest = (rest - 1) / 26) text = (char)('A' + (rest - 1) % 26) + text;
        else if (numbering is "i" or "I" && number is > 0 and < 4000)
            foreach (var (value, roman) in Romans)
                for (; number >= value; number -= value) text += roman;
        if (text.Length == 0) return number.ToString(CultureInfo.InvariantCulture);
        return numbering is "a" or "i" ? text.ToLowerInvariant() : text;
    }

    private Style Indented() =>style with { Indent = Math.Min(style.Indent + 600, 4800) };

    // Lists inside lists have no space of their own.
    private int Margin(string name) => name is "ul" or "ol" or "menu" && Current.Lists.Count > 0 ? 0 : name == "p" ? paragraphSpace : Margins.GetValueOrDefault(name);

    private void OpenVoid(string name, Dictionary<string, string> attributes)
    {
        switch (name)
        {
            case "br":
                if (style.Lines) { AddText("\n"); break; }
                Paragraph();
                breaks++;
                space = null;
                lineStart = true;
                Current.Word = Current.Line = 0;
                break;
            case "hr":
                CloseOpen(["p"], []);
                EndParagraph();
                LeaveSpace(105);
                AddLine();
                LeaveSpace(105);
                break;
            case "img": AddPicture(attributes); break;
            case "embed": LeftOut++; break;
            case "input":
                var type = attributes.GetValueOrDefault("type", "text").ToLowerInvariant();
                if (type is "checkbox" or "radio") AddText(attributes.ContainsKey("checked") ? "\u2611" : "\u2610");
                else if (type is not ("hidden" or "password")) AddText(attributes.GetValueOrDefault("value", ""));
                break;
        }
    }

    private void Close(string name)
    {
        if (name is "table" or "thead" or "tbody" or "tfoot" or "tr" or "td" or "th") { CloseTablePart(name); return; }
        CloseOpen([name], []);
    }

    /// <summary>Closes the innermost open element with one of these names and everything in it, unless a boundary comes first.</summary>
    private bool CloseOpen(ReadOnlySpan<string> names, ReadOnlySpan<string> boundaries)
    {
        var open = Current.Open;
        for (var index = open.Count - 1; index >= 0; index--)
        {
            if (names.Contains(open[index].Name))
            {
                while (open.Count > index) CloseInnermost();
                return true;
            }
            if (boundaries.Contains(open[index].Name)) return false;
        }
        return false;
    }

    private void CloseInnermost()
    {
        var element = Current.Open[^1];
        Current.Open.RemoveAt(Current.Open.Count - 1);
        if (element.Name == "li" && Current.Marker is not null && !style.Hidden) Paragraph();
        if (element.Name is "ul" or "ol" or "menu") if (Current.Lists.TryPop(out var list))
            foreach (var (marker, number) in list.Waiting) marker.Value = Numbered(list.Numbering!, list.Entries + number) + ".";
        if (Blocks.Contains(element.Name))
        {
            EndParagraph();
            LeaveSpace(Margin(element.Name));
        }
        if (element.Name == "q") AddText(InQuote() ? "\u2019" : "\u201D");
        style = element.Before;
        // KillerPDF draws a link's text without making it a link, so the address is printed after it.
        if (element.Address is not null && !element.LinkText!.ToString().Contains(Bare(element.Address), StringComparison.OrdinalIgnoreCase)) AddText(" (" + element.Address + ")");
    }

    private static string? Address(string href)
    {
        if (href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) return href[7..].Split('?')[0] is { Length: > 0 } mail ? mail : null;
        return href.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? href : null;
    }

    private static string Bare(string address) => address[(address.IndexOf("://", StringComparison.Ordinal) is >= 0 and var scheme ? scheme + 3 : 0)..].TrimEnd('/');

    // Tables.

    private void OpenTablePart(string name, Dictionary<string, string> attributes, bool hidden)
    {
        if (name == "table")
        {
            // Tables nested deeper than this become plain text.
            if (tables.Count >= MaximumTables) { ignoredTables++; return; }
            CloseOpen(["p"], []);
            EndParagraph();
            tables.Push(new Table(style));
            if (hidden) style = style with { Hidden = true };
            return;
        }
        if (tables.Count == 0 || ignoredTables > 0) { EndParagraph(); return; }
        var table = tables.Peek();
        if (table.CellOpen) CloseCell();
        CloseOpen(["caption"], []);
        // Text between the cells goes above the table, as in a browser.
        EndParagraph();
        if (name is "td" or "th")
        {
            OpenCell(table, name == "th", attributes);
            if (hidden) style = style with { Hidden = true };
            return;
        }
        CloseRow();
        if (name == "tr") (table.Row, table.RowHidden) = (new XElement(W + "tr"), hidden || table.GroupHidden);
        else (table.InHead, table.GroupHidden) = (name == "thead", hidden);
    }

    private void CloseTablePart(string name)
    {
        if (name == "table" && ignoredTables > 0) { ignoredTables--; EndParagraph(); return; }
        if (tables.Count == 0 || ignoredTables > 0) { EndParagraph(); return; }
        if (name == "table") { CloseTable(); return; }
        if (tables.Peek().CellOpen) CloseCell();
        if (name is "td" or "th") return;
        CloseRow();
        if (name != "tr") (tables.Peek().InHead, tables.Peek().GroupHidden) = (false, false);
    }

    private void OpenCell(Table table, bool heading, Dictionary<string, string> attributes)
    {
        if (table.Row is null) (table.Row, table.RowHidden) = (new XElement(W + "tr"), table.GroupHidden);
        if (table.RowHidden)
        {
            // A browser takes a hidden row out of the table, so its cells are read and then dropped.
            (table.CellSpan, table.CellOpen) = (0, true);
            EndParagraph();
            containers.Push(new Container(new XElement(W + "tc"), style));
            style = new Style(TableTextSize, Hidden: true);
            return;
        }
        AddMergedCells(table, false);
        var span = Math.Min(Number(attributes, "colspan"), 100);
        var rows = Number(attributes, "rowspan");
        // Every cell past the last column goes below the ones before it, so no text is lost.
        if (table.Column + span > MaximumColumns) (span, rows) = (1, 1);
        if (table.Column < MaximumColumns || table.Row.Elements(W + "tc").LastOrDefault() is not { } cell)
        {
            cell = Cell(span, heading, rows > 1 ? "restart" : null);
            table.Row.Add(cell);
            table.CellColumn = table.Column;
            table.Column += span;
        }
        table.CellSpan = span;
        if (rows > 1)
        {
            table.Merged.RemoveAll(other => other.Column == table.CellColumn);
            table.Merged.Add((table.CellColumn, span, Math.Min(rows, 65534) - 1));
        }
        table.CellOpen = true;
        EndParagraph();
        containers.Push(new Container(cell, style));
        style = new Style(TableTextSize, Bold: heading, Hidden: style.Hidden);
    }

    private static int Number(Dictionary<string, string> attributes, string name) =>
        attributes.TryGetValue(name, out var text) && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : 1;

    private XElement Cell(int span, bool heading, string? merge)
    {
        if (++cells > MaximumCells) throw new InvalidOperationException("A table has too many cells for KillerPDF. Install Microsoft Edge to create this PDF, or split the table");
        return new XElement(W + "tc", new XElement(W + "tcPr",
            span > 1 ? new XElement(W + "gridSpan", new XAttribute(W + "val", span)) : null,
            merge is not null ? new XElement(W + "vMerge", new XAttribute(W + "val", merge)) : null,
            heading ? new XElement(W + "shd", new XAttribute(W + "val", "clear"), new XAttribute(W + "fill", "EEEEEE")) : null));
    }

    /// <summary>Adds the cells that a taller cell from a row above still covers.</summary>
    private void AddMergedCells(Table table, bool toEnd)
    {
        while (true)
        {
            var next = -1;
            for (var index = 0; index < table.Merged.Count; index++)
            {
                var start = table.Merged[index].Column;
                if (toEnd ? start >= table.Column && (next < 0 || start < table.Merged[next].Column) : start == table.Column) next = index;
            }
            if (next < 0) return;
            var (at, span, remaining) = table.Merged[next];
            for (; table.Column < at; table.Column++) table.Row!.Add(Filled(Cell(1, false, null)));
            table.Row!.Add(Filled(Cell(span, false, "continue")));
            table.Column = at + span;
            if (remaining > 1) table.Merged[next] = (at, span, remaining - 1);
            else table.Merged.RemoveAt(next);
        }
    }

    private static XElement Filled(XElement cell) { cell.Add(new XElement(W + "p")); return cell; }

    private void CloseCell()
    {
        var table = tables.Peek();
        while (Current.Open.Count > 0) CloseInnermost();
        if (Current.Marker is not null) Paragraph();
        EndParagraph();
        var cell = containers.Pop();
        cell.LastSpacing?.SetAttributeValue(W + "after", 0);
        if (cell.Element.Elements().All(child => child.Name == W + "tcPr")) Filled(cell.Element);
        style = cell.Before;
        if (table.CellSpan == 1)
        {
            var known = table.Widths.GetValueOrDefault(table.CellColumn);
            table.Widths[table.CellColumn] = (Math.Max(known.Word, cell.LongestWord), Math.Max(known.Line, cell.LongestLine));
        }
        table.CellOpen = false;
    }

    private void CloseRow()
    {
        var table = tables.Peek();
        if (table.Row is not { } row) return;
        if (row.HasElements)
        {
            AddMergedCells(table, true);
            if (table.InHead) row.AddFirst(new XElement(W + "trPr", new XElement(W + "tblHeader")));
            table.Rows.Add(row);
            table.Columns = Math.Max(table.Columns, table.Column);
        }
        else if (!table.RowHidden)
        {
            // A row without cells isn't shown, but the taller cells above still count it.
            for (var index = table.Merged.Count - 1; index >= 0; index--)
            {
                var (at, span, remaining) = table.Merged[index];
                if (remaining > 1) table.Merged[index] = (at, span, remaining - 1);
                else table.Merged.RemoveAt(index);
            }
        }
        table.RowHidden = false;
        table.Row = null;
        table.Column = 0;
    }

    private void CloseTable()
    {
        if (tables.Peek().CellOpen) CloseCell();
        CloseRow();
        EndParagraph();
        var table = tables.Pop();
        var hidden = style.Hidden;
        style = table.Before;
        if (table.Rows.Count == 0 || hidden) return;
        var widths = ColumnWidths(table, out var longest);
        AddTable(["top", "left", "bottom", "right", "insideH", "insideV"], widths, 75, table.Rows);
        Current.LongestLine = Math.Max(Current.LongestLine, longest);
    }

    private void AddTable(string[] lines, int[] widths, int padding, IEnumerable<XElement> rows)
    {
        // Two tables in a row keep the space the elements between them asked for.
        if (Current.AfterTable && Current.Gap > 0) { Paragraph(1); EndParagraph(); }
        Current.Element.Add(new XElement(W + "tbl",
            new XElement(W + "tblPr",
                new XElement(W + "tblBorders", lines.Select(line => new XElement(W + line, new XAttribute(W + "val", "single"), new XAttribute(W + "sz", 6), new XAttribute(W + "color", "999999")))),
                new XElement(W + "tblCellMar", new[] { "top", "left", "bottom", "right" }.Select(side => new XElement(W + side, new XAttribute(W + "w", padding), new XAttribute(W + "type", "dxa"))))),
            new XElement(W + "tblGrid", widths.Select(width => new XElement(W + "gridCol", new XAttribute(W + "w", width)))),
            rows));
        Current.LastSpacing = null;
        Current.AfterTable = true;
        Current.Gap = 0;
    }

    /// <summary>
    /// Gives each column the room its longest line needs, and shares what is missing without splitting words when that
    /// is possible. When it is not, the columns with the longest words give way, so short words stay whole.
    /// </summary>
    private static int[] ColumnWidths(Table table, out int longest)
    {
        const int padding = 170;
        var columns = Enumerable.Range(0, Math.Max(1, table.Columns)).Select(index => table.Widths.GetValueOrDefault(index)).ToArray();
        longest = (int)Math.Min(TextWidth, columns.Sum(width => (long)width.Line + padding));
        var least = columns.Select(width => padding + Math.Clamp(width.Word, 100, TextWidth)).ToArray();
        var wanted = columns.Select(width => padding + Math.Clamp(width.Line, 100, TextWidth)).ToArray();
        long smallest = least.Sum(width => (long)width), all = wanted.Sum(width => (long)width);
        if (all <= TextWidth) return wanted.Select(width => (int)((long)width * TextWidth / all)).ToArray();
        if (smallest < TextWidth) return least.Select((width, index) => width + (int)((wanted[index] - width) * (TextWidth - smallest) / (all - smallest))).ToArray();
        int room = TextWidth, open = least.Length;
        foreach (var width in least.Order())
        {
            if (width > room / open) break;
            room -= width;
            open--;
        }
        return open == 0 ? least : least.Select(width => Math.Min(width, Math.Max(1, room / open))).ToArray();
    }

    // Paragraphs and text.

    private void LeaveSpace(int size)
    {
        if (Current.LastSpacing is { } spacing) { if ((int)spacing.Attribute(W + "after")! < size) spacing.SetAttributeValue(W + "after", size); }
        else if (Current.AfterTable) Current.Gap = Math.Max(Current.Gap, size);
    }

    private XElement Paragraph(int? size = null)
    {
        if (paragraph is not null) return paragraph;
        var spacing = new XElement(W + "spacing", new XAttribute(W + "before", Current.Gap), new XAttribute(W + "after", 0));
        var properties = new XElement(W + "pPr", spacing);
        if (style.Indent > 0)
            properties.Add(new XElement(W + "ind", new XAttribute(W + "left", style.Indent), Current.Marker is null ? null : new XAttribute(W + "hanging", 360)));
        if (Current.Marker is not null)
            properties.Add(new XElement(W + "tabs", new XElement(W + "tab", new XAttribute(W + "val", "left"), new XAttribute(W + "pos", style.Indent))));
        if (style.Centered) properties.Add(new XElement(W + "jc", new XAttribute(W + "val", "center")));
        properties.Add(RunProperties(size is null ? style : style with { Size = size.Value }));
        paragraph = new XElement(W + "p", properties);
        Current.Element.Add(paragraph);
        Current.LastSpacing = spacing;
        Current.AfterTable = false;
        Current.Gap = 0;
        if (Current.Marker is { } marker)
        {
            var text = new XElement(W + "t", marker);
            if (Current.Counted is { } counted) counted.List.Waiting.Add((text, counted.Number));
            (Current.Marker, Current.Counted) = (null, null);
            paragraph.Add(new XElement(W + "r", RunProperties(style), text, new XElement(W + "tab")));
        }
        return paragraph;
    }

    private void EndParagraph()
    {
        // The last break in a block only ends its line, as in a browser.
        for (; breaks > 1 && paragraph is not null; breaks--) paragraph.Add(new XElement(W + "r", new XElement(W + "br")));
        breaks = 0;
        paragraph = null;
        space = null;
        lineStart = true;
        Current.Word = Current.Line = 0;
    }

    private void AddText(string raw)
    {
        if (style.Hidden || raw.Length == 0) return;
        var text = Readable(raw);
        if (style.Lines) { AddLines(text); return; }
        var shown = new StringBuilder(text.Length);
        foreach (var letter in text)
        {
            if (IsSpace(letter)) { if (!lineStart) space ??= style; continue; }
            // A space from before this text keeps its own look, so an underline starts at the word.
            if (space is { } look) { if (look == style) shown.Append(' '); else AddRun(" ", look); }
            space = null;
            lineStart = false;
            shown.Append(letter);
        }
        if (shown.Length > 0) AddRun(shown.ToString());
    }

    private void AddLines(string text)
    {
        var line = new StringBuilder();
        // The space before a text field, which can stand in the middle of a line.
        if (space is { } look) { AddRun(" ", look); space = null; }
        foreach (var letter in text)
        {
            if (letter == '\r') continue;
            if (letter == '\n')
            {
                if (dropLineEnd) { dropLineEnd = false; continue; }
                if (line.Length > 0) AddRun(line.ToString());
                line.Clear();
                Paragraph();
                EndParagraph();
                column = 0;
                continue;
            }
            dropLineEnd = false;
            if (letter == '\t') { var spaces = 8 - column % 8; line.Append(' ', spaces); column += spaces; }
            else { line.Append(letter); column++; }
        }
        if (line.Length == 0) return;
        AddRun(line.ToString());
        lineStart = false;
    }

    private void AddRun(string text, Style? look = null)
    {
        var target = Paragraph();
        for (; breaks > 0; breaks--) target.Add(new XElement(W + "r", new XElement(W + "br")));
        foreach (var (piece, font) in Pieces(text))
            target.Add(new XElement(W + "r", RunProperties((look ?? style) with { Font = font }), new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), piece)));
        foreach (var element in Current.Open) element.LinkText?.Append(text);
        foreach (var letter in text)
        {
            var width = LetterWidth(letter, look ?? style);
            Current.LongestLine = Math.Max(Current.LongestLine, Current.Line += width);
            Current.Word = letter == ' ' ? 0 : Current.Word + width;
            Current.LongestWord = Math.Max(Current.LongestWord, Current.Word);
            // KillerPDF starts a new line after these when it has to.
            if (letter is '-' or '/') Current.Word = 0;
        }
    }

    // How wide Arial draws the characters from space to ~, in thousandths of the text size.
    private static ReadOnlySpan<short> ArialWidths =>
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, 556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,
    ];

    /// <summary>The room a letter needs in twentieths of a point, rounded up.</summary>
    private static int LetterWidth(char letter, Style look)
    {
        // Letters outside ASCII are taken for wide ones, and Chinese, Japanese and Korean ones fill a square.
        var width = look.Code ? 550 : letter is >= ' ' and <= '~' ? ArialWidths[letter - ' '] : letter >= '\u2E80' ? 1000 : 700;
        if (look.Bold && !look.Code) width += width / 8;
        return (width * look.Size + 99) / 100;
    }

    /// <summary>
    /// Splits text where the font has to change. KillerPDF looks for a font one character at a time and finds
    /// none for Chinese and Japanese punctuation, so such text names a font that Windows has for all of it.
    /// </summary>
    private IEnumerable<(string Text, string? Font)> Pieces(string text)
    {
        if (Ascii.IsValid(text)) return [(text, null)];
        var pieces = new List<(string, string?)>();
        var piece = new StringBuilder();
        string? font = null;
        foreach (var rune in text.EnumerateRunes())
        {
            var next = rune.Value switch
            {
                >= 0x3130 and <= 0x318F or >= 0xAC00 and <= 0xD7A3 => "Malgun Gothic",
                >= 0x2E80 and <= 0x9FFF or >= 0xF900 and <= 0xFAFF or >= 0xFE10 and <= 0xFE6F or >= 0xFF00 and <= 0xFFEF or >= 0x20000 and <= 0x3FFFF => japanese ? "Yu Gothic" : "Microsoft YaHei",
                _ => null,
            };
            if (next != font && piece.Length > 0) { pieces.Add((piece.ToString(), font)); piece.Clear(); }
            font = next;
            piece.Append(rune);
        }
        pieces.Add((piece.ToString(), font));
        return pieces;
    }

    private static XElement RunProperties(Style style) => new(W + "rPr",
        (style.Font ?? (style.Code ? "Consolas" : null)) is { } font ? new XElement(W + "rFonts", new XAttribute(W + "ascii", font), new XAttribute(W + "hAnsi", font)) : null,
        style.Bold ? new XElement(W + "b") : null,
        style.Italic ? new XElement(W + "i") : null,
        style.Strike ? new XElement(W + "strike") : null,
        style.Link ? new XElement(W + "color", new XAttribute(W + "val", "0563C1")) : null,
        new XElement(W + "sz", new XAttribute(W + "val", style.Size)),
        style.Mark ? new XElement(W + "highlight", new XAttribute(W + "val", "yellow")) : null,
        style.Underline || style.Link ? new XElement(W + "u", new XAttribute(W + "val", "single")) : null,
        style.Position is not null ? new XElement(W + "vertAlign", new XAttribute(W + "val", style.Position)) : null);

    // KillerPDF draws characters one by one from left to right. These scripts need more than that: right-to-left
    // order, joined or reordered letters, or stacked marks.
    private static readonly (int First, int Last)[] UnsupportedScripts =
    [
        (0x0590, 0x109F), (0x1100, 0x11FF), (0x1700, 0x18AF), (0x1900, 0x1CFF), (0xA800, 0xAB2F), (0xABC0, 0xABFF), (0xD7B0, 0xD7FF),
        (0xFB1D, 0xFDFF), (0xFE70, 0xFEFE), (0x10800, 0x11FFF), (0x1E800, 0x1EFFF),
    ];

    private const string EverydayPunctuation = "\u2013\u2014\u2018\u2019\u201A\u201C\u201D\u201E\u2020\u2021\u2022\u2026\u2030\u2039\u203A\u20AC\u2122";

    /// <summary>Drops characters without a shape of their own and refuses scripts that KillerPDF would draw wrongly.</summary>
    private string Readable(string raw)
    {
        if (Ascii.IsValid(raw) && !raw.AsSpan().ContainsAnyInRange('\0', '\u001F') && !raw.Contains('\u007F')) return raw;
        var kept = new StringBuilder(raw.Length);
        foreach (var rune in raw.EnumerateRunes())
        {
            if (rune.Value is '\t' or '\n' or '\r') { kept.Append((char)rune.Value); continue; }
            if (rune.Value is '\f' or 0x2028 or 0x2029) { kept.Append('\n'); continue; }
            // Joiners, direction marks, soft hyphens, variation selectors and skin tones only change the character next to them.
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format
                || rune.Value is >= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF or >= 0x1F3FB and <= 0x1F3FF
                || (rune.Value & 0xFFFE) == 0xFFFE) continue;
            kept.Append(rune);
        }
        var text = kept.ToString().Normalize();
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value < 0x180) continue;
            foreach (var (first, last) in UnsupportedScripts)
                if (rune.Value >= first && rune.Value <= last)
                    throw new InvalidOperationException("KillerPDF cannot lay out this text yet. Arabic, Hebrew, Hindi, Thai and similar scripts need Microsoft Edge. Install it to create this PDF");
            if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpaceSeparator)
                && !(rune.IsBmp && EverydayPunctuation.Contains((char)rune.Value))) unusual.Add(rune);
        }
        return text;
    }

    private void AddLine()
    {
        var cell = new XElement(W + "tc", new XElement(W + "tcPr"), new XElement(W + "p", new XElement(W + "pPr", new XElement(W + "rPr", new XElement(W + "sz", new XAttribute(W + "val", 2))))));
        AddTable(["top"], [TextWidth], 0, [new XElement(W + "tr", cell)]);
    }

    // Pictures.

    private void AddPicture(Dictionary<string, string> attributes)
    {
        if (Embedded(attributes.GetValueOrDefault("src", "")) is not { } data || PictureSize(data) is not { } natural)
        {
            LeftOut++;
            if (attributes.GetValueOrDefault("alt", "").Trim() is { Length: > 0 } description) AddText("[" + description + "]");
            return;
        }
        var width = Pixels(attributes, "width");
        var height = Pixels(attributes, "height");
        var (shownWidth, shownHeight) = (width ?? (height is { } tall ? tall * natural.Width / natural.Height : natural.Width), height ?? (width is { } wide ? wide * natural.Height / natural.Width : natural.Height));
        var scale = Math.Min(1, Math.Min(TextWidth / 15d / shownWidth, (PageHeight - 2 * PageMargin) / 15d / shownHeight));
        var name = "picture" + (pictures.Count + 1);
        pictures.Add((name, data));
        if (space is { } look) AddRun(" ", look);
        var target = Paragraph();
        for (; breaks > 0; breaks--) target.Add(new XElement(W + "r", new XElement(W + "br")));
        target.Add(new XElement(W + "r", new XElement(W + "drawing", new XElement(Wp + "inline",
            new XElement(Wp + "extent", new XAttribute("cx", (long)Math.Max(1, shownWidth * scale * 9525)), new XAttribute("cy", (long)Math.Max(1, shownHeight * scale * 9525))),
            new XElement(A + "graphic", new XElement(A + "graphicData", new XAttribute("uri", Pic.NamespaceName),
                new XElement(Pic + "pic", new XElement(Pic + "blipFill", new XElement(A + "blip", new XAttribute(R + "embed", name))))))))));
        lineStart = false;
        space = null;
        var room = (int)(shownWidth * scale * 15);
        (Current.LongestLine, Current.LongestWord) = (Math.Max(Current.LongestLine, room), Math.Max(Current.LongestWord, room));
    }

    private static double? Pixels(Dictionary<string, string> attributes, string name) =>
        attributes.TryGetValue(name, out var text) && double.TryParse(text.Replace("px", "", StringComparison.OrdinalIgnoreCase), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out var value) && value is > 0 and < 100_000 ? value : null;

    private static byte[]? Embedded(string source)
    {
        source = source.Trim();
        var comma = source.IndexOf(',');
        if (comma < 0 || !source.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) || !source[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase)) return null;
        var text = source[(comma + 1)..];
        if (text.Contains('%')) text = Uri.UnescapeDataString(text);
        var data = new byte[text.Length / 4 * 3 + 3];
        return Convert.TryFromBase64String(text, data, out var length) ? data[..length] : null;
    }

    /// <summary>Reads the size of a PNG, GIF, BMP or JPEG picture, or null for anything KillerPDF would leave out.</summary>
    private static (double Width, double Height)? PictureSize(ReadOnlySpan<byte> data)
    {
        int width = 0, height = 0;
        if (data.Length > 24 && data.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10])) (width, height) = (Big(data[16..], 4), Big(data[20..], 4));
        else if (data.Length > 10 && data.StartsWith("GIF8"u8)) (width, height) = (data[6] | data[7] << 8, data[8] | data[9] << 8);
        else if (data.Length > 26 && data.StartsWith("BM"u8)) (width, height) = (BitConverter.ToInt32(data[18..]), (int)Math.Min(int.MaxValue, Math.Abs((long)BitConverter.ToInt32(data[22..]))));
        else if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]))
        {
            // The size is in the start of frame segment, C0 to CF without the three that hold tables.
            for (var at = 2; at + 9 < data.Length && data[at] == 0xFF; at += 2 + Big(data[(at + 2)..], 2))
                if (data[at + 1] is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC)) { (height, width) = (Big(data[(at + 5)..], 2), Big(data[(at + 7)..], 2)); break; }
        }
        return width > 0 && height > 0 && (long)width * height <= 40_000_000 ? (width, height) : null;
    }

    private static int Big(ReadOnlySpan<byte> data, int count)
    {
        var value = 0;
        for (var index = 0; index < count; index++) value = value << 8 | data[index];
        return value;
    }

    // The package.

    /// <summary>Writes the Word file. It has only what KillerPDF reads, and nothing in it points outside the file.</summary>
    public void Save(Stream output)
    {
        const string office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
        XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types", relations = "http://schemas.openxmlformats.org/package/2006/relationships";
        XElement Relation(string id, string type, string target) => new(relations + "Relationship", new XAttribute("Id", id), new XAttribute("Type", office + type), new XAttribute("Target", target));
        XElement Part(string name, string type) => new(types + "Override", new XAttribute("PartName", name), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.wordprocessingml." + type + "+xml"));
        XElement Kind(string extension, string type) => new(types + "Default", new XAttribute("Extension", extension), new XAttribute("ContentType", type));
        using var package = new ZipArchive(output, ZipArchiveMode.Create, true);
        void Add(string name, XElement root)
        {
            using var stream = package.CreateEntry(name).Open();
            new XDocument(root).Save(stream, SaveOptions.DisableFormatting);
        }
        Add("[Content_Types].xml", new XElement(types + "Types", Kind("rels", "application/vnd.openxmlformats-package.relationships+xml"), Kind("xml", "application/xml"), Kind("img", "image/png"),
            Part("/word/document.xml", "document.main"), Part("/word/styles.xml", "styles")));
        Add("_rels/.rels", new XElement(relations + "Relationships", Relation("document", "officeDocument", "word/document.xml")));
        Add("word/_rels/document.xml.rels", new XElement(relations + "Relationships", Relation("styles", "styles", "styles.xml"), pictures.Select(picture => Relation(picture.Name, "image", "media/" + picture.Name + ".img"))));
        Add("word/styles.xml", new XElement(W + "styles", new XElement(W + "docDefaults", new XElement(W + "rPrDefault", new XElement(W + "rPr",
            new XElement(W + "rFonts", new XAttribute(W + "ascii", "Arial"), new XAttribute(W + "hAnsi", "Arial")), new XElement(W + "color", new XAttribute(W + "val", "111111")), new XElement(W + "sz", new XAttribute(W + "val", TextSize)))))));
        body.Add(new XElement(W + "sectPr", new XElement(W + "pgSz", new XAttribute(W + "w", PageWidth), new XAttribute(W + "h", PageHeight)),
            new XElement(W + "pgMar", new[] { "top", "right", "bottom", "left" }.Select(side => new XAttribute(W + side, PageMargin)), new XAttribute(W + "header", 0), new XAttribute(W + "footer", 0))));
        Add("word/document.xml", new XElement(W + "document", body));
        foreach (var (name, data) in pictures)
        {
            using var stream = package.CreateEntry("word/media/" + name + ".img").Open();
            stream.Write(data);
        }
    }
}
