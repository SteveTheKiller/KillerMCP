using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using KillerMCP;

/// <summary>Checks that killer_create_pdf uses KillerPDF when Microsoft Edge is not installed.</summary>
internal static class PdfWithoutEdgeChecks
{
    private const string ModeVariable = "KILLERMCP_PDF_WITHOUT_EDGE";
    private const string KeptVariable = "KILLERMCP_PDF_WITHOUT_EDGE_KEPT";
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    // A one pixel PNG.
    private const string Picture = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";

    // Pages as KillerNotes exports them: the title only in the head, a style sheet with narrow paragraph margins, and
    // colors as spans.
    private static string NotePage(string body) => "<!DOCTYPE html><html><head><meta charset=\"utf-8\"/><title>Head title</title><style>body{background:#1E1E1E;color:#EEEEEE}p{margin:0 0 2px 0}</style></head><body>" + body + "</body></html>";
    private static readonly Dictionary<int, string> Notes = new()
    {
        [1] = NotePage("<p>First line</p><p>H<sub>2</sub>O <span style=\"color:#C00000;background:#FFFF00;\"><b>red</b></span></p>"
            + "<ol type=\"a\" start=\"26\"><li>z</li><li>after z</li></ol><ol type=\"A\"><li>big</li></ol><ol type=\"i\" start=\"4\"><li>four</li><li>five</li></ol><ol type=\"I\" start=\"1999\"><li>year</li></ol><ol type=\"i\" start=\"0\"><li>zero</li></ol>"
            + "<hr/><table><tr><td rowspan=\"2\">tall</td><td>one</td></tr><tr><td>two</td></tr></table><p><img src=\"" + Picture + "\"/></p><p><a href=\"https://example.com/\" target=\"_blank\" rel=\"noopener\">site</a></p>"),
        [2] = NotePage("<p>Second</p><p><img src=\"data:image/tiff;base64,SUkqAA==\"/></p>"),
        [3] = NotePage("<p>\u0645\u0631\u062D\u0628\u0627</p>"),
    };

    // The columns Killendar and KillerShell answer with.
    private const string Agenda = """
        [{"id":"3f2504e0-4f89-41d3-9a0c-0305e82c3300","title":"Planning for the server move with everyone","start":"2026-12-28T09:00:00.0000000","end":"2026-12-28T10:30:00.0000000","allDay":false,"location":"Office <2>, Springfield","categories":"Work;Important","recurring":false}]
        """;
    private static readonly string LongNames = "{\"entries\":[{\"name\":\"" + new string('a', 120) + ".bin\",\"path\":\"C:\\\\Users\\\\some_one\\\\" + new string('a', 120) + ".bin\",\"isDirectory\":false,\"sizeBytes\":12345678}]}";
    private static readonly string LongRussianName = "{\"entries\":[{\"name\":\"" + string.Concat(Enumerable.Repeat("\\u0436", 90)) + "\"}]}";

