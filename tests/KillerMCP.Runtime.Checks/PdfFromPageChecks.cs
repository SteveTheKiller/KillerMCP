using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using KillerMCP;
using KillerMCP.Services.Mcp;

/// <summary>What killer_create_pdf does with a page: its heading, styles, properties, blocked parts and local files.</summary>
internal static class PdfFromPageChecks
{
    private const string FixtureVariable = "KILLERMCP_PDF_PAGE_FIXTURE";

    /// <summary>Stands in for Microsoft Edge: keeps the page it was given and writes a two-page PDF the way Edge does.</summary>
    private const string KillerPdfVariable = "KILLERMCP_PAGE_FIXTURE_KILLERPDF";

    public static bool Serve(string[] args)
    {
        if (Environment.GetEnvironmentVariable(FixtureVariable) is not { Length: > 0 } kept) return false;
        // The same program stands in for KillerPDF.
        var installed = Environment.GetEnvironmentVariable(KillerPdfVariable) ?? "";
        if (args is ["--version"]) { Console.Write(installed.Split(' ')[0]); return true; }
        if (args is ["--set-metadata", var from, var to, "--creator", var creator])
        {
            if (installed.EndsWith("hangs", StringComparison.Ordinal)) Thread.Sleep(Timeout.Infinite);
            if (installed.EndsWith("fails", StringComparison.Ordinal)) { File.WriteAllText(to, "half"); Environment.ExitCode = 2; return true; }
            if (!installed.EndsWith("nothing", StringComparison.Ordinal)) File.WriteAllText(to, $"{File.ReadAllText(from, Encoding.Latin1)}stamped by KillerPDF {installed}, creator {creator}", Encoding.Latin1);
            return true;
        }
        // Without Edge, KillerPDF makes the PDF itself. It writes its own name as UTF-16.
        if (args is ["--help"]) { Console.Write("  killerpdf export <in.pdf> <out.txt>\n  killerpdf convert-office <in.docx> <out.pdf>\n"); return true; }
        if (args is ["--convert-office", _, var converted])
        {
            File.WriteAllBytes(converted, TwoPagePdf($"<</Producer <FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes("KillerPDF " + installed))}>>>"));
            return true;
        }
        // It also stands in for KillerNotes, which exports a note as a page, and for the KillerPDF that combines the notes.
        if (args is ["export", "--id", _, "--output", var note]) { File.WriteAllText(note, "<title>Note</title><p>x</p>"); return true; }
        if (args is ["--merge", var combined, var firstPart, ..]) { File.Copy(firstPart, combined); return true; }
        var output = args.FirstOrDefault(value => value.StartsWith("--print-to-pdf=", StringComparison.Ordinal));
        if (output is null) return false;
        File.Copy(new Uri(args[^1]).LocalPath, kept, true);
        File.WriteAllBytes(output[15..], TwoPagePdf("<</Title (report.html)\n/Creator (Mozilla/5.0 \\(Windows NT 10.0\\) HeadlessChrome)\n/Producer (Skia/PDF m159)\n/CreationDate (D:20260102030405+00'00')>>"));
        return true;
    }

    private static byte[] TwoPagePdf(string properties)
    {
        string[] objects =
        [
            properties,
            "<</Type /Catalog\n/Pages 3 0 R>>",
            "<</Type /Pages\n/Count 2\n/Kids [4 0 R 5 0 R]>>",
            "<</Type /Page\n/Parent 3 0 R\n/MediaBox [0 0 612 792]>>",
            "<</Type /Page\n/Parent 3 0 R\n/MediaBox [0 0 612 792]>>",
        ];
        var text = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var index = 0; index < objects.Length; index++) { offsets.Add(text.Length); text.Append(index + 1).Append(" 0 obj\n").Append(objects[index]).Append("\nendobj\n"); }
        var xref = text.Length;
        text.Append("xref\n0 6\n0000000000 65535 f \n");
        foreach (var offset in offsets) text.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<</Size 6\n/Root 2 0 R\n/Info 1 0 R>>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    public static async Task RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "killermcp-page-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var kept = Path.Combine(root, "kept.html");
        Environment.SetEnvironmentVariable(FixtureVariable, kept);
        var serial = 0;
        void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        var tool = IntegrationAdapter.Create(null, null, null, null, null, new IntegrationPdfOptions { EdgePath = Environment.ProcessPath!, TemporaryRoot = root }).Single();

