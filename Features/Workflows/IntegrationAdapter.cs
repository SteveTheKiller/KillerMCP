using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using static KillerMCP.AdapterHelpers;

namespace KillerMCP;

/// <summary>Replaceable browser and file system boundaries for PDF creation checks.</summary>
public sealed class IntegrationPdfOptions
{
    public string? EdgePath { get; init; }
    /// <summary>Works as on a PC without Microsoft Edge, even when it is installed.</summary>
    public bool WithoutEdge { get; init; }
    public string? TemporaryRoot { get; init; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(90);
    public Func<Stream, Stream, CancellationToken, Task>? CopyPdf { get; init; }
}

public static partial class IntegrationAdapter
{
    /// <summary>Removes abandoned PDF workflow folders from the temporary directory.</summary>
    public static async Task SweepStaleTemporaryFoldersAsync(string? temporaryRoot = null)
    {
        try
        {
            var root = temporaryRoot ?? Path.GetTempPath();
            if (!Directory.Exists(root) || (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) return;
            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (var (folder, id) in new[] { "killermcp-integration-", "killermcp-pdf-" }.SelectMany(prefix =>
                Directory.EnumerateDirectories(root, prefix + "*", SearchOption.TopDirectoryOnly).Select(folder => (folder, Path.GetFileName(folder)[prefix.Length..]))))
            {
                try
                {
                    if (!Guid.TryParseExact(id, "N", out _)
                        || Directory.GetLastWriteTimeUtc(folder) >= cutoff || HasReparsePoint(folder)) continue;
                    // A running workflow holds this file open, including work older than a day.
                    using (new FileStream(Path.Combine(folder, ".killermcp-active"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) { }
                    await DeleteAsync(folder).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, FileStream> TemporaryLeases = new(StringComparer.OrdinalIgnoreCase);

    private static void CreateTemporaryFolder(string path)
    {
        UserFolders.CreatePrivate(path);
        TemporaryLeases[path] = new FileStream(Path.Combine(path, ".killermcp-active"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
    }

    public static IReadOnlyList<AppAdapter> Create(string? notes, string? calendar, string? shell, string? scan, string? pdf, IntegrationPdfOptions? pdfOptions = null)
    {
        var tools = new List<AppAdapter>
        {
            Tool(ToolSafety.Additive, "killer_create_pdf", "Create a new PDF from HTML or plain text, given as content or as the path to a local HTML file. Use this to turn agent output or data from a Killer app into a PDF. The network is never used, so web fonts, pictures and style sheets from the web stay out, and scripts don't run. A local file can use the pictures, fonts and CSS files in its own folder. Returns the page count, and warnings that name everything left out.", ContentPdfSchema(), (input, token) => CreatePdf(pdf, input, token, pdfOptions)),
        };
        if (IsFile(notes)) tools.Add(Tool(ToolSafety.Additive, "killernotes_export_pdf", "Export one KillerNotes note directly to a new PDF.", IdOutputSchema(), (input, token) => NotePdf(notes!, pdf, input, token, pdfOptions)));
        if (IsFile(notes) && IsFile(pdf)) tools.Add(Tool(ToolSafety.Additive, "killernotes_export_notes_pdf", "Export up to 50 KillerNotes notes, in the order given, into one new PDF combined by KillerPDF.", NotesPdfSchema(), (input, token) => NotesPdf(notes!, pdf!, input, token, pdfOptions)));
        // These three run the same network scan as killerscan_scan_network.
        if (IsFile(scan)) tools.Add(Tool(ToolSafety.AdditiveOpenWorld, "killerscan_export_report_pdf", "Scan a network and create a PDF report with a device table.", ScanOutputSchema(), (input, token) => ScanPdf(scan!, pdf, input, token, pdfOptions)));
        if (IsFile(scan)) tools.Add(Tool(ToolSafety.AdditiveOpenWorld, "killerscan_export_report_html", "Scan a network and save KillerScan's own HTML report, the one its Export menu writes, with a sortable device table and a theme switcher. theme is the theme it opens in; exposure, bruised and the themes with a color, such as bruised-green, need KillerScan 2.1.0 or later, where blood, greed and cyanotic open bruised in red, green and blue, and malaise and ectoplasm open delirium in teal and purple.", ScanHtmlSchema(), (input, token) => ScanHtml(scan!, input, token)));
        if (IsFile(scan) && IsFile(notes)) tools.Add(Tool(ToolSafety.AdditiveOpenWorld, "killerscan_save_report_note", "Scan a network and save the device report as a new KillerNotes note.", ScanNoteSchema(), (input, token) => ScanNote(scan!, notes!, input, token)));
        if (IsFile(calendar) && AppVersion.IsAtLeast(calendar!, new Version(1, 1, 4))) tools.Add(Tool(ToolSafety.Additive, "killendar_export_agenda_pdf", "Export a Killendar agenda to a new PDF.", AgendaOutputSchema(), (input, token) => AgendaPdf(calendar!, pdf, input, token, pdfOptions)));
        if (IsFile(calendar) && AppVersion.IsAtLeast(calendar!, new Version(1, 1, 4)) && IsFile(notes)) tools.Add(Tool(ToolSafety.Additive, "killendar_save_agenda_note", "Save a Killendar agenda as a new KillerNotes note.", AgendaNoteSchema(), (input, token) => AgendaNote(calendar!, notes!, input, token)));
        if (IsFile(shell)) tools.Add(Tool(ToolSafety.Additive, "killershell_export_directory_pdf", "Export a KillerShell directory listing to a new PDF.", DirectoryOutputSchema(), (input, token) => DirectoryPdf(shell!, pdf, input, token, pdfOptions)));
        if (IsFile(shell) && IsFile(notes)) tools.Add(Tool(ToolSafety.Additive, "killershell_save_directory_note", "Save a KillerShell directory listing as a new KillerNotes note.", DirectoryNoteSchema(), (input, token) => DirectoryNote(shell!, notes!, input, token)));
        if (IsFile(pdf) && IsFile(notes)) tools.Add(Tool(ToolSafety.Additive, "killerpdf_save_text_as_note", "Export the text of a local PDF as Markdown with KillerPDF and save it as one new KillerNotes note. Scanned pages need killerpdf_ocr or killerpdf_scan_to_text first.", PdfTextNoteSchema(), (input, token) => PdfTextToNote(pdf!, notes!, input, token)));
        if (IsFile(pdf) && IsFile(notes)) tools.Add(Tool(ToolSafety.Additive, "killerpdf_save_report_as_note", "Run a KillerPDF report on a local PDF, such as its signatures, comments, measurements or preflight findings, and save the report as a new KillerNotes note. Never changes the PDF.", PdfReportNoteSchema(), (input, token) => PdfReportToNote(pdf!, notes!, input, token)));
        if (IsFile(pdf) && IsFile(notes)) tools.Add(Tool(ToolSafety.Additive, "killerpdf_save_pages_as_notes", "Render up to 100 selected KillerPDF pages and save each PNG of up to 32 MiB as a new KillerNotes note.", PdfNotesSchema(), (input, token) => PdfPagesToNotes(pdf!, notes!, input, token)));
        // The tools that create a PDF are Windows tools for now, because Microsoft Edge is only looked for there.
        if (!OperatingSystem.IsWindows() && pdfOptions?.EdgePath is null) tools.RemoveAll(tool => tool.Tool.Name.EndsWith("_pdf", StringComparison.Ordinal));
        // A tool that ends in a new note asks for KillerNotes first, not after a scan of several minutes.
        return [.. tools.Select(tool => tool.Tool.Name.EndsWith("_note", StringComparison.Ordinal) || tool.Tool.Name.EndsWith("_notes", StringComparison.Ordinal)
            ? new AppAdapter(tool.Tool, (input, token) => NotesContent.AvailabilityRefusal(notes!) is { } unavailable ? Task.FromResult(Error(unavailable)) : tool.CallAsync(input, token))
            : tool)];
    }

    private static AppAdapter Tool(ToolSafety safety, string name, string description, JsonObject schema, Func<JsonElement, CancellationToken, Task<AppCallResult>> call) => new(new RuntimeTool(safety, name, description, schema), call);

    private static async Task<AppCallResult> CreatePdf(string? pdf, JsonElement input, CancellationToken token, IntegrationPdfOptions? options)
    {
        // Everything wrong is named at once, so the next call can be right.
        var problems = new List<string>();
        string? Given(string name, int maximum)
        {
            if (!input.TryGetProperty(name, out var value)) return null;
            if (value.ValueKind == JsonValueKind.String && value.GetString() is { } text && !string.IsNullOrWhiteSpace(text) && text.Length <= maximum) return text;
            problems.Add($"{name} must be text of up to {maximum.ToString("N0", CultureInfo.InvariantCulture)} characters");
            return null;
        }
        if (!ObjectWith(input, "content", "path", "format", "title", "heading", "styles", "author", "subject", "keywords", "output")) problems.Add("an argument is not known");
        string? content = Given("content", 1_000_000), path = Given("path", 1024), title = Given("title", 240);
        string? author = Given("author", 1024), subject = Given("subject", 1024), keywords = Given("keywords", 1024);
        string format = Given("format", 10) ?? "html", styles = Given("styles", 10) ?? "auto";
        if (!OptionalBoolean(input, "heading", out var wanted)) problems.Add("heading must be true or false");
        bool? heading = input.TryGetProperty("heading", out _) ? wanted : null;
        if (format is not ("html" or "text")) problems.Add("format must be html or text");
        if (styles is not ("auto" or "default" or "none")) problems.Add("styles must be auto, default or none");
        bool hasContent = input.TryGetProperty("content", out _), hasPath = input.TryGetProperty("path", out _);
        if (!hasContent && !hasPath) problems.Add("content or path is needed: the page as text, or the absolute path to a local .html file");
        if (hasContent && hasPath) problems.Add("give content or path, not both");
        if (hasPath && format == "text") problems.Add("format is for content only, a file is read as HTML");
        if (path is not null)
        {
            if (!Path.IsPathFullyQualified(path) || Path.GetExtension(path).ToLowerInvariant() is not (".html" or ".htm")) problems.Add("path must be the absolute path to a .html or .htm file");
            else if (new FileInfo(path) is not { Exists: true } file) problems.Add("the file in path does not exist");
            else if (file.Length > HtmlPage.MaximumFileBytes) problems.Add("the file in path is larger than 10 MB");
        }
        var output = Given("output", 1024);
        if (output is null || !Path.IsPathFullyQualified(output) || !output.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) problems.Add("output must be an absolute path that ends in .pdf");
        else if (!Directory.Exists(Path.GetDirectoryName(output))) problems.Add("the folder in output does not exist");
        else if (File.Exists(output) || Directory.Exists(output)) problems.Add("the file in output already exists, so choose a new name");
        if (problems.Count > 0) return Error("The PDF was not created: " + string.Join("; ", problems.Distinct()));

        var (maker, missing) = await FindPdfMaker(pdf, options, token).ConfigureAwait(false);
        if (maker is null) return missing!;
        var properties = new PdfProperties(title, author, subject, keywords);
        if (format == "text")
            return await RenderPdf(maker, Document(title, $"<pre>{WebUtility.HtmlEncode(content)}</pre>", heading ?? true), output!, token, options, properties: properties).ConfigureAwait(false);

        HtmlPage page;
        try { page = path is null ? HtmlPage.Read(content!) : HtmlPage.Read(HtmlPage.Decode(await File.ReadAllBytesAsync(path, token).ConfigureAwait(false)), Path.GetDirectoryName(path)); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return Error("The PDF was not created: the file in path can't be opened"); }
        var usual = styles == "default" || styles == "auto" && !page.HasStyles;
        // A page with a heading or a look of its own is complete, so only a title the caller gave is printed on it.
        var printed = heading ?? !page.HasHeading ? title ?? (usual || heading == true ? page.Title : null) : null;
        var html = usual ? Document(printed ?? title ?? page.Title, page.Html, printed is not null) : printed is null ? page.Html : page.WithHeading(printed);
        return await RenderPdf(maker, html, output!, token, options, PageStylesLost, properties: properties with { Title = title ?? page.Title ?? page.Heading }, warnings: page.Warnings).ConfigureAwait(false);
    }

    // KillerNotes keeps a note's paragraphs 2 pixels apart.
    private const int NoteParagraphSpace = 30;

    private static async Task<AppCallResult> NotePdf(string notes, string? pdf, JsonElement input, CancellationToken token, IntegrationPdfOptions? options)
    {
        if (!IdOutput(input, out var id, out var output)) return Error("Provide a note ID and a new absolute PDF output path");
        var (maker, missing) = await FindPdfMaker(pdf, options, token).ConfigureAwait(false);
        if (maker is null) return missing!;
        var temp = TempFolder();
        try
        {
            CreateTemporaryFolder(temp);
            var html = Path.Combine(temp, "note.html");
            var response = await RunNotes(notes, ["export", "--id", id.ToString(), "--output", html], token).ConfigureAwait(false);
            if (response.ExitCode != 0 || !File.Exists(html)) return ProcessError("KillerNotes", response);
            return await RenderPdf(maker, await File.ReadAllTextAsync(html, token).ConfigureAwait(false), output!, token, options, NoteColorsLost, NoteParagraphSpace).ConfigureAwait(false);
        }
        finally { await DeleteAsync(temp).ConfigureAwait(false); }
    }

    private static async Task<AppCallResult> ScanPdf(string scan, string? pdf, JsonElement input, CancellationToken token, IntegrationPdfOptions? options)
    {
        if (!ScanInput(input, true, out var target, out var full, out var limit, out var output, out _)) return Error("Provide valid scan options and a new absolute PDF output path");
        if (!ScanTimeout(input, out var timeout)) return Error(ScanTimeoutRefusal);
        var (maker, missing) = await FindPdfMaker(pdf, options, token).ConfigureAwait(false);
        if (maker is null) return missing!;
        var (found, error) = await Scan(scan, target, full, limit, timeout, token).ConfigureAwait(false);
        if (found is null) return error!;
        var rendered = await RenderPdf(maker, ScanReport(found), output!, token, options).ConfigureAwait(false);
        if (rendered.IsError) return rendered;
        var answer = JsonNode.Parse(rendered.Text)!.AsObject();
        answer["target"] = found.Target;
        answer["devices"] = found.Rows.Length;
        answer["limitReached"] = found.LimitReached;
        answer["timedOut"] = found.TimeoutNote is not null;
        return WithScanNote(Ok(answer.ToJsonString(PlainText)), found.TimeoutNote);
    }

    /// <summary>Adds what KillerScan said about a scan that ran out of time to a tool's answer.</summary>
    private static AppCallResult WithScanNote(AppCallResult answer, string? note)
    {
        if (note is null || answer.IsError) return answer;
        try
        {
            if (JsonNode.Parse(answer.Text) is not JsonObject fields) return answer;
            fields["scanNote"] = note;
            return Ok(fields.ToJsonString(PlainText));
        }
        catch (JsonException) { return answer; }
    }

    // KillerScan writes the report itself into a private folder, and it is published from there the way a PDF is,
    // so the destination is checked again after the scan and a file that appeared meanwhile is never replaced.
    private static async Task<AppCallResult> ScanHtml(string scan, JsonElement input, CancellationToken token)
    {
        const string refusal = "Provide valid scan options, a theme KillerScan offers and a new absolute .html output path in an existing folder";
        if (!ObjectWith(input, "target", "full", "limit", "timeout", "theme", "output")) return Error(refusal);
        string? target = null;
        if (input.TryGetProperty("target", out var t) && (t.ValueKind != JsonValueKind.String || !ValidScanTarget(target = t.GetString()))) return Error(refusal);
        bool full = false;
        if (input.TryGetProperty("full", out var f)) { if (f.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return Error(refusal); full = f.GetBoolean(); }
        if (!OptionalInteger(input, "limit", 1, 100, 100, out int limit)) return Error(refusal);
        string theme = "dark";
        if (input.TryGetProperty("theme", out var th) && (th.ValueKind != JsonValueKind.String || !ReportThemes.Contains(theme = th.GetString()!, StringComparer.Ordinal))) return Error(refusal);
        if (!RequiredString(input, "output", 1024, out var output) || !NewHtml(output!)) return Error(refusal);
        if (!ScanTimeout(input, out var timeout)) return Error(ScanTimeoutRefusal);

        var (scope, problem) = await KillerScanAdapter.ResolveScopeAsync(scan, string.IsNullOrWhiteSpace(target) ? null : target, token).ConfigureAwait(false);
        if (scope is null) return Error(problem!);
        var temp = TempFolder();
        try
        {
            CreateTemporaryFolder(temp);
            var staged = Path.Combine(temp, "report.html");
            // The .html extension picks the format, so the scan's /json is left out.
            var seconds = timeout ?? KillerScanAdapter.ReportSeconds(scope);
            var args = KillerScanAdapter.ScanArguments(scope, full, limit, seconds).Where(arg => arg != "/json").ToList();
            args.AddRange(["/export", staged, "/theme", theme, "/quiet"]);
            var response = await KillerScanAdapter.RunScanAsync(scan, args, seconds, token).ConfigureAwait(false);
            // A report KillerScan still wrote when its time was up is kept, and the answer says so.
            var timedOut = KillerScanAdapter.RanOutOfTime(response);
            if (timedOut && !File.Exists(staged)) return KillerScanAdapter.OutOfTime(response);
            // An older KillerScan lists the themes it has, which doesn't say that an update brings this one.
            if (response.ExitCode != 0 && NewReportThemes.Contains(theme) && response.StandardError.Contains("/theme must name", StringComparison.Ordinal))
                return Error($"The theme {theme} needs KillerScan 2.1.0 or later. Update KillerScan or choose another theme.");
            if (response.ExitCode != 0 && !timedOut) return ProcessError("KillerScan", response);
            if (!File.Exists(staged)) return Error("KillerScan did not write the report");
            await PublishPdf(staged, output!, token).ConfigureAwait(false);
            // KillerScan writes this report itself and does not say whether the limit cut it.
            return WithScanNote(Ok(JsonSerializer.Serialize(new { output, target = scope.Target, theme, maximumDevices = limit, timedOut })), KillerScanAdapter.TimeoutNote(response));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Error(Limit(ex.Message)); }
        finally { await DeleteAsync(temp).ConfigureAwait(false); }
    }

    private static readonly string[] ReportColors = ["red", "orange", "yellow", "green", "teal", "blue", "purple", "magenta"];

    // What came with KillerScan 2.1.0. Only bruised, sepulchre, mourning and delirium take a color, as in bruised-green.
    private static readonly string[] NewReportThemes =
        ["exposure", "bruised", .. from theme in new[] { "bruised", "sepulchre", "mourning", "delirium" } from color in ReportColors select theme + "-" + color];

    // The themes KillerScan's /theme takes, newest last. Releases before 1.9.6 do not have trashpolka. Since 2.1.0 blood,
    // greed and cyanotic are colors of bruised, and malaise and ectoplasm are colors of delirium. Older releases know only
    // those five names, and newer ones still take them.
    private static readonly string[] ReportThemes =
        ["dark", "light", "black", "98se", "blood", "greed", "cyanotic", "ectoplasm", "decay", "malaise", "sepulchre", "delirium", "mourning", "trashpolka", .. NewReportThemes];

    private static bool NewHtml(string path) { try { return Path.IsPathFullyQualified(path) && (path.EndsWith(".html", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".htm", StringComparison.OrdinalIgnoreCase)) && Directory.Exists(Path.GetDirectoryName(path)) && !File.Exists(path) && !Directory.Exists(path); } catch { return false; } }

    private static async Task<AppCallResult> ScanNote(string scan, string notes, JsonElement input, CancellationToken token)
    {
        if (!ScanInput(input, false, out var target, out var full, out var limit, out _, out var group)) return Error("Provide valid scan options");
        if (!ScanTimeout(input, out var timeout)) return Error(ScanTimeoutRefusal);
        var (found, error) = await Scan(scan, target, full, limit, timeout, token).ConfigureAwait(false);
        if (found is null) return error!;
        return WithScanNote(await CreateNote(notes, "KillerScan network report", MarkdownScanReport(found), group, token).ConfigureAwait(false), found.TimeoutNote);
    }

    private static async Task<AppCallResult> AgendaPdf(string calendar, string? pdf, JsonElement input, CancellationToken token, IntegrationPdfOptions? options)
    {
        if (!AgendaInput(input, true, out var date, out var days, out var limit, out var output, out _)) return Error("Provide a date, valid agenda options, and a new absolute PDF output path");
        var (maker, missing) = await FindPdfMaker(pdf, options, token).ConfigureAwait(false);
        if (maker is null) return missing!;
        var json = await Agenda(calendar, date!, days, limit, token).ConfigureAwait(false);
        if (json.Error is not null) return json.Error;
        return await RenderPdf(maker, JsonReport($"Killendar Agenda: {date}", json.Root), output!, token, options).ConfigureAwait(false);
    }

    private static async Task<AppCallResult> AgendaNote(string calendar, string notes, JsonElement input, CancellationToken token)
    {
        if (!AgendaInput(input, false, out var date, out var days, out var limit, out _, out var group)) return Error("Provide a date and valid agenda options");
        var json = await Agenda(calendar, date!, days, limit, token).ConfigureAwait(false);
        if (json.Error is not null) return json.Error;
        return await CreateNote(notes, $"Killendar agenda {date}", MarkdownReport(json.Root), group, token).ConfigureAwait(false);
    }

    private static async Task<AppCallResult> DirectoryPdf(string shell, string? pdf, JsonElement input, CancellationToken token, IntegrationPdfOptions? options)
    {
        if (!DirectoryInput(input, true, out var path, out var limit, out var output, out _)) return Error("Provide an existing absolute directory and a new absolute PDF output path");
        var (maker, missing) = await FindPdfMaker(pdf, options, token).ConfigureAwait(false);
        if (maker is null) return missing!;
        var json = await DirectoryList(shell, path!, limit, token).ConfigureAwait(false);
        if (json.Error is not null) return json.Error;
        return await RenderPdf(maker, JsonReport($"Directory: {path}", json.Root), output!, token, options).ConfigureAwait(false);
    }

    private static async Task<AppCallResult> DirectoryNote(string shell, string notes, JsonElement input, CancellationToken token)
    {
        if (!DirectoryInput(input, false, out var path, out var limit, out _, out var group)) return Error("Provide an existing absolute directory");
        var json = await DirectoryList(shell, path!, limit, token).ConfigureAwait(false);
        if (json.Error is not null) return json.Error;
        return await CreateNote(notes, $"Directory listing: {Path.GetFileName(path)}", MarkdownReport(json.Root), group, token).ConfigureAwait(false);
    }

    private static async Task<AppCallResult> PdfPagesToNotes(string pdf, string notes, JsonElement input, CancellationToken token)
    {
        if (!ObjectWith(input, "path", "pages", "dpi", "group") || !ExistingFile(input, "path", ".pdf", out var path)) return Error(TooLarge(input, "path") ?? "Provide an existing absolute PDF path");
        string? pages = "1";
        if (input.TryGetProperty("pages", out var p) && (p.ValueKind != JsonValueKind.String || (pages = p.GetString())!.Length > 200 || !PageList().IsMatch(pages))) return Error("Pages must look like 1-3,5");
        if (!BoundedPageSelection(pages!)) return Error("Select 1 to 100 distinct positive page numbers");
        if (NotesContent.AvailabilityRefusal(notes) is { } unavailable) return Error(unavailable);
        if (!OptionalInteger(input, "dpi", 72, 600, 150, out var dpi)) return Error("DPI must be a whole number from 72 to 600");
        var group = input.TryGetProperty("group", out var g) && g.ValueKind == JsonValueKind.String ? g.GetString() : null;
        var temp = TempFolder();
        try
        {
            CreateTemporaryFolder(temp);
            var rendered = await RunApp(pdf, ["--to-image", path!, temp, "--pages", pages!, "--dpi", dpi.ToString(), "--format", "png"], 300, token).ConfigureAwait(false);
            if (rendered.ExitCode != 0) return ProcessError("KillerPDF", rendered);
            var images = Directory.EnumerateFiles(temp, "*.png").Take(101).OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToArray();
            if (images.Length == 0) return Error("KillerPDF did not render any pages");
            if (images.Length > 100) return Error("KillerPDF rendered more than 100 pages; no notes were imported");
            if (images.Any(image => RenderedPageNumber(image) < 1)) return Error("KillerPDF returned an image without a source page number");
            var oversized = images.FirstOrDefault(image => new FileInfo(image).Length > 32L * 1024 * 1024);
            if (oversized is not null)
                return Error(new JsonObject { ["error"] = "A rendered PNG is larger than the 32 MiB KillerNotes accepts. Reduce DPI.", ["failedAtPage"] = RenderedPageNumber(oversized), ["created"] = new JsonArray() }.ToJsonString());
            var created = new JsonArray();
            foreach (var image in images)
            {
                var args = new List<string> { "import-image", "--path", image };
                if (!string.IsNullOrWhiteSpace(group)) args.AddRange(["--group", group!]);
                var result = await RunNotes(notes, args, token).ConfigureAwait(false);
                JsonNode? note = null;
                if (result.ExitCode == 0)
                {
                    try { note = JsonNode.Parse(result.StandardOutput); }
                    catch (JsonException) { }
                }
                if (note is null)
                {
                    // Notes already made stay made, so the error names them.
                    var failure = result.ExitCode != 0 ? ProcessError("KillerNotes", result).Text : "KillerNotes returned an invalid response";
                    return Error(new JsonObject { ["error"] = failure, ["failedAtPage"] = RenderedPageNumber(image), ["created"] = created }.ToJsonString());
                }
                created.Add(note);
            }
            return Ok(new JsonObject { ["created"] = created }.ToJsonString());
        }
        finally { await DeleteAsync(temp).ConfigureAwait(false); }
    }

    private static int RenderedPageNumber(string image)
    {
        string name = Path.GetFileNameWithoutExtension(image);
        int marker = name.LastIndexOf("page-", StringComparison.OrdinalIgnoreCase);
        return marker >= 0 && int.TryParse(name[(marker + 5)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int page) && page > 0 ? page : 0;
    }

    private static bool BoundedPageSelection(string selection)
    {
        var selected = new HashSet<int>();
        foreach (string part in selection.Split(','))
        {
            string[] bounds = part.Split('-');
            if (!int.TryParse(bounds[0], out int first) || first < 1 ||
                !int.TryParse(bounds[^1], out int last) || last < 1) return false;
            if (first > last) (first, last) = (last, first);
            if ((long)last - first + 1 > 100) return false;
            for (int page = first; ; page++)
            {
                selected.Add(page);
                if (selected.Count > 100) return false;
                if (page == last) break;
            }
        }
        return selected.Count > 0;
    }

    private static async Task<AppCallResult> PdfTextToNote(string pdf, string notes, JsonElement input, CancellationToken token)
    {
        if (!ObjectWith(input, "path", "pages", "title", "group") || !ExistingFile(input, "path", ".pdf", out var path)) return Error(TooLarge(input, "path") ?? "Provide an existing absolute PDF path");
        string? pages = null, title = Path.GetFileNameWithoutExtension(path), group = null;
        if (input.TryGetProperty("pages", out var p) && (p.ValueKind != JsonValueKind.String || (pages = p.GetString())!.Length > 200 || !PageList().IsMatch(pages))) return Error("Pages must look like 1-3,5");
        if (input.TryGetProperty("title", out var t) && (t.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(title = t.GetString()) || title!.Length > 240)) return Error("Title must be 1 to 240 characters");
        if (input.TryGetProperty("group", out var g) && (g.ValueKind != JsonValueKind.String || (group = g.GetString())!.Length > 240)) return Error("Group must be at most 240 characters");
        // A KillerPDF without --export would open its window with the file instead, so ask first.
        var help = await RunApp(pdf, ["--help"], 15, token).ConfigureAwait(false);
        if (help.ExitCode != 0 || !KillerPdfCapabilities.Supports(help.StandardOutput, "--export <in.pdf>")) return Error("KillerPDF 1.9 or later is needed to export a PDF's text");
        var temp = TempFolder();
        try
        {
            CreateTemporaryFolder(temp);
            var markdown = Path.Combine(temp, "text.md");
            var args = new List<string> { "--export", path!, markdown };
            if (pages is not null) args.AddRange(["--pages", pages]);
            var exported = await RunApp(pdf, args, 300, token).ConfigureAwait(false);
            if (exported.ExitCode != 0 || !File.Exists(markdown)) return Error(Limit(string.IsNullOrWhiteSpace(exported.StandardOutput) ? "KillerPDF could not export the text" : exported.StandardOutput.Trim()));
            using var reader = File.OpenText(markdown);
            var characters = new char[Math.Min(reader.BaseStream.Length, NotesContent.NoteLimit) + 1];
            int count = await reader.ReadBlockAsync(characters.AsMemory(), token).ConfigureAwait(false);
            if (count > NotesContent.NoteLimit) return Error("The exported text exceeds the 500,000 characters a KillerNotes note holds.");
            var text = new string(characters, 0, count);
            if (string.IsNullOrWhiteSpace(text)) return Error("The PDF has no text to save. Run killerpdf_ocr or killerpdf_scan_to_text on a scanned PDF first.");
            return await CreateNote(notes, title!, text, group, token).ConfigureAwait(false);
        }
        finally { await DeleteAsync(temp).ConfigureAwait(false); }
    }

    private static readonly (string Name, string Command, string Label)[] PdfReports =
    [
        ("signatures", "--signatures", "Signatures"), ("comments", "--comments", "Comments"),
        ("measurements", "--measurements", "Measurements"), ("navigation", "--navigation-audit", "Navigation audit"),
        ("layers", "--layers", "Layers"), ("print-production", "--print-production", "Print production"),
        ("portfolio", "--portfolio", "Portfolio"), ("attachments", "--attachments", "Attachments"),
        ("separations", "--separations", "Separations"), ("preflight", "--preflight", "Preflight"),
        ("accessibility", "--accessibility", "Accessibility"), ("fields", "--recognize-fields", "Recognized form fields"),
    ];

    private static async Task<AppCallResult> PdfReportToNote(string pdf, string notes, JsonElement input, CancellationToken token)
    {
        if (!ObjectWith(input, "path", "report", "title", "group") || !ExistingFile(input, "path", ".pdf", out var path)) return Error(TooLarge(input, "path") ?? "Provide an existing absolute PDF path and a report");
        if (!input.TryGetProperty("report", out var r) || r.ValueKind != JsonValueKind.String || PdfReports.FirstOrDefault(item => item.Name == r.GetString()) is not { Command: not null } report) return Error("Report must be one of " + string.Join(", ", PdfReports.Select(item => item.Name)));
        string? title = $"KillerPDF {report.Label}: {Path.GetFileName(path)}", group = null;
        if (input.TryGetProperty("title", out var t) && (t.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(title = t.GetString()) || title!.Length > 240)) return Error("Title must be 1 to 240 characters");
        if (input.TryGetProperty("group", out var g) && (g.ValueKind != JsonValueKind.String || (group = g.GetString())!.Length > 240)) return Error("Group must be at most 240 characters");
        // A KillerPDF without the report would open its window with the file instead, so ask first.
        var help = await RunApp(pdf, ["--help"], 15, token).ConfigureAwait(false);
        if (help.ExitCode != 0 || !KillerPdfCapabilities.Supports(help.StandardOutput, report.Command + " <in.pdf>")) return Error($"This KillerPDF has no {report.Label.ToLowerInvariant()} report; KillerPDF 1.9 or later is needed");
        // The reports exit 3 when they have findings, which is still a finished report.
        var result = await RunApp(pdf, [report.Command, path!], 120, token).ConfigureAwait(false);
        if (result.ExitCode is not (0 or 3) || result.OutputExceeded || string.IsNullOrWhiteSpace(result.StandardOutput)) return Error(Limit(string.IsNullOrWhiteSpace(result.StandardOutput) ? "KillerPDF could not run the report" : result.StandardOutput.Trim()));
        return await CreateNote(notes, title!, "```text\n" + result.StandardOutput.TrimEnd() + "\n```\n", group, token).ConfigureAwait(false);
    }

    private static async Task<AppCallResult> NotesPdf(string notes, string pdf, JsonElement input, CancellationToken token, IntegrationPdfOptions? options)
    {
        if (!ObjectWith(input, "ids", "output") || !input.TryGetProperty("ids", out var ids) || ids.ValueKind != JsonValueKind.Array || ids.GetArrayLength() is < 1 or > 50
            || !RequiredString(input, "output", 1024, out var output) || !NewPdf(output!)) return Error("Provide 1 to 50 note IDs and a new absolute PDF output path");
        var list = new List<int>();
        foreach (var id in ids.EnumerateArray())
        {
            if (id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out var number) || number < 1) return Error("Note IDs must be positive whole numbers");
            list.Add(number);
        }
        var (maker, missing) = await FindPdfMaker(pdf, options, token).ConfigureAwait(false);
        if (maker is null) return missing!;
        // Combining writes a new file, so a name KillerPDF puts in each note first would be lost again.
        if (list.Count > 1) maker = maker with { KillerPdf = null };
        var temp = TempFolder();
        try
        {
            CreateTemporaryFolder(temp);
            var parts = new List<string>();
            var remark = MadeByKillerPdf(NoteColorsLost);
            var usual = remark.Length;
            int? pages = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var html = Path.Combine(temp, $"note-{i + 1}.html");
                var exported = await RunNotes(notes, ["export", "--id", list[i].ToString(), "--output", html], token).ConfigureAwait(false);
                if (exported.ExitCode != 0 || !File.Exists(html)) return ProcessError("KillerNotes", exported);
                var part = Path.Combine(temp, $"note-{i + 1}.pdf");
                var rendered = await RenderPdf(maker, await File.ReadAllTextAsync(html, token).ConfigureAwait(false), part, token, options, NoteColorsLost, NoteParagraphSpace).ConfigureAwait(false);
                if (rendered.IsError) return Error($"Note {list[i]}: {rendered.Text}");
                var said = JsonNode.Parse(rendered.Text)!;
                // One note whose pages could not be counted leaves the sum out.
                pages += said["pages"]?.GetValue<int>();
                // What one note lost is told under its ID, after the sentence that is true for all of them.
                if (!maker.IsEdge && said["note"]!.GetValue<string>()[usual..] is { Length: > 0 } own) remark += $" Note {list[i]}:{own}";
                parts.Add(part);
            }
            var combined = parts[0];
            if (parts.Count > 1)
            {
                combined = Path.Combine(temp, "notes.pdf");
                var merged = await RunApp(pdf, new[] { "--merge", combined }.Concat(parts), 120, token).ConfigureAwait(false);
                if (merged.ExitCode != 0 || !File.Exists(combined)) return Error(Limit(string.IsNullOrWhiteSpace(merged.StandardOutput) ? "KillerPDF could not combine the notes" : merged.StandardOutput.Trim()));
            }
            await PublishPdf(combined, output!, token).ConfigureAwait(false);
            var answer = new JsonObject { ["output"] = output, ["notes"] = parts.Count };
            if (pages is { } counted) answer["pages"] = counted;
            CreatedFiles.Describe(answer, output!);
            if (!maker.IsEdge) { answer["createdWith"] = "KillerPDF"; answer["note"] = remark; }
            return Ok(answer.ToJsonString(PlainText));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Error(Limit(ex.Message)); }
        finally { await DeleteAsync(temp).ConfigureAwait(false); }
    }

    // A report scans exactly what a direct scan would: the same scope rule, settled before any probe.
    // One more device than asked for shows whether the limit cut the list, and the report then says so.
    private static async Task<(ScanResult? Found, AppCallResult? Error)> Scan(string path, string? target, bool full, int limit, int? timeout, CancellationToken token)
    {
        var (scope, problem) = await KillerScanAdapter.ResolveScopeAsync(path, string.IsNullOrWhiteSpace(target) ? null : target, token).ConfigureAwait(false);
        if (scope is null) return (null, Error(problem!));
        var seconds = timeout ?? KillerScanAdapter.ReportSeconds(scope);
        var response = await KillerScanAdapter.RunScanAsync(path, KillerScanAdapter.ScanArguments(scope, full, limit + 1, seconds), seconds, token).ConfigureAwait(false);
        var devices = KillerScanAdapter.ScannedDevices(response, limit + 1);
        if (devices.IsError) return (null, devices);
        using var document = JsonDocument.Parse(devices.Text);
        var rows = document.RootElement.Clone().EnumerateArray().ToArray();
        return (new ScanResult(rows.Take(limit).ToArray(), rows.Length > limit, scope.Target, seconds, KillerScanAdapter.TimeoutNote(response)), null);
    }

    /// <summary>What a report shows. TimeoutNote is set when KillerScan ran out of time and listed only what it had found.</summary>
    private sealed record ScanResult(JsonElement[] Rows, bool LimitReached, string Target, int Seconds, string? TimeoutNote);

    private const string ScanTimeoutRefusal = "Timeout must be a whole number of seconds from 10 to 300";
    private static bool ScanTimeout(JsonElement input, out int? seconds)
    {
        var valid = OptionalInteger(input, "timeout", KillerScanAdapter.MinimumScanSeconds, KillerScanAdapter.MaximumScanSeconds, 0, out var value);
        seconds = value == 0 ? null : value;
        return valid;
    }

    private static Task<(JsonElement Root, AppCallResult? Error)> Agenda(string path, string date, int days, int limit, CancellationToken token) => JsonCommand(path, ["agenda", date, days.ToString(), "--limit", limit.ToString()], "Killendar", 30, token);
    private static Task<(JsonElement Root, AppCallResult? Error)> DirectoryList(string path, string directory, int limit, CancellationToken token) => JsonCommand(path, ["list", directory, "--limit", limit.ToString()], "KillerShell", 30, token);

    private static async Task<(JsonElement Root, AppCallResult? Error)> JsonCommand(string path, IEnumerable<string> args, string app, int seconds, CancellationToken token)
    {
        var response = await RunApp(path, args, seconds, token).ConfigureAwait(false);
        if (response.ExitCode != 0 || response.OutputExceeded) return (default, ProcessError(app, response));
        try { using var document = JsonDocument.Parse(response.StandardOutput); return (document.RootElement.Clone(), null); }
        catch (JsonException) { return (default, Error(app + " returned invalid JSON")); }
    }

    // Reports and exported text can run past what a command line holds, so long text goes to
    // KillerNotes in a file when it accepts one.
    private static async Task<AppCallResult> CreateNote(string notes, string title, string content, string? group, CancellationToken token)
    {
        if (NotesContent.AvailabilityRefusal(notes) is { } unavailable) return Error(unavailable);
        var args = new List<string> { "create", "--title", title };
        if (!string.IsNullOrWhiteSpace(group)) args.AddRange(["--group", group!]);
        var (contentArguments, folder, problem) = await NotesContent.ArgumentsAsync(notes, content, token, args).ConfigureAwait(false);
        if (problem is not null) return Error(problem);
        try
        {
            args.AddRange(contentArguments);
            var result = await RunNotes(notes, args, token).ConfigureAwait(false);
            return result.ExitCode == 0 && !result.OutputExceeded ? Ok(result.StandardOutput.Trim()) : ProcessError("KillerNotes", result);
        }
        finally { NotesContent.Delete(folder); }
    }

    /// <summary>What makes the PDFs of one call: Microsoft Edge, or KillerPDF on a PC without it.</summary>
    private sealed record PdfMaker(string Path, bool IsEdge, string? KillerPdf);

    /// <summary>Finds what makes the PDF. Tools ask before their own work, so nobody waits for a scan that cannot become a PDF.</summary>
    private static async Task<(PdfMaker? Maker, AppCallResult? Error)> FindPdfMaker(string? pdf, IntegrationPdfOptions? options, CancellationToken token)
    {
        if (Edge(options) is { } edge) return (new PdfMaker(edge, true, IsFile(pdf) ? pdf : null), null);
        if (!IsFile(pdf)) return (null, Error("Creating a PDF needs Microsoft Edge or KillerPDF 1.9 or later, and neither is installed"));
        // A KillerPDF without --convert-office would open its window with the file instead, so ask first.
        try
        {
            var help = await RunApp(pdf!, ["--help"], 15, token).ConfigureAwait(false);
            if (help.ExitCode == 0 && KillerPdfCapabilities.Supports(help.StandardOutput, "--convert-office <in.docx") && KillerPdfCapabilities.Supports(help.StandardOutput, "--export <in.pdf>"))
                return (new PdfMaker(pdf!, false, pdf), null);
            return (null, Error("Creating a PDF needs Microsoft Edge or KillerPDF 1.9 or later, and this KillerPDF is older"));
        }
        catch (TimeoutException exception) { return (null, Error(Limit(exception.Message))); }
    }

    /// <param name="lost">For KillerPDF's note: what of this page it does not keep, or null when nothing worth mentioning.</param>
    /// <param name="properties">What the PDF says about itself, or null to keep the title the page has.</param>
    /// <param name="warnings">What the page asked for and does not get.</param>
    private static async Task<AppCallResult> RenderPdf(PdfMaker maker, string html, string output, CancellationToken token, IntegrationPdfOptions? options, string? lost = null, int paragraphSpace = HtmlWordDocument.UsualParagraphSpace,
        PdfProperties? properties = null, IReadOnlyList<string>? warnings = null)
    {
        if (!maker.IsEdge) return await RenderPdfWithoutEdge(maker.Path, html, output, token, options, lost, paragraphSpace, properties, warnings).ConfigureAwait(false);
        var edge = maker.Path;
        return await StagePdf(output, token, options, async (temp, rendered, timeout, deadline) =>
        {
            var source = Path.Combine(temp, "report.html");
            await File.WriteAllTextAsync(source, Harden(html), new UTF8Encoding(false), deadline).ConfigureAwait(false);
            // A private profile keeps browser data separate. The resolver rule fails every host name
            // lookup, and the dead proxy, with loopback taken out of its bypass list, fails every
            // request to an address, so nothing in the page can reach a server.
            var result = await ProcessRunner.RunAsync(edge,
            [
                "--headless", "--disable-gpu", "--no-pdf-header-footer", "--user-data-dir=" + Path.Combine(temp, "profile"),
                "--host-resolver-rules=MAP * ~NOTFOUND", "--proxy-server=http://127.0.0.1:9", "--proxy-bypass-list=<-loopback>",
                "--disable-background-networking", "--disable-component-update", "--disable-extensions", "--disable-sync", "--no-first-run",
                "--print-to-pdf=" + rendered, new Uri(source).AbsoluteUri,
            ], timeout, 32768, deadline, environment: new Dictionary<string, string?> { ["__COMPAT_LAYER"] = null }).ConfigureAwait(false);
            if (result.ExitCode != 0) return ProcessError("PDF creation", result);
            await WaitForPdf(rendered, deadline).ConfigureAwait(false);
            var created = Created(new JsonObject { ["output"] = output }, rendered, properties, warnings);
            if (maker.KillerPdf is { } killerPdf) await StampWithKillerPdf(killerPdf, rendered, Path.Combine(temp, "stamped.pdf"), deadline).ConfigureAwait(false);
            return created;
        }).ConfigureAwait(false);
    }

    // From this version KillerPDF names itself with its version in every PDF it writes.
    private static readonly Version FirstStampingKillerPdf = new(2, 1, 0);

    /// <summary>
    /// Lets the installed KillerPDF write the finished PDF, so the file names KillerPDF and its version. When it is
    /// too old, can't do it or takes too long, the PDF stays as it is, with KillerMCP's own name.
    /// </summary>
    private static async Task StampWithKillerPdf(string killerPdf, string rendered, string stamped, CancellationToken token)
    {
        try
        {
            if (await KillerPdfAdapter.VersionAsync(killerPdf, token).ConfigureAwait(false) is not { } version || version < FirstStampingKillerPdf) return;
            var result = await RunApp(killerPdf, ["--set-metadata", rendered, stamped, "--creator", PdfProperties.OwnMaker], 30, token).ConfigureAwait(false);
            if (result.ExitCode == 0 && new FileInfo(stamped) is { Exists: true, Length: > 0 }) File.Move(stamped, rendered, overwrite: true);
        }
        // Time running out ends here too. Publishing notices a call that the client cancelled.
        catch (Exception exception) when (exception is TimeoutException or OperationCanceledException or InvalidOperationException or IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Finishes a PDF that was just made: its properties, and an answer with its pages and what it lacks.</summary>
    private static AppCallResult Created(JsonObject answer, string rendered, PdfProperties? properties, IReadOnlyList<string>? warnings)
    {
        var told = (warnings ?? []).ToList();
        var maker = answer["createdWith"]?.GetValue<string>() ?? PdfProperties.OwnMaker;
        if ((properties is null ? PdfProperties.KeepTitle(rendered, maker) : properties.Write(rendered, maker)) is { } pages) answer["pages"] = pages;
        else told.Add("The PDF's title and other properties could not be set, and its pages could not be counted");
        if (told.Count > 0) answer["warnings"] = new JsonArray([.. told.Select(warning => (JsonNode)warning)]);
        return Ok(answer.ToJsonString(PlainText));
    }

    private const string PageStylesLost = " It keeps headings, lists, tables and links, but not the page's own styles.";
    private const string NoteColorsLost = " It keeps text styles, lists, tables, pictures and links, but not the colors.";
    private static string MadeByKillerPdf(string? lost) => "Microsoft Edge is not installed, so KillerPDF made this PDF." + lost;

    /// <summary>Makes the PDF with KillerPDF, which has no HTML input, from a Word document of the same content.</summary>
    private static async Task<AppCallResult> RenderPdfWithoutEdge(string pdf, string html, string output, CancellationToken token, IntegrationPdfOptions? options, string? lost, int paragraphSpace, PdfProperties? properties, IReadOnlyList<string>? warnings)
    {
        return await StagePdf(output, token, options, async (temp, rendered, _, deadline) =>
        {
            var document = HtmlWordDocument.Read(html, paragraphSpace);
            var source = Path.Combine(temp, "report.docx");
            using (var file = new FileStream(source, FileMode.CreateNew, FileAccess.Write, FileShare.None)) document.Save(file);
            var result = await RunApp(pdf, ["--convert-office", source, rendered], 90, deadline).ConfigureAwait(false);
            if (result.ExitCode != 0 || !File.Exists(rendered)) return Error(KillerPdfReason(result, "KillerPDF could not create the PDF"));

            var note = MadeByKillerPdf(lost);
            if (document.LeftOut > 0) note += $" {document.LeftOut} {(document.LeftOut == 1 ? "picture or embedded part was" : "pictures or embedded parts were")} left out. Only PNG, JPEG, GIF and BMP pictures written as data URLs can be used.";
            // KillerPDF leaves out a character that no installed font has and says nothing, so its text is read back.
            if (document.Unusual.Count > 0)
            {
                var text = Path.Combine(temp, "report.txt");
                var exported = await RunApp(pdf, ["--export", rendered, text], 90, deadline).ConfigureAwait(false);
                if (exported.ExitCode != 0 || !File.Exists(text)) return Error(KillerPdfReason(exported, "KillerPDF could not check the finished PDF"));
                var present = (await File.ReadAllTextAsync(text, deadline).ConfigureAwait(false)).EnumerateRunes().ToHashSet();
                var missing = document.Unusual.Where(rune => !present.Contains(rune)).ToArray();
                var shown = string.Join(" ", missing.Take(20));
                // A lost emoji or icon is worth a note. A lost letter, comma or math sign changes what the page says.
                if (missing.Any(rune => Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.OtherSymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned))) return Error("No installed font that KillerPDF can use has these characters: " + shown + ". Install Microsoft Edge to create this PDF");
                if (missing.Length > 0) note += " These characters are missing, because no installed font has them: " + shown;
            }
            // KillerPDF gives such a PDF no title of its own, so the page's is taken.
            return Created(new JsonObject { ["output"] = output, ["createdWith"] = "KillerPDF", ["note"] = note }, rendered, properties ?? new PdfProperties(HtmlPage.Read(html).Title), warnings);
        }).ConfigureAwait(false);
    }

    private static readonly JsonSerializerOptions PlainText = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // KillerPDF writes the reason for a failure to its standard output.
    private static string KillerPdfReason(ProcessResult result, string otherwise) => Limit(string.IsNullOrWhiteSpace(result.StandardOutput) ? otherwise : result.StandardOutput.Trim());

    /// <summary>
    /// Runs one way of making a PDF in a private temporary folder under one deadline, and publishes the
    /// finished file only when that succeeded.
    /// </summary>
    private static async Task<AppCallResult> StagePdf(string output, CancellationToken token, IntegrationPdfOptions? options, Func<string, string, TimeSpan, CancellationToken, Task<AppCallResult>> render)
    {
        if (!NewPdf(output)) return Error("Output must be a new absolute PDF path in an existing folder");
        var temp = Path.Combine(options?.TemporaryRoot ?? Path.GetTempPath(), "killermcp-integration-" + Guid.NewGuid().ToString("N"));
        var timeout = options?.Timeout ?? TimeSpan.FromSeconds(90);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(timeout);
        try
        {
            CreateTemporaryFolder(temp);
            var rendered = Path.Combine(temp, "report.pdf");
            var result = await render(temp, rendered, timeout, deadline.Token).ConfigureAwait(false);
            if (result.IsError) return result;
            // The deadline is for making the PDF. A finished one is kept.
            await PublishPdf(rendered, output, token, options?.CopyPdf).ConfigureAwait(false);
            var answer = JsonNode.Parse(result.Text)!.AsObject();
            CreatedFiles.Describe(answer, output);
            return Ok(answer.ToJsonString(PlainText));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Error("PDF creation timed out"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException or InvalidOperationException) { return Error(Limit(ex.Message)); }
        finally { await DeleteAsync(temp).ConfigureAwait(false); }
    }

    /// <summary>
    /// Checks the destination again right before a staged result is published. The first check ran before
    /// the app started, and a folder on the way can be swapped for a link while the app works.
    /// </summary>
    internal static void RecheckDestination(string output)
    {
        if (AgentPaths.WriteRefusal(output) is { } refusal) throw new UnauthorizedAccessException(refusal);
    }

    /// <summary>Publishes a staged output folder after checking the destination again.</summary>
    internal static void PublishFolder(string staged, string output)
    {
        RecheckDestination(output);
        // Every name inside came from the document, so each entry is checked before the folder appears.
        if (AgentPaths.StagedFolderRefusal(staged) is { } refusal) throw new UnauthorizedAccessException(refusal);
        Directory.Move(staged, output);
    }

    internal static async Task PublishPdf(string source, string output, CancellationToken token, Func<Stream, Stream, CancellationToken, Task>? copy = null)
    {
        RecheckDestination(output);
        var sibling = Path.Combine(Path.GetDirectoryName(output)!, ".killermcp-pdf-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous))
            await using (var destination = new FileStream(sibling, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                if (copy is null) await input.CopyToAsync(destination, token).ConfigureAwait(false);
                else await copy(input, destination, token).ConfigureAwait(false);
                await destination.FlushAsync(token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            RecheckDestination(output);
            // Both paths share a directory, so this publishes a completed file in one move.
            // A destination created during rendering is preserved by the non-overwriting move.
            File.Move(sibling, output, false);
        }
        finally
        {
            try { File.Delete(sibling); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static async Task WaitForPdf(string path, CancellationToken token)
    {
        (long Length, DateTime Modified)? previous = null;
        var stable = Stopwatch.StartNew();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                // The launcher can exit while another browser process is still writing the PDF.
                // An exclusive read, a finished trailer and an unchanged file are all required.
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                var current = (file.Length, File.GetLastWriteTimeUtc(path));
                if (previous != current) { previous = current; stable.Restart(); }
                if (file.Length >= 12 && stable.Elapsed >= TimeSpan.FromMilliseconds(500))
                {
                    var header = new byte[5];
                    file.ReadExactly(header);
                    var tail = new byte[(int)Math.Min(file.Length, 1024)];
                    file.Seek(-tail.Length, SeekOrigin.End);
                    file.ReadExactly(tail);
                    if (Encoding.ASCII.GetString(header) == "%PDF-" && Encoding.ASCII.GetString(tail).TrimEnd().EndsWith("%%EOF", StringComparison.Ordinal)) return;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { previous = null; stable.Restart(); }
            await Task.Delay(100, token).ConfigureAwait(false);
        }
    }

    // Notes and agent content are untrusted HTML. The policy comes first in the document, ahead of
    // anything the content could use to slip it. Base and meta elements are disabled because the
    // policy cannot stop a base or a refresh from pointing the page elsewhere, including a file
    // share. A browser starts one of these elements only at a less-than sign followed by the tag
    // name and a space, slash or greater-than sign, whatever the attributes say or encode. Renaming
    // the tag to an unknown x-base or x-meta element there disables it wherever it appears, including
    // in nested or split markup, and removes no text, so it cannot join the pieces around it into a new
    // element. A real tag renamed this way shows nothing; the same letters inside an attribute value,
    // a comment or text such as a textarea read x-base or x-meta instead. The policy element added here
    // supplies the character set.
    internal static string Harden(string html)
    {
        var body = LeadingDoctype().Replace(BaseOrMeta().Replace(html, "<x-"), string.Empty, 1);
        return "<!doctype html><meta charset=\"utf-8\"><meta http-equiv=\"Content-Security-Policy\" content=\"" + ContentPolicy + "\">" + LongWords + body;
    }

    // Paper does not scroll, so a web address wider than the page continues on the next line instead of being cut off.
    // The page's own styles come later and win.
    private const string LongWords = "<style>body{overflow-wrap:break-word}</style>";

    private const string ContentPolicy = "default-src 'none'; style-src 'unsafe-inline'; img-src data:; font-src data:";

    [System.Text.RegularExpressions.GeneratedRegex(@"<(?=[Bb][Aa][Ss][Ee](?:[\t\n\f\r />]|\z)|[Mm][Ee][Tt][Aa](?:[\t\n\f\r />]|\z))", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex BaseOrMeta();

    [System.Text.RegularExpressions.GeneratedRegex(@"^[^<]*<!doctype[^>]*>", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex LeadingDoctype();

    private static string JsonReport(string title, JsonElement root)
    {
        var rows = Rows(root);
        return Document(title, $"<p>{rows.Length} result(s)</p>{JsonTable(rows)}");
    }

    private static readonly (string Key, string Label)[] ScanColumns =
    [
        ("ipAddress", "IP address"), ("hostname", "Hostname"), ("macAddress", "MAC address"),
        ("vendor", "Vendor"), ("deviceType", "Type"), ("openPortsDisplay", "Open ports")
    ];

    private static string ScanScope(string? target) => string.IsNullOrWhiteSpace(target) ? "Local network" : target!;
    private static string DeviceCount(int count, bool limitReached) => limitReached
        ? $"First {count} {(count == 1 ? "device" : "devices")} shown. The scan found more."
        : $"{count} {(count == 1 ? "device" : "devices")} found.";

    private static string ScanSummary(ScanResult found) => DeviceCount(found.Rows.Length, found.LimitReached)
        + (found.TimeoutNote is { } note ? $" The scan ran out of time after {found.Seconds} seconds, so some devices may be missing. KillerScan's own message: {note}" : "");

    private static string ScanReport(ScanResult found) =>
        Document("KillerScan Network Report", $"<p>Scan target: {WebUtility.HtmlEncode(ScanScope(found.Target))}</p><p>{WebUtility.HtmlEncode(ScanSummary(found))}</p><h2>Devices</h2>{ScanTable(found.Rows)}");

    private static string MarkdownScanReport(ScanResult found)
    {
        var text = new StringBuilder();
        text.Append("Scan target: ").AppendLine(MarkdownCell(ScanScope(found.Target))).AppendLine();
        text.AppendLine(ScanSummary(found)).AppendLine();
        text.Append('|');
        foreach (var column in ScanColumns) text.Append(' ').Append(column.Label).Append(" |");
        text.AppendLine();
        text.Append('|');
        foreach (var _ in ScanColumns) text.Append(" --- |");
        text.AppendLine();
        foreach (var row in found.Rows)
        {
            text.Append('|');
            foreach (var column in ScanColumns)
                text.Append(' ').Append(MarkdownCell(row.ValueKind == JsonValueKind.Object && row.TryGetProperty(column.Key, out var value) ? Display(value) : string.Empty)).Append(" |");
            text.AppendLine();
        }
        return text.ToString();
    }

    private static string MarkdownCell(string value) => value.Replace("\\", "\\\\").Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");

    private static string ScanTable(JsonElement[] rows)
    {
        var columns = ScanColumns;
        var table = new StringBuilder("<table><thead><tr>");
        foreach (var column in columns) table.Append("<th>").Append(column.Label).Append("</th>");
        table.Append("</tr></thead><tbody>");
        foreach (var row in rows)
        {
            table.Append("<tr>");
            foreach (var column in columns)
                table.Append("<td>").Append(CellText(row.ValueKind == JsonValueKind.Object && row.TryGetProperty(column.Key, out var value) ? Display(value) : string.Empty)).Append("</td>");
            table.Append("</tr>");
        }
        table.Append("</tbody></table>");
        return table.ToString();
    }

    private static string JsonTable(JsonElement[] rows)
    {
        var keys = rows.Where(row => row.ValueKind == JsonValueKind.Object).SelectMany(row => row.EnumerateObject().Select(property => property.Name)).Distinct(StringComparer.Ordinal).Take(12).ToArray();
        var table = new StringBuilder("<table><thead><tr>");
        foreach (var key in keys) table.Append("<th>").Append(WebUtility.HtmlEncode(key)).Append("</th>");
        table.Append("</tr></thead><tbody>");
        foreach (var row in rows)
        {
            table.Append("<tr>");
            foreach (var key in keys) table.Append("<td>").Append(CellText(row.ValueKind == JsonValueKind.Object && row.TryGetProperty(key, out var value) ? Display(value) : string.Empty)).Append("</td>");
            table.Append("</tr>");
        }
        table.Append("</tbody></table>");
        return table.ToString();
    }

    /// <summary>
    /// A table cell's text as HTML. A name or path can be wider than the page, and a browser then pushes the columns
    /// behind it off the paper, so this marks where such text may continue on the next line.
    /// </summary>
    private static string CellText(string value)
    {
        const int longest = 30;
        var html = new StringBuilder(value.Length + 16);
        int start = 0, run = 0;
        for (var index = 0; index + 1 < value.Length; index++)
        {
            // A browser breaks after these by itself.
            if (char.IsWhiteSpace(value[index]) || value[index] == '-') { run = 0; continue; }
            run++;
            if (value[index] is not ('\\' or '/' or '_') && (run < longest || !(char.IsLetterOrDigit(value[index + 1]) || char.IsHighSurrogate(value[index + 1])))) continue;
            html.Append(WebUtility.HtmlEncode(value[start..(index + 1)])).Append("<wbr>");
            start = index + 1;
            run = 0;
        }
        return html.Append(WebUtility.HtmlEncode(value[start..])).ToString();
    }

    private static JsonElement[] Rows(JsonElement root) => root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToArray() : root.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array ? entries.EnumerateArray().ToArray() : [root];

    private static string MarkdownReport(JsonElement root)
    {
        var rows = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToArray() : root.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array ? entries.EnumerateArray().ToArray() : [root];
        var text = new StringBuilder();
        foreach (var row in rows) { text.AppendLine("## Item"); if (row.ValueKind == JsonValueKind.Object) foreach (var property in row.EnumerateObject()) text.Append("- **").Append(property.Name).Append(":** ").AppendLine(Display(property.Value)); else text.AppendLine(Display(row)); text.AppendLine(); }
        return text.ToString();
    }

    private static string Document(string? title, string body, bool heading = true) =>"<!doctype html><html><head><meta charset=\"utf-8\"><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; img-src data:; font-src data:\"><title>" + WebUtility.HtmlEncode(title) + "</title><style>@page{margin:18mm}body{font:14px Arial,sans-serif;color:#111}h1{font-size:24px}table{border-collapse:collapse;width:100%;font-size:11px}th,td{border:1px solid #999;padding:5px;text-align:left;vertical-align:top}th{background:#eee}pre{white-space:pre-wrap;word-break:break-word}</style></head><body>" + (heading && title is not null ? "<h1>" + WebUtility.HtmlEncode(title) + "</h1>" : "") + body + "</body></html>";
    private static string Display(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();

    private static Task<ProcessResult> RunApp(string path, IEnumerable<string> arguments, int seconds, CancellationToken token)
    {
        IEnumerable<string> prefix = path.EndsWith("KillerNotes.exe", StringComparison.OrdinalIgnoreCase) || path.EndsWith("Killendar.exe", StringComparison.OrdinalIgnoreCase) ? ["--cli"] : [];
        return ProcessRunner.RunAsync(path, prefix.Concat(arguments), TimeSpan.FromSeconds(seconds), 1_048_576, token);
    }

    private static async Task<ProcessResult> RunNotes(string notes, IEnumerable<string> arguments, CancellationToken token)
    {
        if (NotesContent.AvailabilityRefusal(notes) is { } unavailable) return new ProcessResult(1, "", unavailable, false);
        token.ThrowIfCancellationRequested();
        try { return await RunApp(notes, arguments, 40, token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        { return new ProcessResult(3, "", "KillerNotes outcome unknown. Check the requested note or output before retrying; the command may already have run.", false); }
    }

    private static bool IdOutput(JsonElement input, out int id, out string? output) { id = 0; output = null; return ObjectWith(input, "id", "output") && RequiredInteger(input, "id", 1, int.MaxValue, out id) && RequiredString(input, "output", 1024, out output) && NewPdf(output!); }
    private static bool ScanInput(JsonElement input, bool needsOutput, out string? target, out bool full, out int limit, out string? output, out string? group) { target = output = group = null; full = false; limit = 100; if (!ObjectWith(input, needsOutput ? ["target", "full", "limit", "timeout", "output"] : ["target", "full", "limit", "timeout", "group"])) return false; if (input.TryGetProperty("target", out var t) && (t.ValueKind != JsonValueKind.String || !ValidScanTarget(target = t.GetString()))) return false; if (input.TryGetProperty("full", out var f)) { if (f.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false; full = f.GetBoolean(); } if (!OptionalInteger(input, "limit", 1, 100, 100, out limit)) return false; if (needsOutput && (!RequiredString(input, "output", 1024, out output) || !NewPdf(output!))) return false; if (!needsOutput && input.TryGetProperty("group", out var g) && (g.ValueKind != JsonValueKind.String || (group = g.GetString())!.Length > 240)) return false; return true; }
    private static bool AgendaInput(JsonElement input, bool needsOutput, out string? date, out int days, out int limit, out string? output, out string? group) { date = output = group = null; days = 7; limit = 50; if (!ObjectWith(input, needsOutput ? ["date", "days", "limit", "output"] : ["date", "days", "limit", "group"]) || !RequiredString(input, "date", 10, out date) || !DateOnly.TryParseExact(date, "yyyy-MM-dd", out _)) return false; if (!OptionalInteger(input, "days", 1, 31, 7, out days) || !OptionalInteger(input, "limit", 1, 100, 50, out limit)) return false; if (needsOutput && (!RequiredString(input, "output", 1024, out output) || !NewPdf(output!))) return false; if (!needsOutput && input.TryGetProperty("group", out var g) && (g.ValueKind != JsonValueKind.String || (group = g.GetString())!.Length > 240)) return false; return true; }
    private static bool DirectoryInput(JsonElement input, bool needsOutput, out string? path, out int limit, out string? output, out string? group) { path = output = group = null; limit = 100; if (!ObjectWith(input, needsOutput ? ["path", "limit", "output"] : ["path", "limit", "group"]) || !RequiredString(input, "path", 1024, out path) || !Path.IsPathFullyQualified(path!) || !Directory.Exists(path) || !OptionalInteger(input, "limit", 1, 100, 100, out limit)) return false; if (needsOutput && (!RequiredString(input, "output", 1024, out output) || !NewPdf(output!))) return false; if (!needsOutput && input.TryGetProperty("group", out var g) && (g.ValueKind != JsonValueKind.String || (group = g.GetString())!.Length > 240)) return false; return true; }
    private static bool ValidScanTarget(string? value) { if (string.IsNullOrWhiteSpace(value) || value.Length > 43) return false; var parts = value.Split('/'); if (parts.Length is < 1 or > 2 || !IPAddress.TryParse(parts[0], out var address) || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false; return parts.Length == 1 || int.TryParse(parts[1], out var prefix) && prefix is >= 22 and <= 32; }
    // Match the KillerPDF adapter's input limit for files produced by larger workflows.
    private const long MaximumInputBytes = 512L * 1024 * 1024;
    private static string? TooLarge(JsonElement input, string name) { try { return RequiredString(input, name, 1024, out var path) && Path.IsPathFullyQualified(path!) && new FileInfo(path!) is { Exists: true } info && info.Length > MaximumInputBytes ? "The PDF is larger than the 512 MiB KillerPDF accepts" : null; } catch { return null; } }
    private static bool ExistingFile(JsonElement input, string name, string extension, out string? path) { path = null; if (!RequiredString(input, name, 1024, out path) || !Path.IsPathFullyQualified(path!) || !path!.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return false; try { var info = new FileInfo(path); return info.Exists && info.Length <= MaximumInputBytes; } catch { return false; } }
    private static bool NewPdf(string path) { try { return Path.IsPathFullyQualified(path) && path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.GetDirectoryName(path)) && !File.Exists(path) && !Directory.Exists(path); } catch { return false; } }
    private static string TempFolder() => Path.Combine(Path.GetTempPath(), "killermcp-integration-" + Guid.NewGuid().ToString("N"));
    private static string? Edge(IntegrationPdfOptions? options) => options?.WithoutEdge == true ? null : options?.EdgePath ?? FindEdge();
    private static string? FindEdge() => new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) }.Select(root => Path.Combine(root, "Microsoft", "Edge", "Application", "msedge.exe")).FirstOrDefault(File.Exists);
    private static async Task DeleteAsync(string path)
    {
        if (TemporaryLeases.TryRemove(path, out var lease)) lease.Dispose();
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                if (!Directory.Exists(path)) return;
                if (HasReparsePoint(path)) return;
                Directory.Delete(path, true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (elapsed.Elapsed >= TimeSpan.FromSeconds(3)) return;
            await Task.Delay(100).ConfigureAwait(false);
        }
    }

    private static bool HasReparsePoint(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return true;
        foreach (var entry in Directory.EnumerateFileSystemEntries(path))
        {
            var attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0) return true;
            if ((attributes & FileAttributes.Directory) != 0 && HasReparsePoint(entry)) return true;
        }
        return false;
    }

    // Exactly one of content and path is needed. The tool checks that itself, because some clients refuse a schema
    // that says so at its top level.
    private static JsonObject ContentPdfSchema() => Schema(new()
    {
        ["content"] = Text(1_000_000), ["path"] = PathValue("Absolute path to a local .html file of up to 10 MB, instead of content"),
        ["format"] = EnumWithDefault(["html", "text"], "html"), ["title"] = Text(240), ["heading"] = new JsonObject { ["type"] = "boolean" },
        ["styles"] = EnumWithDefault(["auto", "default", "none"], "auto"), ["author"] = Text(1024), ["subject"] = Text(1024), ["keywords"] = Text(1024),
        ["output"] = PathValue("New absolute PDF path"),
    }, "output");
    private static JsonObject IdOutputSchema() => Schema(new() { ["id"] = Integer(1, int.MaxValue), ["output"] = PathValue("New absolute PDF path") }, "id", "output");
    private static JsonObject ScanTimeoutValue()
    {
        var value = Integer(KillerScanAdapter.MinimumScanSeconds, KillerScanAdapter.MaximumScanSeconds);
        value["description"] = "Seconds the scan may take. Leave it out for 60 seconds up to a /24, 120 for a /23 and 180 for a /22.";
        return value;
    }
    private static JsonObject ScanHtmlSchema() => Schema(new() { ["target"] = Text(64), ["full"] = Boolean(false), ["limit"] = Integer(1, 100, 100), ["timeout"] = ScanTimeoutValue(), ["theme"] = EnumWithDefault(ReportThemes, ReportThemes[0]), ["output"] = PathValue("New absolute .html path") }, "output");
    private static JsonObject ScanOutputSchema() => Schema(new() { ["target"] = Text(64), ["full"] = Boolean(false), ["limit"] = Integer(1, 100, 100), ["timeout"] = ScanTimeoutValue(), ["output"] = PathValue("New absolute PDF path") }, "output");
    private static JsonObject ScanNoteSchema() => Schema(new() { ["target"] = Text(64), ["full"] = Boolean(false), ["limit"] = Integer(1, 100, 100), ["timeout"] = ScanTimeoutValue(), ["group"] = Text(240) });
    private static JsonObject AgendaOutputSchema() => Schema(new() { ["date"] = Text(10), ["days"] = Integer(1, 31, 7), ["limit"] = Integer(1, 100, 50), ["output"] = PathValue("New absolute PDF path") }, "date", "output");
    private static JsonObject AgendaNoteSchema() => Schema(new() { ["date"] = Text(10), ["days"] = Integer(1, 31, 7), ["limit"] = Integer(1, 100, 50), ["group"] = Text(240) }, "date");
    private static JsonObject DirectoryOutputSchema() => Schema(new() { ["path"] = PathValue("Existing absolute directory"), ["limit"] = Integer(1, 100, 100), ["output"] = PathValue("New absolute PDF path") }, "path", "output");
    private static JsonObject DirectoryNoteSchema() => Schema(new() { ["path"] = PathValue("Existing absolute directory"), ["limit"] = Integer(1, 100, 100), ["group"] = Text(240) }, "path");
    private static JsonObject PdfReportNoteSchema() => Schema(new() { ["path"] = PathValue("Existing absolute PDF path"), ["report"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(PdfReports.Select(item => JsonValue.Create(item.Name)).ToArray()) }, ["title"] = Text(240), ["group"] = Text(240) }, "path", "report");
    private static JsonObject NotesPdfSchema() => Schema(new() { ["ids"] = new JsonObject { ["type"] = "array", ["items"] = Integer(1, int.MaxValue), ["minItems"] = 1, ["maxItems"] = 50 }, ["output"] = PathValue("New absolute PDF path") }, "ids", "output");
    private static JsonObject PdfTextNoteSchema() => Schema(new() { ["path"] = PathValue("Existing absolute PDF path"), ["pages"] = Text(200), ["title"] = Text(240), ["group"] = Text(240) }, "path");
    private static JsonObject PdfNotesSchema() => Schema(new() { ["path"] = PathValue("Existing absolute PDF path"), ["pages"] = Text(200), ["dpi"] = Integer(72, 600, 150), ["group"] = Text(240) }, "path");
    [System.Text.RegularExpressions.GeneratedRegex("^[0-9]+(?:-[0-9]+)?(?:,[0-9]+(?:-[0-9]+)?)*\\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)] private static partial System.Text.RegularExpressions.Regex PageList();
}