    /// <summary>Stands in for KillerPDF. Its PDF holds the document's text, so its text export can read it back.</summary>
    public static bool Serve(string[] args)
    {
        if (Environment.GetEnvironmentVariable(ModeVariable) is not { Length: > 0 } mode || args.Length == 0 || args[0].StartsWith("--review", StringComparison.Ordinal)) return false;
        File.AppendAllText(Path.Combine(Path.GetDirectoryName(Environment.GetEnvironmentVariable(KeptVariable))!, "runs.txt"), args[0] + "\n");
        // The other apps whose tools make a PDF.
        switch (args[0])
        {
            case "export": File.WriteAllText(args[^1], Notes[int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture)]); return true;
            case "agenda": Console.Write(Agenda); return true;
            case "list": Console.Write(mode switch { "arabic name" => "{\"entries\":[{\"name\":\"\\u0645\\u0631\\u062D\\u0628\\u0627.txt\"}]}", "long names" => LongNames, "long Russian name" => LongRussianName, _ => "{\"entries\":[{\"name\":\"a & b.txt\",\"length\":12}]}" }); return true;
            case "/help": Console.Write("killerscan network killerscan locations /scan [targets] /probe <IPv4>"); return true;
            case "/scan": Console.Write("[{\"IpAddress\":\"192.168.8.10\",\"Hostname\":\"printer\"}]"); return true;
            case "--merge": File.Copy(args[2], args[1]); return true;
            case "--headless":
                // Microsoft Edge, which keeps the page it was given.
                File.Copy(new Uri(args[^1]).LocalPath, Environment.GetEnvironmentVariable(KeptVariable)!, true);
                File.WriteAllText(args.Single(value => value.StartsWith("--print-to-pdf=", StringComparison.Ordinal))[15..], "%PDF-1.7\ncompleted\n%%EOF\n");
                return true;
        }
        if (args[0] == "--help")
        {
            Console.Write(mode == "old" ? "  killerpdf merge <out.pdf> <in.pdf>\n" : "  killerpdf export <in.pdf> <out.txt>\n  killerpdf convert-office <in.docx> <out.pdf>\n");
            return true;
        }
        if (args[0] == "--convert-office")
        {
            if (mode == "fails") { Console.Write("Could not convert the file: fixture reason"); Environment.ExitCode = 1; return true; }
            File.Copy(args[1], Environment.GetEnvironmentVariable(KeptVariable)!, true);
            var text = string.Concat(Document(args[1]).Descendants(W + "t").Select(item => item.Value));
            File.WriteAllText(args[2], "%PDF-1.7\n" + Convert.ToBase64String(Encoding.UTF8.GetBytes(text)) + "\n%%EOF\n");
            return true;
        }
        if (args[0] == "--export")
        {
            var text = Encoding.UTF8.GetString(Convert.FromBase64String(File.ReadAllLines(args[1])[1]));
            if (mode.StartsWith("drops ", StringComparison.Ordinal)) text = text.Replace(mode[6..], "", StringComparison.Ordinal);
            File.WriteAllText(args[2], text);
            return true;
        }
        Environment.ExitCode = 9;
        return true;
    }

    private static XDocument Document(string package)
    {
        using var archive = ZipFile.OpenRead(package);
        using var part = archive.GetEntry("word/document.xml")!.Open();
        return XDocument.Load(part);
    }

    public static async Task RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "killermcp-without-edge-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var kept = Path.Combine(root, "kept.docx");
        Environment.SetEnvironmentVariable(KeptVariable, kept);
        var serial = 0;
        void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

        async Task<(AppCallResult Result, string Output)> Call(string content, string format = "html", string mode = "works", bool killerPdf = true)
        {
            Environment.SetEnvironmentVariable(ModeVariable, mode);
            File.Delete(kept);
            var output = Path.Combine(root, ++serial + ".pdf");
            var tool = IntegrationAdapter.Create(null, null, null, null, killerPdf ? Environment.ProcessPath : null, new IntegrationPdfOptions { WithoutEdge = true, TemporaryRoot = root })
                .Single(item => item.Tool.Name == "killer_create_pdf");
            var result = await tool.CallAsync(JsonSerializer.SerializeToElement(new { content, format, title = "Fixture title", output }), CancellationToken.None);
            Require(!Directory.EnumerateDirectories(root, "killermcp-integration-*").Any(), "A temporary folder was left behind.");
            Require(File.Exists(output) == !result.IsError, "The PDF and the answer disagree: " + result.Text);
            return (result, output);
        }

        async Task<(XElement Body, string Note)> Page(string content, string format = "html")
        {
            var (result, output) = await Call(content, format);
            Require(!result.IsError, "The page was refused: " + result.Text);
            using var answer = JsonDocument.Parse(result.Text);
            Require(answer.RootElement.GetProperty("output").GetString() == output && answer.RootElement.GetProperty("createdWith").GetString() == "KillerPDF", "The answer does not say who made the PDF: " + result.Text);
            return (Document(kept).Root!.Element(W + "body")!, answer.RootElement.GetProperty("note").GetString()!);
        }

        static string Text(XElement element) => string.Concat(element.Descendants().Select(item => item.Name == W + "t" ? item.Value : item.Name == W + "br" ? "\n" : item.Name == W + "tab" && item.Parent!.Name == W + "r" ? "\t" : ""));
        static string[] Lines(XElement body) => body.Elements(W + "p").Select(Text).ToArray();

        try
        {
            var (body, note) = await Page("<h2>Part</h2><p>One &amp; <b>two</b>\n  three<br>four</p><ul><li>First<li>Second<ol start=3><li>Inner</ol></ul>tail");
            Require(Lines(body).SequenceEqual(["Fixture title", "Part", "One & two three\nfour", "\u2022\tFirst", "\u2022\tSecond", "3.\tInner", "tail"]), "The page's text changed: " + string.Join(" | ", Lines(body)));
            Require(body.Descendants(W + "r").Any(run => Text(run) == "two" && run.Descendants(W + "b").Any()), "Bold text lost its weight, or the space before it is bold too.");
            Require(note.Contains("Microsoft Edge", StringComparison.Ordinal) && note.Contains("styles", StringComparison.Ordinal), "The note does not explain the result: " + note);
            Console.WriteLine("PASS KillerPDF makes the PDF without Edge");

            (body, note) = await Page("a <b> \t& c\n  indented\n\nlast", "text");
            Require(Lines(body).SequenceEqual(["Fixture title", "a <b>   & c", "  indented", "", "last"]), "Plain text changed: " + string.Join(" | ", Lines(body)));
            Require(!note.Contains("styles", StringComparison.Ordinal), "Plain text has no styles to mention.");
            Console.WriteLine("PASS plain text keeps its lines and spaces");

            (body, _) = await Page("<table><caption>Devices</caption><thead><tr><th>Name<th colspan=2>Address</thead><tr><td rowspan=2>Tall<td>1<td>2<tr><td>3</td><td>4</td></tr></table><p>after</p>");
            var table = body.Elements(W + "tbl").Single();
            var rows = table.Elements(W + "tr").Select(row => string.Join(",", row.Elements(W + "tc").Select(cell => Text(cell) + "/" + (cell.Descendants(W + "gridSpan").FirstOrDefault()?.Attribute(W + "val")?.Value ?? "1") + (cell.Descendants(W + "vMerge").Any() ? "m" : "")))).ToArray();
            Require(rows.SequenceEqual(["Name/1,Address/2", "Tall/1m,1/1,2/1", "/1m,3/1,4/1"]), "The table changed: " + string.Join(" | ", rows));
            Require(table.Element(W + "tblGrid")!.Elements(W + "gridCol").Count() == 3 && table.Elements(W + "tr").First().Descendants(W + "tblHeader").Any() && table.Descendants(W + "insideH").Any(), "The table lost its columns, heading row or lines.");
            Require(Lines(body).SequenceEqual(["Fixture title", "Devices", "after"]), "Text around the table changed: " + string.Join(" | ", Lines(body)));
            (body, _) = await Page("<table><tr><td>outer<table><tr><td>inner</td></tr></table></td><td>next</td></tr></table>");
            Require(body.Elements(W + "tbl").Single().Elements(W + "tr").Single().Elements(W + "tc").Count() == 2 && body.Descendants(W + "tbl").Count() == 2, "A table inside a table was not kept.");
            Console.WriteLine("PASS tables keep cells, spans and headings");

            (body, _) = await Page("<head><title>No</title><style>p{color:red}</style></head><script>no('<p>no</p>')</script><!-- no --><p hidden>no<p>yes<div style='color:red; display : none'>no<b>no</b></div><template><p>no</p></template>");
            Require(Lines(body).SequenceEqual(["Fixture title", "yes"]), "Hidden content was printed: " + string.Join(" | ", Lines(body)));
            (body, _) = await Page("<p><a href='https://example.com/a?b=1&amp;c=2'>site</a> <a href='https://example.com/'>example.com</a> <a href='javascript:x()'>run</a> <a href='#top'>top</a> <a href='mailto:a@example.com'>mail</a></p>");
            Require(Lines(body)[1] == "site (https://example.com/a?b=1&c=2) example.com run top mail (a@example.com)", "The link addresses changed: " + Lines(body)[1]);
            Console.WriteLine("PASS hidden parts stay out and links show their address");

            // The text a browser shows for less common markup, with the cells of a table as "a,b". All of it is
            // looked at before anything fails, so one run names every difference.
            static string Shown(XElement page) => string.Join(" | ", page.Elements().Skip(1).Where(item => item.Name != W + "sectPr").SelectMany(item => item.Name == W + "tbl"
                ? item.Elements(W + "tr").Select(row => string.Join(",", row.Elements(W + "tc").Select(Text))) : [Text(item)]));
            var different = new List<string>();
            foreach (var (html, shown) in new (string, string)[]
            {
                // What follows a hidden link stays, and its address stays out.
                ("<p>See <a href='https://example.com/x' hidden>x</a> and pay 500</p><p>next</p>", "See and pay 500 | next"),
                ("<a hidden>x</a>rest", "rest"),
                ("<p><a href='https://example.com/y'>y<a hidden href='https://example.com/x'>x</a> after</p>", "y (https://example.com/y) after"),
                // Hidden rows stay out, and a taller cell next to them still ends where it should.
                ("<table><tr><td>a</td></tr><tr hidden><td>no</td></tr><tbody style='display:none'><tr><td>no</td></tr><td>no</td></tbody><tbody><tr><td>b</td></tr></table>", "a | b"),
                ("<table><tr><td rowspan=2>A<td>B<tr hidden><td>no<td>no<td>no<tr><td>C<tr><td>D<td>E</table>", "A,B | ,C | D,E"),
                ("<table><tr><td rowspan=2>A</td><td>B</td></tr><tr></tr><tr><td>C</td><td>D</td></tr></table>", "A,B | C,D"),
                // Character references.
                ("<p>don&#146;t &#x80;5 &#128;6 &check; 1 &leq; 2 &copy 2026 caf&eacute &amp;#146; &amp;copy; &nosuch; &Zcaron;</p>", "don\u2019t \u20AC5 \u20AC6 \u2713 1 \u2264 2 \u00A9 2026 caf\u00E9 &#146; &copy; &nosuch; \u017D"),
                ("<p><a href='https://example.com/?a=1&copy=2&amp;b=&#128;'>x</a></p>", "x (https://example.com/?a=1&copy=2&b=\u20AC)"),
                ("<p>a<svg><svg/><text>no</text></svg>b</p>", "ab"),
                // Lists that count down, also after a number of their own.
                ("<ol reversed><li>x<li>y<ul><li>z</ul></ol>", "2.\tx | 1.\ty | \u25E6\tz"),
                ("<ol reversed start=5><li>x<li>y</ol>", "5.\tx | 4.\ty"),
                ("<ol reversed><li>x<li value=9>y<li>z</ol>", "3.\tx | 9.\ty | 8.\tz"),
                // Parts that only show when asked for, and the chosen part of a form.
                ("<dialog>no</dialog><dialog open>yes</dialog><datalist><option>no</datalist>", "yes"),
                ("<p>Color <select><option>Red</option><option selected>Gr<b>ee</b>n &amp; blue</option></select> it is</p>", "Color Green & blue it is"),
                ("<p><select><optgroup label=Warm><option>Red<option>Orange</select></p>", "Red"),
                ("<select multiple><optgroup label=Warm><option>Red<option selected>Orange</select>after", "Warm | Red | Orange | after"),
                ("<p>a <select><option>Red</p><p>b</p>", "a Red | b"),
                ("<p>Note <textarea>\nline 1\nline 2</textarea> end</p>", "Note line 1 | line 2 end"),
                ("<p>He said <q>stop <q>now</q></q> and left <q hidden>no</q></p>", "He said \u201Cstop \u2018now\u2019\u201D and left"),
            })
            {
                (body, _) = await Page(html);
                if (Shown(body) != shown) different.Add($"{html}\n    shows {Shown(body)}\n    not   {shown}");
            }
            (body, _) = await Page($"<table><tr><td><img src='{Picture}' width=200 height=100>" + string.Concat(Enumerable.Repeat("<td>" + string.Join(' ', Enumerable.Repeat("word", 80)), 5)) + "</table>");
            if (int.Parse(body.Descendants(W + "gridCol").First().Attribute(W + "w")!.Value, System.Globalization.CultureInfo.InvariantCulture) is < 3000 and var narrow) different.Add($"A picture 3000 wide gets a column of {narrow}.");
            Require(different.Count == 0, "The page differs from what a browser shows:\n" + string.Join("\n", different));
            Console.WriteLine("PASS less common markup reads as in a browser");

            (body, note) = await Page($"<p><img src='{Picture}' width=40 height=20 alt=dot> <img src='https://example.com/a.png' alt='Chart'> <img src='file:///C:/Windows/a.png'> <svg><text>no</text></svg><input type=checkbox checked> done</p>");
            using (var archive = ZipFile.OpenRead(kept))
            {
                Require(archive.Entries.Count(entry => entry.FullName.StartsWith("word/media/", StringComparison.Ordinal)) == 1, "The embedded picture was not packed once.");
                foreach (var entry in archive.Entries.Where(entry => entry.FullName.EndsWith(".rels", StringComparison.Ordinal)))
                    using (var reader = new StreamReader(entry.Open()))
                        Require(!reader.ReadToEnd().Contains("External", StringComparison.Ordinal), "The document points outside itself.");
            }
            Require(body.Descendants().Single(item => item.Name.LocalName == "extent").Attribute("cx")!.Value == "381000", "The picture's size changed.");
            Require(Lines(body)[1].Trim() == "[Chart] \u2611 done" && note.Contains("3 pictures", StringComparison.Ordinal), "Pictures left out were not reported: " + Lines(body)[1] + " / " + note);
            Console.WriteLine("PASS only embedded pictures are used");

            foreach (var word in new[] { "\u0645\u0631\u062D\u0628\u0627", "\u05E9\u05DC\u05D5\u05DD", "\u0928\u092E\u0938\u094D\u0924\u0947", "\u0E19\u0E49\u0E33", "\u1781\u17D2\u1798\u17C2\u179A" })
            {
                var (refused, _) = await Call("<p>ok " + word + "</p>");
                Require(refused.IsError && refused.Text.Contains("Microsoft Edge", StringComparison.Ordinal) && !File.Exists(kept), "A script KillerPDF draws wrongly was not refused: " + word);
            }
            (body, _) = await Page("<p>\u65E5\u672C\u8A9E \uD55C\uAD6D\uC5B4 \u041F\u0440\u0438 e\u0301 \U0001F468\u200D\U0001F469 \u2714\uFE0F \U0001F44D\U0001F3FD so\u00ADft \u200Fx</p>");
            Require(Lines(body)[1] == "\u65E5\u672C\u8A9E \uD55C\uAD6D\uC5B4 \u041F\u0440\u0438 \u00E9 \U0001F468\U0001F469 \u2714 \U0001F44D soft x", "Characters changed: " + Lines(body)[1]);
            foreach (var (sentence, font) in new[] { ("\u4F60\u597D\uFF0C\u4E16\u754C\uFF01", "Microsoft YaHei"), ("\u65E5\u672C\u306E\u300C\u6587\u300D\u3002", "Yu Gothic"), ("\uD55C\uAD6D\uC5B4", "Malgun Gothic") })
            {
                (body, _) = await Page("<p>ok <b>" + sentence + " ok</b></p>");
                var fonts = body.Descendants(W + "r").Select(run => (Text(run), run.Descendants(W + "rFonts").SingleOrDefault()?.Attribute(W + "ascii")?.Value)).ToArray();
                Require(fonts.Contains((sentence, font)) && fonts.Contains((" ok", null)), "KillerPDF would lose punctuation, because a run does not name its font: " + string.Join(" | ", fonts));
            }
            foreach (var letter in new[] { "\u65E5", "\u3002", "\u2264" })
            {
                var (lost, _) = await Call("<p>\u65E5\u672C\u3002 1 \u2264 2</p>", mode: "drops " + letter);
                Require(lost.IsError && lost.Text.Contains(letter, StringComparison.Ordinal), "A lost character that changes the text was not refused: " + lost.Text);
            }
            var (symbol, _) = await Call("<p>go \U0001F680</p>", mode: "drops \U0001F680");
            Require(!symbol.IsError && JsonDocument.Parse(symbol.Text).RootElement.GetProperty("note").GetString()!.Contains("\U0001F680", StringComparison.Ordinal), "A lost symbol was not reported: " + symbol.Text);
            Console.WriteLine("PASS scripts and characters KillerPDF can't draw are never lost silently");

            var (failed, _) = await Call("<p>x</p>", mode: "fails");
            Require(failed.IsError && failed.Text.Contains("fixture reason", StringComparison.Ordinal), "KillerPDF's reason was not passed on: " + failed.Text);
            var (old, _) = await Call("<p>x</p>", mode: "old");
            Require(old.IsError && old.Text.Contains("KillerPDF 1.9", StringComparison.Ordinal), "An old KillerPDF was used: " + old.Text);
            var (neither, _) = await Call("<p>x</p>", killerPdf: false);
            Require(neither.IsError && neither.Text.Contains("Microsoft Edge", StringComparison.Ordinal) && neither.Text.Contains("KillerPDF", StringComparison.Ordinal), "The error does not name both apps: " + neither.Text);
            Console.WriteLine("PASS failures say what is missing");

            foreach (var (name, content) in new (string, string)[]
            {
                ("unfinished markup", "<p <b x='1 y=\"2\" <<a href= >< /p></ >&#0;&bogus;&#xD800;\u0001\uD83D<"),
                ("closers only", "</p></td></table></li></ul></div>text</b>"),
                ("stray cells", "<td>a</td><tr><li>b</table><table>c<tr>d<td>e</table>"),
                ("deep nesting", string.Concat(Enumerable.Repeat("<div><b><ul><li>", 20_000)) + "deep"),
                ("deep tables", string.Concat(Enumerable.Repeat("<table><tr><td>", 20_000)) + "deep"),
                ("unclosed comment", "a<!-- b"), ("unclosed script", "a<script>b"), ("one long word", new string('x', 500_000)), ("nothing", "<div></div>"),
            })
            {
                (body, _) = await Page(content);
                Require(Lines(body)[0] == "Fixture title" && (!name.StartsWith("deep", StringComparison.Ordinal) || Text(body).Contains("deep", StringComparison.Ordinal)), "Broken HTML lost its text: " + name);
            }
            (body, _) = await Page("<td>a</td><tr><li>b</table><table>c<tr>d<td>e</table>");
            Require(new[] { "a", "b", "c", "d", "e" }.All(letter => Text(body).Contains(letter, StringComparison.Ordinal)), "Stray cells lost their text: " + Text(body));
            var (huge, _) = await Call("<table>" + string.Concat(Enumerable.Repeat("<tr>" + string.Concat(Enumerable.Repeat("<td rowspan=999>", 90)), 600)) + "</table>");
            Require(huge.IsError && huge.Text.Contains("cells", StringComparison.Ordinal), "A table with far too many cells was not refused: " + huge.Text);
            Console.WriteLine("PASS broken HTML");

            // The five tools that turn something from a Killer app into a PDF.
            var app = Environment.ProcessPath!;
            async Task<(AppCallResult Result, string[] Runs, string Output)> Export(string name, object input, string mode = "works", bool killerPdf = true)
            {
                Environment.SetEnvironmentVariable(ModeVariable, mode);
                File.Delete(kept);
                File.WriteAllText(Path.Combine(root, "runs.txt"), "");
                var output = Path.Combine(root, ++serial + ".pdf");
                var arguments = JsonSerializer.SerializeToNode(input)!.AsObject();
                arguments["output"] = output;
                // Notes are combined by KillerPDF, so without it that tool is not offered at all.
                var tool = IntegrationAdapter.Create(app, app, app, app, killerPdf ? app : null, new IntegrationPdfOptions { WithoutEdge = true, TemporaryRoot = root }).Single(item => item.Tool.Name == name);
                var result = await tool.CallAsync(JsonSerializer.SerializeToElement(arguments), CancellationToken.None);
                Require(File.Exists(output) == !result.IsError, name + ": the PDF and the answer disagree: " + result.Text);
                return (result, File.ReadAllLines(Path.Combine(root, "runs.txt")), output);
            }
            async Task<(XElement Body, JsonElement Answer, string[] Runs)> Exported(string name, object input)
            {
                var (result, runs, output) = await Export(name, input);
                Require(!result.IsError, name + " failed without Edge: " + result.Text);
                var answer = JsonDocument.Parse(result.Text).RootElement;
                Require(answer.GetProperty("output").GetString() == output && answer.GetProperty("createdWith").GetString() == "KillerPDF" && answer.GetProperty("note").GetString()!.Contains("Microsoft Edge", StringComparison.Ordinal), name + " does not say who made the PDF: " + result.Text);
                return (Document(kept).Root!.Element(W + "body")!, answer, runs);
            }

            (body, var said, _) = await Exported("killernotes_export_pdf", new { id = 1 });
            // The empty lines are the space between the rule and the table, and the picture.
            Require(Lines(body).SequenceEqual(["First line", "H2O red", "z.\tz", "aa.\tafter z", "A.\tbig", "iv.\tfour", "v.\tfive", "MCMXCIX.\tyear", "0.\tzero", "", "", "site (https://example.com/)"]), "The note changed: " + string.Join(" | ", Lines(body)));
            Require(body.Elements(W + "p").First().Descendants(W + "spacing").Single().Attribute(W + "after")!.Value == "30", "The note's lines are not as close together as KillerNotes exports them.");
            Require(body.Descendants().Any(item => item.Name.LocalName == "extent") && body.Elements(W + "tbl").Last().Descendants(W + "vMerge").Any(), "The note lost its picture or its merged cell.");
            Require(said.GetProperty("note").GetString()!.Contains("colors", StringComparison.Ordinal), "The answer does not say that the note's colors are missing: " + said);
            (body, said, var runs) = await Exported("killernotes_export_notes_pdf", new { ids = new[] { 1, 2 } });
            Require(said.GetProperty("notes").GetInt32() == 2 && Lines(body)[0] == "Second", "The notes were not all exported: " + said);
            Require(said.GetProperty("note").GetString()!.Contains("Note 2: 1 picture", StringComparison.Ordinal) && !said.GetProperty("note").GetString()!.Contains("Note 1:", StringComparison.Ordinal), "The answer does not say which note lost its picture: " + said);
            Require(runs.Count(run => run == "--help") == 1 && runs.Count(run => run == "--convert-office") == 2 && runs.Contains("--merge"), "KillerPDF ran more often than needed: " + string.Join(" ", runs));
            var (unreadable, _, _) = await Export("killernotes_export_notes_pdf", new { ids = new[] { 1, 3 } });
            Require(unreadable.IsError && unreadable.Text.StartsWith("Note 3: ", StringComparison.Ordinal) && unreadable.Text.Contains("Microsoft Edge", StringComparison.Ordinal), "The answer does not say which note was refused: " + unreadable.Text);
            Console.WriteLine("PASS notes become a PDF without Edge");

            (body, said, _) = await Exported("killerscan_export_report_pdf", new { target = "192.168.8.10" });
            Require(said.GetProperty("devices").GetInt32() == 1 && !said.GetProperty("timedOut").GetBoolean() && Lines(body)[0] == "KillerScan Network Report" && Text(body.Elements(W + "tbl").Single()).Contains("192.168.8.10printer", StringComparison.Ordinal), "The scan report changed: " + said + Text(body));
            (body, _, _) = await Exported("killendar_export_agenda_pdf", new { date = "2026-12-24" });
            Require(Lines(body)[0] == "Killendar Agenda: 2026-12-24" && Text(body.Elements(W + "tbl").Single()).Contains("Office <2>", StringComparison.Ordinal), "The agenda changed: " + Text(body));
            (body, said, _) = await Exported("killershell_export_directory_pdf", new { path = root });
            Require(Lines(body)[0] == "Directory: " + root && Text(body.Elements(W + "tbl").Single()).Contains("a & b.txt12", StringComparison.Ordinal), "The folder listing changed: " + Text(body));
            Require(!said.GetProperty("note").GetString()!.Contains("styles", StringComparison.Ordinal), "A report has no styles of its own to mention: " + said);
            var (arabic, _, _) = await Export("killershell_export_directory_pdf", new { path = root }, "arabic name");
            Require(arabic.IsError && arabic.Text.Contains("Arabic", StringComparison.Ordinal), "A file name KillerPDF draws wrongly was not refused: " + arabic.Text);
            Console.WriteLine("PASS scan reports, agendas and folder listings become a PDF without Edge");

            // Column widths are twentieths of a point, and the page has 10198 of them. In 8.5 point Arial, the numbers
            // below are the longest pieces KillerPDF does not break, with 150 for the cell's own space.
            int[] Widths(XElement page) => page.Descendants(W + "gridCol").Select(item => int.Parse(item.Attribute(W + "w")!.Value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            (body, _, _) = await Exported("killendar_export_agenda_pdf", new { date = "2026-12-24" });
            var widths = Widths(body);
            var needed = new (string Piece, int Width)[] { ("0305e82c3300", 1275), ("everyone", 850), ("28T09:00:00.0000000", 1814), ("28T10:30:00.0000000", 1814), ("allDay", 651), ("Springfield", 954), ("Work;Important", 1312), ("recurring", 897) };
            Require(widths.Sum() <= 10198 && widths.Zip(needed).All(pair => pair.First >= pair.Second.Width), "A word in the agenda is broken: " + string.Join(", ", widths.Zip(needed).Select(pair => $"{pair.Second.Piece} {pair.First} of {pair.Second.Width}")));
            var (crowded, _, _) = await Export("killershell_export_directory_pdf", new { path = root }, "long names");
            widths = Widths(Document(kept).Root!);
            Require(!crowded.IsError && widths.Sum() <= 10198 && widths[2] >= 1039 && widths[3] >= 935, "Long names push the short columns together: " + string.Join(", ", widths));

            // Microsoft Edge breaks a long name nowhere by itself, so the columns after it ran off the page.
            Environment.SetEnvironmentVariable(ModeVariable, "long names");
            var listing = IntegrationAdapter.Create(app, app, app, app, app, new IntegrationPdfOptions { EdgePath = app, TemporaryRoot = root }).Single(item => item.Tool.Name == "killershell_export_directory_pdf");
            var printed = await listing.CallAsync(JsonSerializer.SerializeToElement(new { path = root, output = Path.Combine(root, "listing.pdf") }), CancellationToken.None);
            Require(!printed.IsError, "The listing was not printed: " + printed.Text);
            var page = File.ReadAllText(kept);
            var cells = page[page.IndexOf("<tbody>", StringComparison.Ordinal)..].Split("<td>").Skip(1).Select(cell => cell[..cell.IndexOf("</td>", StringComparison.Ordinal)]).ToArray();
            Require(cells.All(cell => cell.Split("<wbr>").All(piece => piece.Length < 35)) && cells[1].StartsWith("C:\\<wbr>Users\\<wbr>some_<wbr>one\\<wbr>aaa", StringComparison.Ordinal), "A long name can't be broken: " + string.Join(" | ", cells));
            Require(page.IndexOf("overflow-wrap:break-word", StringComparison.Ordinal) is > 0 and var wrap && wrap < page.IndexOf("<title>", StringComparison.Ordinal), "A long address in running text would run off the page.");
            Require(cells[1].Replace("<wbr>", "", StringComparison.Ordinal) == "C:\\Users\\some_one\\" + new string('a', 120) + ".bin", "The path itself changed: " + cells[1]);
            Environment.SetEnvironmentVariable(ModeVariable, "long Russian name");
            printed = await listing.CallAsync(JsonSerializer.SerializeToElement(new { path = root, output = Path.Combine(root, "russian.pdf") }), CancellationToken.None);
            Require(!printed.IsError, "The listing was not printed: " + printed.Text);
            page = File.ReadAllText(kept);
            var russian = page[(page.IndexOf("<td>", StringComparison.Ordinal) + 4)..page.IndexOf("</td>", StringComparison.Ordinal)];
            Require(russian.Split("<wbr>").All(piece => piece.Length < 35) && russian.Replace("<wbr>", "", StringComparison.Ordinal) == new string('\u0436', 90), "A long name in other letters can't be broken: " + russian);
            Console.WriteLine("PASS wide tables stay on the page and keep short words whole");

            // Nobody waits for a scan that cannot become a PDF.
            foreach (var (name, input) in new (string, object)[] { ("killernotes_export_pdf", new { id = 1 }), ("killernotes_export_notes_pdf", new { ids = new[] { 1 } }), ("killerscan_export_report_pdf", new { target = "192.168.8.10" }), ("killendar_export_agenda_pdf", new { date = "2026-12-24" }), ("killershell_export_directory_pdf", new { path = root }) })
            {
                var (outdated, first, _) = await Export(name, input, "old");
                Require(outdated.IsError && outdated.Text.Contains("KillerPDF 1.9", StringComparison.Ordinal) && first.SequenceEqual(["--help"]), $"{name} did not stop at an old KillerPDF: {outdated.Text} after {string.Join(" ", first)}");
                if (name == "killernotes_export_notes_pdf") continue;
                (outdated, first, _) = await Export(name, input, killerPdf: false);
                Require(outdated.IsError && outdated.Text.Contains("neither is installed", StringComparison.Ordinal) && first.Length == 0, $"{name} started without anything to make the PDF: {outdated.Text} after {string.Join(" ", first)}");
            }
            Console.WriteLine("PASS a missing PDF maker is reported before any work starts");

            var edge = IntegrationAdapter.Create(null, null, null, null, Environment.ProcessPath, new IntegrationPdfOptions { EdgePath = Environment.ProcessPath!, TemporaryRoot = root }).Single(item => item.Tool.Name == "killer_create_pdf");
            Environment.SetEnvironmentVariable(ModeVariable, null);
            var viaEdge = await edge.CallAsync(JsonSerializer.SerializeToElement(new { content = "pdf-fixture-fast", output = Path.Combine(root, "edge.pdf") }), CancellationToken.None);
            Require(!viaEdge.IsError && !viaEdge.Text.Contains("KillerPDF", StringComparison.Ordinal), "An installed Edge was not used: " + viaEdge.Text);
            Console.WriteLine("PASS an installed Edge still makes the PDF");
        }
        finally
        {
            Environment.SetEnvironmentVariable(ModeVariable, null);
            Environment.SetEnvironmentVariable(KeptVariable, null);
            Directory.Delete(root, true);
        }
    }

    /// <summary>Makes a PDF with the KillerPDF installed on this PC while Edge counts as not installed.</summary>
    public static async Task RunRealAsync(string contentFile, string format, string output)
    {
        var pdf = AppDiscovery.Discover("KillerPDF") ?? throw new InvalidOperationException("KillerPDF is not installed.");
        var tool = IntegrationAdapter.Create(null, null, null, null, pdf, new IntegrationPdfOptions { WithoutEdge = true }).Single(item => item.Tool.Name == "killer_create_pdf");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = await tool.CallAsync(JsonSerializer.SerializeToElement(new { content = File.ReadAllText(contentFile), format, title = "Killer Tools Report", output }), CancellationToken.None);
        Console.WriteLine($"{(result.IsError ? "REFUSED" : "CREATED")} in {clock.Elapsed.TotalSeconds:0.0} s with {pdf}: {result.Text}");
    }
}
