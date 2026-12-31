using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace KillerMCP;

/// <summary>
/// Reads a page before it becomes a PDF: its title, first heading and whether it has styles of its own, and every
/// picture, font, style sheet, script and frame it asks for. Nothing is ever fetched. A page from a file gets the
/// pictures, fonts and style sheets inside its own folder written into it, so the browser needs no file access,
/// and everything else is named in <see cref="Warnings"/>.
/// </summary>
internal sealed partial class HtmlPage
{
    public const long MaximumFileBytes = 10L * 1024 * 1024;
    private const long MaximumEmbeddedBytes = 64L * 1024 * 1024;
    private const int MaximumEmbeddedFiles = 1000, MaximumImports = 5, NamedPerWarning = 10, NamedLength = 120;

    private const string Network = "Left out, because making a PDF never uses the network";
    private const string Relative = "Left out, because a page given as content has no folder. Use path for a page with files beside it";
    private const string Outside = "Left out, because a page only gets files from its own folder";
    private const string Kind = "Left out, because only PNG, JPEG, GIF, BMP, WebP, AVIF and SVG pictures, WOFF, WOFF2, TTF and OTF fonts, and CSS files are used";
    private const string Unreadable = "Left out, because the file is missing or can't be opened";
    private const string TooMuch = "Left out, because the page's files are more than 64 MB or 1,000 altogether";
    private const string Embedded = "Left out, because frames and embedded parts aren't used";
    private const string Script = "Not run, because scripts are switched off, so anything they would add is missing";