        async Task<(string Page, string Pdf, JsonElement Answer)> Make(Dictionary<string, object> input)
        {
            var output = Path.Combine(root, ++serial + ".pdf");
            input["output"] = output;
            var result = await tool.CallAsync(JsonSerializer.SerializeToElement(input), CancellationToken.None);
            Require(!result.IsError, "The page was refused: " + result.Text);
            return (File.ReadAllText(kept), Encoding.Latin1.GetString(File.ReadAllBytes(output)), JsonDocument.Parse(result.Text).RootElement.Clone());
        }
        async Task<string> Refused(object input)
        {
            var result = await tool.CallAsync(JsonSerializer.SerializeToElement(input), CancellationToken.None);
            Require(result.IsError, "This must be refused: " + JsonSerializer.Serialize(input));
            return result.Text;
        }
        static int Count(string text, string part) => Regex.Matches(text, Regex.Escape(part)).Count;
        static string[] Warnings(JsonElement answer) => answer.TryGetProperty("warnings", out var list) ? [.. list.EnumerateArray().Select(item => item.GetString()!)] : [];
        const string Defaults = "border-collapse";

        try
        {
            // The heading.
            var (page, pdf, answer) = await Make(new() { ["content"] = "<h1>Own</h1><p>x</p>", ["title"] = "Given" });
            Require(Count(page, "<h1>") == 1 && pdf.Contains("/Title (Given)", StringComparison.Ordinal), "A page with its own h1 got a second heading, or lost the title: " + page);
            (page, pdf, _) = await Make(new() { ["content"] = "<p>x</p>", ["title"] = "Given" });
            Require(page.Contains("<h1>Given</h1>", StringComparison.Ordinal), "A page without a heading must print the title.");
            (page, pdf, _) = await Make(new() { ["content"] = "<p>x</p>", ["title"] = "Given", ["heading"] = false });
            Require(!page.Contains("<h1>", StringComparison.Ordinal) && pdf.Contains("/Title (Given)", StringComparison.Ordinal), "heading: false must keep the title out of the page only.");
            Console.WriteLine("PASS the title is printed only when the page has no heading");

            // The title.
            (page, pdf, _) = await Make(new() { ["content"] = "<!-- <title>No</title> --><title>From &amp; title</title><h1>Head</h1>" });
            Require(pdf.Contains("/Title (From & title)", StringComparison.Ordinal), "The page's own title was not used.");
            (page, pdf, _) = await Make(new() { ["content"] = "<script>'<h1>No</h1>'</script><h1 class=a>Fr\u00FCh <em>st</em></h1>" });
            Require(pdf.Contains("/Title <FEFF0046007200FC0068002000730074>", StringComparison.Ordinal), "The first heading was not used as the title.");
            foreach (var format in new[] { "html", "text" })
            {
                (page, pdf, _) = await Make(new() { ["content"] = "x", ["format"] = format });
                Require(!pdf.Contains("/Title", StringComparison.Ordinal) && !page.Contains("<h1>", StringComparison.Ordinal) && !page.Contains("Killer Tools Report", StringComparison.Ordinal), "A page without a title got one.");
            }
            Console.WriteLine("PASS the title comes from the page, or there is none");

            // The styles.
            (page, _, _) = await Make(new() { ["content"] = "<table><tr><td>x</table>" });
            Require(page.Contains(Defaults, StringComparison.Ordinal), "A page without styles must get the usual ones.");
            foreach (var own in new[] { "<style>td{border:0}</style><table><tr><td>x</table>", "<table><tr><td style='border:0'>x</table>" })
            {
                (page, _, _) = await Make(new() { ["content"] = own });
                Require(!page.Contains(Defaults, StringComparison.Ordinal) && page.Contains(own, StringComparison.Ordinal), "A page with its own styles must be left as it is: " + page);
                (page, _, _) = await Make(new() { ["content"] = own, ["styles"] = "default" });
                Require(page.Contains(Defaults, StringComparison.Ordinal), "styles: default must add the usual styles.");
            }
            (page, _, _) = await Make(new() { ["content"] = "<p>x</p>", ["styles"] = "none" });
            Require(!page.Contains(Defaults, StringComparison.Ordinal), "styles: none must add nothing.");
            Console.WriteLine("PASS a page's own styles are not overridden");

            // Properties and pages.
            (_, pdf, answer) = await Make(new() { ["content"] = "<p>x</p>", ["title"] = "A (b) \\", ["author"] = "Ann", ["subject"] = "S\u00FC\u00DF", ["keywords"] = "one, two" });
            Require(pdf.Contains("/Title (A \\(b\\) \\\\)", StringComparison.Ordinal) && pdf.Contains("/Author (Ann)", StringComparison.Ordinal) && pdf.Contains("/Subject <FEFF005300FC00DF>", StringComparison.Ordinal) && pdf.Contains("/Keywords (one, two)", StringComparison.Ordinal), "A property is missing: " + pdf);
            var maker = "KillerMCP " + typeof(ToolRegistry).Assembly.GetName().Version!.ToString(3);
            Require(pdf.Contains($"/Creator ({maker})", StringComparison.Ordinal) && pdf.Contains($"/Producer ({maker})", StringComparison.Ordinal) &&!pdf.Contains("Skia", StringComparison.Ordinal) && !pdf.Contains("Mozilla", StringComparison.Ordinal) && pdf.Contains("(D:20260102030405+00'00')", StringComparison.Ordinal), "The browser's own properties are still there: " + pdf);
            var start = int.Parse(Regex.Match(pdf, @"startxref\n(\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
            Require(string.CompareOrdinal(pdf, start, "xref", 0, 4) == 0, "The table of the PDF is not where it says.");
            var entries = Regex.Matches(pdf[start..], @"(\d{10}) 00000 n").Select(entry => int.Parse(entry.Groups[1].Value, CultureInfo.InvariantCulture)).ToArray();
            Require(entries.Length == 5 && entries.Select((offset, index) => string.CompareOrdinal(pdf, offset, $"{index + 1} 0 obj", 0, 7) == 0).All(found => found), "An object of the PDF is not where the table says.");
            Require(answer.GetProperty("pages").GetInt32() == 2 && !answer.TryGetProperty("warnings", out _), "The answer must have the page count and nothing to warn about: " + answer.GetRawText());
            Require(answer.TryGetProperty("bytes", out var size) && size.GetInt64() == pdf.Length, "The answer must have the size of the PDF: " + answer.GetRawText());
            Console.WriteLine("PASS properties, page count and size");

            // One note, and several combined into one PDF. Every note is two pages here.
            var noteTools = IntegrationAdapter.Create(Environment.ProcessPath!, null, null, null, Environment.ProcessPath!, new IntegrationPdfOptions { EdgePath = Environment.ProcessPath!, TemporaryRoot = root }).ToDictionary(item => item.Tool.Name);
            foreach (var (name, argument, value, pages) in new (string, string, object, int)[] { ("killernotes_export_pdf", "id", 1, 2), ("killernotes_export_notes_pdf", "ids", new[] { 1 }, 2), ("killernotes_export_notes_pdf", "ids", new[] { 1, 2, 3 }, 6) })
            {
                var made = Path.Combine(root, ++serial + ".pdf");
                var result = await noteTools[name].CallAsync(JsonSerializer.SerializeToElement(new Dictionary<string, object> { [argument] = value, ["output"] = made }), CancellationToken.None);
                Require(!result.IsError, name + ": " + result.Text);
                var said = JsonDocument.Parse(result.Text).RootElement;
                Require(said.TryGetProperty("pages", out var counted) && counted.GetInt32() == pages, $"{name} must say that its PDF has {pages} pages: {result.Text}");
                Require(said.TryGetProperty("bytes", out size) && size.GetInt64() == new FileInfo(made).Length, name + " must say how large its PDF is: " + result.Text);
            }
            Console.WriteLine("PASS a PDF of notes comes with its page count and size");

            // With KillerPDF installed the finished file goes through it, and it names itself and its version.
            var withKillerPdf = IntegrationAdapter.Create(null, null, null, null, Environment.ProcessPath!, new IntegrationPdfOptions { EdgePath = Environment.ProcessPath!, TemporaryRoot = root }).Single(item => item.Tool.Name == "killer_create_pdf");
            foreach (var (installed, stamped) in new[] { ("2.1.0", true), ("2.0.2", false), ("2.1.0 fails", false), ("2.1.0 nothing", false), ("", false) })
            {
                Environment.SetEnvironmentVariable(KillerPdfVariable, installed);
                var made = Path.Combine(root, ++serial + ".pdf");
                var result = await withKillerPdf.CallAsync(JsonSerializer.SerializeToElement(new { content = "<p>x</p>", title = "Given", output = made }), CancellationToken.None);
                Environment.SetEnvironmentVariable(KillerPdfVariable, null);
                Require(!result.IsError && JsonDocument.Parse(result.Text).RootElement.GetProperty("pages").GetInt32() == 2 && !result.Text.Contains("warnings", StringComparison.Ordinal), $"KillerPDF '{installed}': {result.Text}");
                pdf = Encoding.Latin1.GetString(File.ReadAllBytes(made));
                Require(pdf.Contains("/Title (Given)", StringComparison.Ordinal) && pdf.Contains($"/Producer ({maker})", StringComparison.Ordinal) && pdf.Contains($"stamped by KillerPDF 2.1.0, creator {maker}", StringComparison.Ordinal) == stamped, $"KillerPDF '{installed}' made: {pdf}");
            }
            // A KillerPDF that doesn't answer in time costs its name in the file, never the finished PDF.
            var impatient = IntegrationAdapter.Create(null, null, null, null, Environment.ProcessPath!, new IntegrationPdfOptions { EdgePath = Environment.ProcessPath!, TemporaryRoot = root, Timeout = TimeSpan.FromSeconds(6) }).Single(item => item.Tool.Name == "killer_create_pdf");
            Environment.SetEnvironmentVariable(KillerPdfVariable, "2.1.0 hangs");
            var late = Path.Combine(root, ++serial + ".pdf");
            var lateResult = await impatient.CallAsync(JsonSerializer.SerializeToElement(new { content = "<p>x</p>", title = "Given", output = late }), CancellationToken.None);
            Require(!lateResult.IsError && Encoding.Latin1.GetString(File.ReadAllBytes(late)).Contains($"/Producer ({maker})", StringComparison.Ordinal), "A KillerPDF that hangs: " + lateResult.Text);
            var dropped = Path.Combine(root, ++serial + ".pdf");
            using (var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
            {
                try { await impatient.CallAsync(JsonSerializer.SerializeToElement(new { content = "<p>x</p>", output = dropped }), cancel.Token); }
                catch (OperationCanceledException) { }
            }
            Require(!File.Exists(dropped), "A cancelled call left a PDF.");
            // Combining notes writes a new file, so only a single note is stamped.
            Environment.SetEnvironmentVariable(KillerPdfVariable, "2.1.0");
            foreach (var (ids, stamped) in new[] { (new[] { 1 }, true), (new[] { 1, 2, 3 }, false) })
            {
                var made = Path.Combine(root, ++serial + ".pdf");
                var result = await noteTools["killernotes_export_notes_pdf"].CallAsync(JsonSerializer.SerializeToElement(new { ids, output = made }), CancellationToken.None);
                Require(!result.IsError && Encoding.Latin1.GetString(File.ReadAllBytes(made)).Contains("stamped by KillerPDF", StringComparison.Ordinal) == stamped, $"{ids.Length} notes, stamped one by one: {result.Text}");
            }
            Environment.SetEnvironmentVariable(KillerPdfVariable, null);
            var withoutEdge = IntegrationAdapter.Create(null, null, null, null, Environment.ProcessPath!, new IntegrationPdfOptions { WithoutEdge = true, TemporaryRoot = root }).Single(item => item.Tool.Name == "killer_create_pdf");
            Environment.SetEnvironmentVariable(KillerPdfVariable, "2.1.0");
            var converted = Path.Combine(root, ++serial + ".pdf");
            var conversion = await withoutEdge.CallAsync(JsonSerializer.SerializeToElement(new { content = "<p>x</p>", title = "Given", output = converted }), CancellationToken.None);
            Environment.SetEnvironmentVariable(KillerPdfVariable, null);
            Require(!conversion.IsError, "Without Edge: " + conversion.Text);
            pdf = Encoding.Latin1.GetString(File.ReadAllBytes(converted));
            Require(pdf.Contains("/Title (Given)", StringComparison.Ordinal) && pdf.Contains("/Producer <FEFF004B0069006C006C0065007200500044004600200032002E0031002E0030>", StringComparison.Ordinal), "A PDF that KillerPDF made itself must keep its name and version: " + pdf);
            Console.WriteLine("PASS an installed KillerPDF stamps the finished PDF");

            // Parts that stay out.
            (page, _, answer) = await Make(new() { ["content"] = "<!-- <img src='https://no.example/a.png'> --><link rel='preconnect' href='https://no.example'><link rel=stylesheet href='https://fonts.example/css?family=A'>"
                + "<style>/* url(https://no.example/b) */@import 'https://css.example/a.css';p{background:url( \"https://img.example/b.png\" ) url(#own) url(data:image/png;base64,AA==)}</style>"
                + "<img src='https://img.example/a.png' srcset='https://img.example/c.png 2x'><img src='data:image/png;base64,AA=='><img src='local.png'><script src='https://js.example/a.js'></script><iframe src='https://frame.example/'></iframe><a href='https://no.example/'>x</a><svg><use href='icons.svg#phone'/><use xlink:href='old.svg#fax'/><use href='#own'/></svg>" });
            var warnings = string.Join("\n", Warnings(answer));
            foreach (var expected in new[] { "https://fonts.example/css?family=A", "https://css.example/a.css", "https://img.example/b.png", "https://img.example/a.png", "https://img.example/c.png", "local.png", "https://js.example/a.js", "https://frame.example/", "icons.svg#phone", "old.svg#fax" })
                Require(warnings.Contains(expected, StringComparison.Ordinal), $"The answer does not name {expected}: {warnings}");
            Require(!warnings.Contains("no.example", StringComparison.Ordinal) && !warnings.Contains("data:", StringComparison.Ordinal) && !warnings.Contains("#own", StringComparison.Ordinal), "The answer names something that was not blocked: " + warnings);
            (_, _, answer) = await Make(new() { ["content"] = string.Concat(Enumerable.Range(0, 500).Select(number => $"<img src='https://many.example/{number}.png'>")) });
            Require(Warnings(answer).Single() is { Length: < 1500 } many && many.Contains("490 more", StringComparison.Ordinal), "A long list must be cut and say so: " + string.Join("\n", Warnings(answer)));
            Console.WriteLine("PASS blocked parts are named");

            // An agent can be handed any page, so a long and broken one must not keep the host busy.
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var part in new[] { "'\\", "\"\\", "url('\\", "@import '\\", "url(", "/*", "@import ", "url(a" })
                foreach (var around in new[] { "<style>{0}</style>", "<p style=\"{0}\">x</p>", "{0}" })
                    _ = HtmlPage.Read(string.Format(CultureInfo.InvariantCulture, around, string.Concat(Enumerable.Repeat(part, 900_000 / part.Length))));
            foreach (var part in new[] { "<h1", "<h1>", "<title>", "<template>", "<img srcset='a", "<!--", "<style>", "<", "</head>" })
                _ = HtmlPage.Read(string.Concat(Enumerable.Repeat(part, 900_000 / part.Length)));
            Require(clock.Elapsed < TimeSpan.FromSeconds(60), "Broken pages took " + clock.Elapsed);
            Console.WriteLine("PASS long broken pages");
            (page, _, answer) = await Make(new() { ["content"] = "<style>p{content:'open\n}b{background:url(https://after.example/a.png)}</style>" });
            Require(Warnings(answer).Single().Contains("https://after.example/a.png", StringComparison.Ordinal), "An open quote hid an address on a later line.");

            // A local page and its folder.
            var folder = Path.Combine(root, "site");
            Directory.CreateDirectory(Path.Combine(folder, "css"));
            byte[] picture = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];
            File.WriteAllBytes(Path.Combine(folder, "my pic.png"), picture);
            File.WriteAllBytes(Path.Combine(folder, "css", "f.woff2"), [1, 2, 3, 4]);
            File.WriteAllText(Path.Combine(folder, "css", "a.css"), "@import url(b.css) print;@font-face{font-family:F;src:url('f.woff2?v=1')}");
            File.WriteAllText(Path.Combine(folder, "css", "b.css"), "b{background:url(../my%20pic.png)}</style><b>out</b>");
            File.WriteAllText(Path.Combine(folder, "secret.txt"), "secret-text");
            File.WriteAllBytes(Path.Combine(root, "outside.png"), picture);
            var html = Path.Combine(folder, "page.html");
            File.WriteAllText(html, "<meta charset=windows-1252><link rel=stylesheet href=css/a.css><h1>Caf\u00E9</h1><img alt='a \"b\"' src='my%20pic.png'><img src='../outside.png'><img src='secret.txt'><img src='missing.png'>"
                + $"<img src='{new Uri(Path.Combine(folder, "my pic.png")).AbsoluteUri}'><img src='//server.example/share/a.png'><img src='\\\\server.example\\share\\b.png'>", Encoding.Latin1);
            (page, pdf, answer) = await Make(new() { ["path"] = html });
            var data = "data:image/png;base64," + Convert.ToBase64String(picture);
            Require(Count(page, data) == 2 && page.Contains("data:font/woff2;base64,AQIDBA==", StringComparison.Ordinal) && page.Contains("@media print", StringComparison.Ordinal), "The page's own files were not used: " + page);
            Require(page.Contains("alt=\"a &quot;b&quot;\"", StringComparison.Ordinal) && page.Contains("Caf\u00E9", StringComparison.Ordinal), "The page's text or attributes changed: " + page);
            Require(!page.Contains("<x-", StringComparison.Ordinal), "A disabled tag wraps the page: " + page);
            Require(!page.Contains("</style><b>out", StringComparison.Ordinal),"A style sheet must not be able to end its own element.");
            Require(!page.Contains("secret-text", StringComparison.Ordinal) && !page.Contains(Convert.ToBase64String("secret-text"u8), StringComparison.Ordinal), "A file that is not a picture was read.");
            warnings = string.Join("\n", Warnings(answer));
            foreach (var expected in new[] { "../outside.png", "secret.txt", "missing.png", "file:///", "//server.example/share/a.png", "\\\\server.example\\share\\b.png" })
                Require(warnings.Contains(expected, StringComparison.Ordinal), $"The answer does not name {expected}: {warnings}");
            Require(!page.Contains(Defaults, StringComparison.Ordinal), "A page with a style sheet has its own styles.");
            // An @import can name a layer and a condition before its media.
            File.WriteAllText(Path.Combine(folder, "css", "c.css"), "i{color:red}");
            foreach (var (conditions, expected) in new[]
            {
                ("", "i{color:red}"), ("print", "@media print{i{color:red}}"), ("layer", "@layer {i{color:red}}"), ("LAYER( theme.dark )", "@layer theme.dark{i{color:red}}"),
                ("supports(display:grid)", "@supports (display:grid){i{color:red}}"), ("supports(not (display:grid)) print", "@media print{@supports (not (display:grid)){i{color:red}}}"),
                ("layer(theme) supports(selector(a > b)) screen and (min-width:1px)", "@media screen and (min-width:1px){@supports (selector(a > b)){@layer theme{i{color:red}}}}"),
                ("layered", "@media layered{i{color:red}}"), ("supports(display:grid", "@media supports(display:grid{i{color:red}}"),
            })
            {
                File.WriteAllText(html, $"<style>@import url(css/c.css) {conditions};</style><p>x</p>");
                (page, _, answer) = await Make(new() { ["path"] = html });
                Require(page.Contains($"<style>{expected}</style>", StringComparison.Ordinal) && Warnings(answer).Length == 0, $"@import with '{conditions}': {page}");
            }
            Console.WriteLine("PASS a local page uses pictures, fonts and style sheets from its own folder only");

            var target = Path.Combine(root, "never.pdf");
            foreach (var (input, expected) in new (object, string[])[]
            {
                (new { output = "relative.pdf" }, ["content or path", "absolute"]),
                (new { content = "x", path = html, output = target }, ["not both"]),
                (new { path = Path.Combine(folder, "secret.txt"), output = target }, [".html"]),
                (new { path = Path.Combine(folder, "gone.html"), output = target }, ["does not exist"]),
                (new { path = html, format = "text", output = target }, ["format"]),
                (new { content = "x", output = Path.Combine(root, "nofolder", "a.pdf") }, ["folder"]),
                (new { content = "x", output = Path.Combine(root, "1.pdf") }, ["already exists"]),
            })
            {
                var refusal = await Refused(input);
                foreach (var part in expected) Require(refusal.Contains(part, StringComparison.Ordinal), $"The refusal does not say {part}: {refusal}");
            }
            // The rules for local paths apply to the page before the tool sees it.
            ToolRegistry.SetAdapters([tool]);
            try
            {
                var blocked = JsonSerializer.Serialize(ToolRegistry.Call(JsonSerializer.SerializeToElement(new { name = "killer_create_pdf", arguments = new { path = @"\\server.example\share\a.html", output = target } }), JsonSerializerOptions.Default));
                Require(blocked.Contains("\"isError\":true", StringComparison.Ordinal) && !File.Exists(target), "A page on an unlisted server was opened: " + blocked);
            }
            finally { ToolRegistry.SetAdapters([]); }
            Console.WriteLine("PASS refusals name what is wrong");
        }
        finally
        {
            Environment.SetEnvironmentVariable(FixtureVariable, null);
            Directory.Delete(root, true);
        }
    }
}