    private static readonly Dictionary<string, string> Pictures = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".gif"] = "image/gif", [".bmp"] = "image/bmp",
        [".webp"] = "image/webp", [".avif"] = "image/avif", [".svg"] = "image/svg+xml",
    };
    private static readonly Dictionary<string, string> Fonts = new(StringComparer.OrdinalIgnoreCase)
    {
        [".woff"] = "font/woff", [".woff2"] = "font/woff2", [".ttf"] = "font/ttf", [".otf"] = "font/otf",
    };

    private readonly string? folder;
    private readonly List<(string Reason, List<string> Names)> left = [];
    private long embeddedBytes;
    private int embeddedFiles, headingPosition;

    private HtmlPage(string? folder) => this.folder = folder;

    /// <summary>The page, with its own files written into it.</summary>
    public string Html { get; private set; } = "";
    public string? Title { get; private set; }
    /// <summary>The text of the first h1, or null when there is none or it holds no text.</summary>
    public string? Heading { get; private set; }
    public bool HasHeading { get; private set; }
    /// <summary>True when the page brings a style sheet or a style attribute.</summary>
    public bool HasStyles { get; private set; }

    public IReadOnlyList<string> Warnings => [.. left.Select(item =>
    {
        var names = item.Names.Distinct(StringComparer.Ordinal).ToArray();
        var more = names.Length > NamedPerWarning ? $" and {names.Length - NamedPerWarning} more" : "";
        return $"{item.Reason}: {string.Join(", ", names.Take(NamedPerWarning))}{more}";
    })];

    /// <param name="folder">The folder of a page that came from a file, or null for a page given as text.</param>
    public static HtmlPage Read(string html, string? folder = null)
    {
        var page = new HtmlPage(folder);
        page.Parse(html);
        return page;
    }

    /// <summary>The page with a heading at the start of its body.</summary>
    public string WithHeading(string heading) => Html.Insert(headingPosition, "<h1>" + WebUtility.HtmlEncode(heading) + "</h1>");

    /// <summary>A page or style sheet as text, by its byte order mark, then the character set it names, then UTF-8.</summary>
    public static string Decode(byte[] bytes)
    {
        if (bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        if (bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE])) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF])) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        var named = Charset().Match(Encoding.Latin1.GetString(bytes, 0, Math.Min(bytes.Length, 1024))).Groups[1].Value;
        // A page that says UTF-16 in plain bytes is not, and browsers read it as UTF-8.
        if (named.Length > 0 && !named.StartsWith("utf-", StringComparison.OrdinalIgnoreCase))
        {
            // Browsers read these two as the Windows character set that holds them.
            if (named.Equals("iso-8859-1", StringComparison.OrdinalIgnoreCase) || named.Equals("us-ascii", StringComparison.OrdinalIgnoreCase)) named = "windows-1252";
            try { return (CodePagesEncodingProvider.Instance.GetEncoding(named) ?? Encoding.GetEncoding(named)).GetString(bytes); }
            catch (ArgumentException) { }
        }
        try { return new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { return CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(bytes); }
    }

    // ------------------------------------------------------------------------------------------
    // The page
    // ------------------------------------------------------------------------------------------

    private void Parse(string html)
    {
        var result = new StringBuilder(html.Length);
        StringBuilder? heading = null;
        var copied = 0;
        var position = 0;
        // Takes everything up to here as it is, and continues after what was replaced.
        void Replace(int from, int to, string text) { result.Append(html, copied, from - copied).Append(text); copied = to; }
        while (position < html.Length)
        {
            var open = html.IndexOf('<', position);
            heading?.Append(HtmlWordDocument.Decode(html[position..(open < 0 ? html.Length : open)]));
            if (open < 0 || open + 1 >= html.Length) break;
            var next = html[open + 1];
            if (next is '!' or '?')
            {
                position = string.CompareOrdinal(html, open, "<!--", 0, 4) == 0 ? HtmlWordDocument.After(html, "-->", open + 2) : HtmlWordDocument.After(html, ">", open);
                continue;
            }
            if (next == '/')
            {
                position = HtmlWordDocument.After(html, ">", open);
                var closing = HtmlWordDocument.Name(html, open + 2);
                if (closing == "h1") EndHeading();
                if (closing == "head" && headingPosition == 0) headingPosition = result.Length + position - copied;
                continue;
            }
            if (!char.IsAsciiLetter(next)) { position = open + 1; continue; }

            var name = HtmlWordDocument.Name(html, open + 1);
            if (HtmlWordDocument.Attributes(html, open + 1 + name.Length, out var attributes, out var closed) is not { } end) break;
            position = end;
            if (name == "h1" && !HasHeading) { HasHeading = true; heading = new StringBuilder(); }
            if (name == "br") heading?.Append(' ');
            // The PDF never uses these two, and disabled later they would wrap the page and break its own layout rules.
            if (name is "meta" or "base") { Replace(open, end, ""); continue; }
            if (name == "template") { position = HtmlWordDocument.SkipElement(html, name, position); continue; }

            if (HtmlWordDocument.RawElements.Contains(name))
            {
                var stop = html.IndexOf("</" + name, position, StringComparison.OrdinalIgnoreCase);
                if (stop < 0) stop = html.Length;
                var text = html[position..stop];
                var after = HtmlWordDocument.After(html, ">", Math.Min(stop, html.Length - 1));
                if (name == "title") Title ??= Clean(HtmlWordDocument.Decode(text));
                else if (name == "iframe") LeaveOut(Embedded, attributes.GetValueOrDefault("src") is { Length: > 0 } frame ? frame : "a frame");
                else if (name == "script" && RunsScript(attributes)) LeaveOut(Script, attributes.GetValueOrDefault("src") is { Length: > 0 } source ? source : "a script in the page");
                else if (name == "style")
                {
                    HasStyles = true;
                    if (Css(text, folder, 0) is var css && css != text) Replace(position, stop, css);
                }
                position = after;
                continue;
            }

            if (attributes.ContainsKey("style")) HasStyles = true;
            if (name == "link")
            {
                var kinds = attributes.GetValueOrDefault("rel", "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (!kinds.Contains("stylesheet", StringComparer.OrdinalIgnoreCase) || attributes.GetValueOrDefault("href") is not { Length: > 0 } sheet) continue;
                HasStyles = true;
                if (kinds.Contains("alternate", StringComparer.OrdinalIgnoreCase)) continue;
                if (Sheet(sheet, folder, 0) is { } own)
                    Replace(open, end, attributes.GetValueOrDefault("media") is { Length: > 0 } media ? $"<style media=\"{WebUtility.HtmlEncode(media)}\">{own}</style>" : $"<style>{own}</style>");
                continue;
            }
            if (Resources(name, attributes)) Replace(open, end, Tag(name, attributes, closed));
            if (name == "body") headingPosition = result.Length + position - copied;
        }
        EndHeading();
        Html = result.Append(html, copied, html.Length - copied).ToString();

        void EndHeading()
        {
            if (heading is not null) Heading = Clean(heading.ToString());
            heading = null;
        }
    }

    private static string? Clean(string text) => Spaces().Replace(text, " ").Trim() is { Length: > 0 } clean ? clean.Length > 1024 ? clean[..1024] : clean : null;

    // A script element also holds data that never runs, such as a page's description for search engines.
    private static bool RunsScript(Dictionary<string, string> attributes) =>
        attributes.GetValueOrDefault("type", "").Trim() is var type && (type.Length == 0 || type.Equals("module", StringComparison.OrdinalIgnoreCase) || type.Contains("javascript", StringComparison.OrdinalIgnoreCase) || type.Contains("ecmascript", StringComparison.OrdinalIgnoreCase));

    private static string Tag(string name, Dictionary<string, string> attributes, bool closed) =>
        "<" + name + string.Concat(attributes.Select(item => $" {item.Key}=\"{item.Value.Replace("&", "&amp;").Replace("\"", "&quot;")}\"")) + (closed ? " />" : ">");

    /// <summary>Looks at what a tag asks for. True when an address in it was replaced by the file itself.</summary>
    private bool Resources(string name, Dictionary<string, string> attributes)
    {
        var changed = false;
        void Picture(string attribute)
        {
            if (attributes.GetValueOrDefault(attribute)?.Trim() is not { Length: > 0 } address || Embed(address, folder, Pictures) is not { } data) return;
            attributes[attribute] = data;
            changed = true;
        }
        if (attributes.GetValueOrDefault("style") is { Length: > 0 } style && Css(style, folder, 0) is var css && css != style) { attributes["style"] = css; changed = true; }
        switch (name)
        {
            case "img" or "source" or "input": Picture("src"); Choices(); break;
            case "video": Picture("poster"); if (attributes.GetValueOrDefault("src") is { Length: > 0 } film) LeaveOut(Embedded, film); break;
            case "audio" or "embed": if (attributes.GetValueOrDefault("src") is { Length: > 0 } part) LeaveOut(Embedded, part); break;
            case "object": if (attributes.GetValueOrDefault("data") is { Length: > 0 } data) LeaveOut(Embedded, data); break;
            case "body" or "table" or "tr" or "td" or "th": Picture("background"); break;
            case "image" or "feimage": Picture("href"); Picture("xlink:href"); break;
            // A drawing's part from another file. One from the page itself starts with #.
            case "use":
                foreach (var link in new[] { "href", "xlink:href" })
                    if (attributes.GetValueOrDefault(link)?.Trim() is { Length: > 0 } drawing && !drawing.StartsWith('#')) LeaveOut(Embedded, drawing);
                break;
        }
        return changed;

        // Every size of a picture in a srcset. The address ends at a space, and a comma ends each choice.
        void Choices()
        {
            if (attributes.GetValueOrDefault("srcset") is not { Length: > 0 } set) return;
            var choices = new List<string>();
            foreach (Match choice in SetChoice().Matches(set))
            {
                var address = choice.Groups[1].Value.TrimEnd(',');
                if (Embed(address, folder, Pictures) is { } data) { address = data; changed = true; }
                choices.Add(address + choice.Groups[2].Value.TrimEnd());
            }
            if (changed) attributes["srcset"] = string.Join(", ", choices);
        }
    }

    // ------------------------------------------------------------------------------------------
    // Style sheets
    // ------------------------------------------------------------------------------------------

    private string Css(string css, string? from, int depth) => CssPart().Replace(css, match =>
    {
        // Comments and plain text are matched first, so an address inside one is never taken for a real one.
        if (match.Groups["import"].Success)
        {
            var media = match.Groups["media"].Value.Trim();
            if (Sheet(Address(match), from, depth + 1) is not { } own) return match.Value;
            // A layer and a condition can come before the media, in that order, and each has a rule of its own.
            if (ImportLayer.Match(media) is { Success: true } layer)
            {
                own = $"@layer {layer.Groups["name"].Value.Trim()}{{{own}}}";
                media = media[layer.Length..].TrimStart();
            }
            if (media.StartsWith("supports(", StringComparison.OrdinalIgnoreCase) && ClosingBracket(media, "supports".Length) is var end and > 0)
            {
                own = $"@supports {media["supports".Length..(end + 1)]}{{{own}}}";
                media = media[(end + 1)..].TrimStart();
            }
            return media.Length == 0 ? own : $"@media {media}{{{own}}}";
        }
        if (!match.Groups["url"].Success) return match.Value;
        var address = Address(match);
        return Embed(address, from, Pictures, Fonts) is { } data ? $"url(\"{data}\")" : match.Value;
    });

    private static readonly Regex ImportLayer = new(@"^layer(?:\((?<name>[^(){};]*)\)|(?=\s|$))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Where the bracket that opens at this place closes, or -1.
    private static int ClosingBracket(string text, int open)
    {
        var depth = 0;
        for (var index = open; index < text.Length; index++)
        {
            if (text[index] == '(') depth++;
            else if (text[index] == ')' && --depth == 0) return index;
        }
        return -1;
    }

    private static string Address(Match match) => CssEscape().Replace(match.Groups["a"].Value, escape =>
        escape.Groups[1].Value is { Length: > 0 } code && int.TryParse(code, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value) && Rune.IsValid(value) ? new Rune(value).ToString() : escape.Groups[2].Value).Trim();

    private string? Sheet(string address, string? from, int depth)
    {
        if (depth > MaximumImports) { LeaveOut(TooMuch, address); return null; }
        if (Load(address, from, [new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [".css"] = "text/css" }]) is not { } file) return null;
        // Nothing in a style sheet may end the element it is written into.
        return Css(Decode(file.Bytes), Path.GetDirectoryName(file.Path), depth).Replace("</", "<\\/", StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------
    // Files
    // ------------------------------------------------------------------------------------------

    /// <summary>The file an address names as a data URL, or null when it stays as it is.</summary>
    private string? Embed(string address, string? from, params Dictionary<string, string>[] kinds)
    {
        // These are part of the page already.
        if (address.Length == 0 || address[0] == '#' || address.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || address.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) return null;
        return Load(address, from, kinds) is { } file ? $"data:{file.Type};base64,{Convert.ToBase64String(file.Bytes)}" : null;
    }

    private (string Path, string Type, byte[] Bytes)? Load(string address, string? from, Dictionary<string, string>[] kinds)
    {
        (string, string, byte[])? No(string reason) { LeaveOut(reason, address); return null; }
        if (Scheme().Match(address) is { Success: true } scheme) return No(scheme.Value.Equals("file:", StringComparison.OrdinalIgnoreCase) ? Outside : Network);
        // Two slashes name a server, on the web and in Windows alike.
        if (address[0] is '/' or '\\') return No(address.Length > 1 && address[1] is '/' or '\\' ? Network : folder is null ? Relative : Outside);
        if (folder is null || from is null) return No(Relative);
        try
        {
            var name = Uri.UnescapeDataString(address.Split('?', '#')[0]);
            // A drive, a stream or a device needs a colon, and none of them is inside the page's folder.
            if (name.Contains(':', StringComparison.Ordinal)) return No(Outside);
            var path = Path.GetFullPath(Path.Combine(from, name));
            if (!AgentPaths.IsInside(path, Path.GetFullPath(folder))) return No(Outside);
            if (kinds.Select(kind => kind.GetValueOrDefault(Path.GetExtension(path))).FirstOrDefault(found => found is not null) is not { } type) return No(Kind);
            if (AgentPaths.ReadRefusal(path) is not null) return No(Unreadable);
            // A link inside the folder can still lead out of it.
            if (!AgentPaths.IsInside(AgentPaths.Resolve(path), AgentPaths.Resolve(folder))) return No(Outside);
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (++embeddedFiles > MaximumEmbeddedFiles || embeddedBytes + file.Length > MaximumEmbeddedBytes) return No(TooMuch);
            embeddedBytes += file.Length;
            var bytes = new byte[file.Length];
            file.ReadExactly(bytes);
            return (path, type, bytes);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return No(Unreadable); }
    }

    private void LeaveOut(string reason, string name)
    {
        name = Spaces().Replace(name.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? "a data URL" : name, " ").Trim();
        if (name.Length > NamedLength) name = name[..NamedLength] + "...";
        if (left.FirstOrDefault(item => item.Reason == reason) is not { Names: { } names }) left.Add((reason, names = []));
        names.Add(name);
    }

    [GeneratedRegex(@"charset\s*=?\s*[""']?\s*([A-Za-z0-9_-]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Charset();
    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)] private static partial Regex Spaces();
    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9+.-]+:", RegexOptions.CultureInvariant)] private static partial Regex Scheme();
    [GeneratedRegex(@"([^\s,]\S*)(\s+[^,]*)?,?", RegexOptions.CultureInvariant)] private static partial Regex SetChoice();
    [GeneratedRegex(@"\\(?:([0-9A-Fa-f]{1,6})\s?|(.))", RegexOptions.Singleline | RegexOptions.CultureInvariant)] private static partial Regex CssEscape();

    // Comments, then @import, then url(), then plain text. A page is untrusted and can be long, so the time this takes
    // must grow with its length only.
    private static Regex CssPart() => CssParts;
    private static readonly Regex CssParts = new(
        @"/\*(?:[^*]|\*+[^*/])*(?:\*+/)?"
        + @"|(?<import>@import)\s*(?:url\(\s*)?(?:""(?<a>(?:[^""\\]|\\.)*)""|'(?<a>(?:[^'\\]|\\.)*)'|(?<a>[^\s""'();]+))\s*\)?(?<media>[^;{}]*);?"
        + @"|(?<url>url\()\s*(?:""(?<a>(?:[^""\\]|\\.)*)""|'(?<a>(?:[^'\\]|\\.)*)'|(?<a>(?:[^\s""'()\\]|\\.)*))\s*\)"
        + @"|""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'",
        RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);
}
