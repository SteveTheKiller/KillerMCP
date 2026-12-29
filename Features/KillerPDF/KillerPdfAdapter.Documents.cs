using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static KillerMCP.AdapterHelpers;

namespace KillerMCP;

// The KillerPDF 1.9 document commands: page tools, Document tools reports and edits, redaction,
// protection, export, forms, macros, signing and scanning. Each tool appears only when the
// installed KillerPDF lists its command in --help.
public static partial class KillerPdfAdapter
{
    private static readonly string[] OfficeOutputs = [".docx", ".xlsx", ".pptx", ".html", ".md", ".txt", ".json", ".epub"];
    private static readonly string[] FormDataOutputs = [".fdf", ".xfdf", ".json"];
    private static readonly string[] OfficeInputs = [".docx", ".xlsx", ".doc", ".xls"];
    private static readonly string[] BookInputs = [".epub", ".djvu", ".djv"];
    private static readonly string[] BookLayoutInputs = ["paper", "width", "height", "margin"];

    private static IEnumerable<Operation> DocumentOperations()
    {
        // ---- Pages and output -----------------------------------------------------------------
        yield return FileOperation(ToolSafety.Additive, "killerpdf_optimize", "--optimize <in.pdf>", "Reduce a local PDF's file size into a new PDF, optionally removing named content and downsampling images drawn above a resolution. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["strip"] = Text(256, "^[a-z]+(?:,[a-z]+)*$", "Comma-separated content to remove: metadata, attachments, javascript, comments, thumbnails, bookmarks, forms, xfa, openaction, layers"), ["imageDpi"] = Integer(36, 1200), ["jpegQuality"] = Integer(1, 100), ["invalidateSignatures"] = Boolean(false) }, "path", "output"),
            (input, output) => Options(["--optimize", String(input, "path"), output], input, ("strip", "--strip"), ("imageDpi", "--images"), ("jpegQuality", "--jpeg-quality"), ("invalidateSignatures", "--invalidate-signatures")), 300);
        yield return FileOperation(ToolSafety.Additive, "killerpdf_number_pages", "--number-pages <in.pdf>", "Add page numbers or a header or footer template to a local PDF into a new PDF. Template tokens: {page} {pages} {label} {filename} {title} {author} {date}. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["template"] = Text(256), ["pages"] = PageRange(), ["edge"] = Choice("header", "footer"), ["align"] = Choice("left", "center", "right"), ["numberFormat"] = Choice("decimal", "upper-roman", "lower-roman", "upper-letters", "lower-letters"), ["fontSize"] = Range(4, 144) }, "path", "output"),
            (input, output) => Options(["--number-pages", String(input, "path"), output], input, ("template", "--template"), ("pages", "--pages"), ("edge", "--edge"), ("align", "--align"), ("numberFormat", "--number-format"), ("fontSize", "--font-size")));
        yield return new Operation("--bates <outDir>", OutputKind.Directory, new RuntimeTool(ToolSafety.Additive, "killerpdf_bates", "Stamp one continuous Bates number sequence across local PDFs, writing the stamped copies into a new folder. Never changes the sources.",
            Schema(new JsonObject { ["inputs"] = ListOf(PdfPath(), 1, 50), ["outputFolder"] = NewFolder(), ["start"] = Integer(0, 999999999), ["digits"] = Integer(1, 12), ["prefix"] = Text(64), ["suffix"] = Text(64), ["edge"] = Choice("header", "footer"), ["align"] = Choice("left", "center", "right"), ["fontSize"] = Range(4, 144) }, "inputs", "outputFolder")),
            (input, output) => Options(["--bates", output, .. Strings(input, "inputs")], input, ("start", "--start"), ("digits", "--digits"), ("prefix", "--prefix"), ("suffix", "--suffix"), ("edge", "--edge"), ("align", "--align"), ("fontSize", "--font-size")), 300)
            with { InputExtensions = [], ExtraFiles = ["inputs"] };
        yield return FileOperation(ToolSafety.Additive, "killerpdf_booklet", "--booklet <in.pdf>", "Impose a local PDF as a two-up saddle-stitch booklet in a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["sheet"] = Sheet(), ["margin"] = Points(720), ["gutter"] = Points(720), ["creep"] = Points(72), ["binding"] = Choice("long", "short"), ["marks"] = Boolean(false) }, "path", "output"),
            (input, output) => Options(["--booklet", String(input, "path"), output], input, ("sheet", "--sheet"), ("margin", "--margin"), ("gutter", "--gutter"), ("creep", "--creep"), ("binding", "--binding"), ("marks", "--marks")));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_nup", "--nup <in.pdf>", "Place several pages of a local PDF on each sheet of a new PDF, such as a 2x2 grid. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["grid"] = Text(5, "^[0-9]{1,2}x[0-9]{1,2}$", "Columns by rows, such as 2x2"), ["sheet"] = Sheet(), ["margin"] = Points(720), ["gutter"] = Points(720), ["marks"] = Boolean(false) }, "path", "output", "grid"),
            (input, output) => Options(["--nup", String(input, "path"), output], input, ("grid", "--grid"), ("sheet", "--sheet"), ("margin", "--margin"), ("gutter", "--gutter"), ("marks", "--marks")));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_auto_bookmarks", "--auto-bookmarks <in.pdf>", "Build bookmarks from the detected headings of a local PDF into a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["minSize"] = Range(0, 200), ["depth"] = Integer(1, 6), ["pattern"] = Text(256, null, "Regular expression a heading must match") }, "path", "output"),
            (input, output) => Options(["--auto-bookmarks", String(input, "path"), output], input, ("minSize", "--min-size"), ("depth", "--depth"), ("pattern", "--pattern")));
        yield return FileOperation(ToolSafety.AdditiveOpenWorld, "killerpdf_scan_to_text", "--scan-to-text <in.pdf>", "Replace the words on scanned pages of a local PDF with real text in the closest matching typeface, in a new PDF. reviewFolder receives each converted word as scanned beside it as text (p<page>-w<word>.png, least certain first in review.json); keepScanned lists page:word ids from a review to keep as scanned. A language model may be downloaded on first use. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["language"] = Language(), ["reviewFolder"] = NewFolder(), ["keepScanned"] = ListOf(Text(16, "^[0-9]+:[0-9]+$", "page:word, such as 3:17"), 1, 10000), ["password"] = Password() }, "path", "output"),
            (input, output) => KeepScanned(Options(["--scan-to-text", String(input, "path"), output, "--lang", OptionalString(input, "language", "eng")], input, ("reviewFolder", "--review"), ("password", PasswordOption)), input, output), 900)
            with { NewFolders = ["reviewFolder"] };
        yield return FileOperation(ToolSafety.Additive, "killerpdf_reverse_pages", "--reverse-pages <in.pdf>", "Reverse the order of all or the selected pages of a local PDF into a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["pages"] = PageRange() }, "path", "output"),
            (input, output) => Options(["--reverse-pages", String(input, "path"), output], input, ("pages", "--pages")));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_set_metadata", "--set-metadata <in.pdf>", "Change a local PDF's title, author, subject, keywords, creator or producer into a new PDF. An empty value removes that field, and fields not supplied stay as they are, except that KillerPDF names itself as the producer. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["title"] = Field("Document title"), ["author"] = Field("Document author"), ["subject"] = Field("Document subject"), ["keywords"] = Field("Document keywords"), ["creator"] = Field("Creating application"), ["producer"] = Field("Application that wrote the PDF. KillerPDF when omitted.") }, "path", "output"),
            (input, output) => [.. new[] { "--set-metadata", String(input, "path"), output }, .. new[] { "title", "author", "subject", "keywords", "creator", "producer" }.Where(name => input.TryGetProperty(name, out _)).SelectMany(name => new[] { "--" + name, String(input, name) })]);
        yield return FileOperation(ToolSafety.Additive, "killerpdf_set_bookmarks", "--set-bookmarks <in.pdf>", "Import bookmarks from a bookmark data file into a new PDF, adding to or replacing the existing ones. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["bookmarks"] = Text(1024, null, "Absolute path to a JSON file such as {\"schemaVersion\": 1, \"bookmarks\": [{\"title\": \"Cover\", \"pageIndex\": 0, \"children\": []}]}. pageIndex 0 is the first page, and children holds bookmarks of the same shape."), ["replace"] = Boolean(false) }, "path", "output", "bookmarks"),
            (input, output) => Options(["--set-bookmarks", String(input, "path"), output, String(input, "bookmarks")], input, ("replace", "--replace")))
            with { ExtraFiles = ["bookmarks"] };
        yield return FileOperation(ToolSafety.Additive, "killerpdf_add_comment", "--add-comment <in.pdf>", "Add a note comment to one page of a local PDF, into a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["page"] = Integer(1, 100000), ["text"] = Text(4096, null, "Comment text"), ["x"] = new JsonObject { ["type"] = "number" }, ["y"] = new JsonObject { ["type"] = "number" }, ["author"] = Text(256, null, "Comment author") }, "path", "output", "page", "text"),
            (input, output) => Options(["--add-comment", String(input, "path"), output], input, ("page", "--page"), ("text", "--text"), ("x", "--x"), ("y", "--y"), ("author", "--author")));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_delete_comments", "--delete-comments <in.pdf>", "Delete the comments on all or the selected pages of a local PDF, into a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["pages"] = PageRange() }, "path", "output"),
            (input, output) => Options(["--delete-comments", String(input, "path"), output], input, ("pages", "--pages")));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_crop", "--crop <in.pdf>", "Crop or resize all or the selected pages of a local PDF into a new PDF, or clear a crop. Boxes are x,y,width,height in PDF points. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["box"] = Text(128, "^-?[0-9.]+,-?[0-9.]+,[0-9.]+,[0-9.]+$", "The part to keep as x,y,width,height in PDF points: its left and bottom edge, measured from the page's lower left corner, then its size"), ["pages"] = PageRange(), ["resize"] = Boolean(false), ["clear"] = Boolean(false) }, "path", "output"),
            (input, output) => Options(["--crop", String(input, "path"), output], input, ("box", "--box"), ("pages", "--pages"), ("resize", "--media"), ("clear", "--clear")));
        yield return FileOperation(ToolSafety.AdditiveOpenWorld, "killerpdf_fix_orientation", "--fix-orientation <in.pdf>", "Turn the pages of a local PDF to read upright, reading scans with OCR, into a new PDF. A language model may be downloaded on first use. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["pages"] = PageRange(), ["language"] = Language(), ["password"] = Password() }, "path", "output"),
            (input, output) => Append(Options(["--fix-orientation", String(input, "path"), output, "--lang", OptionalString(input, "language", "eng")], input, ("pages", "--pages")), input, "password", PasswordOption), 600);
        yield return FileOperation(ToolSafety.Additive, "killerpdf_straighten", "--straighten <in.pdf>", "Level tilted scanned pages that have no text layer in a local PDF, into a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["pages"] = PageRange(), ["password"] = Password() }, "path", "output"),
            (input, output) => Append(Options(["--straighten", String(input, "path"), output], input, ("pages", "--pages")), input, "password", PasswordOption), 300);
        yield return FileOperation(ToolSafety.Additive, "killerpdf_divide_spreads", "--divide-spreads <in.pdf>", "Split scanned two-page spreads of a local PDF into separate pages in reading order, in a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["pages"] = PageRange(), ["direction"] = Choice("vertical", "horizontal"), ["splitAt"] = new JsonObject { ["type"] = "number", ["minimum"] = 0.1, ["maximum"] = 0.9, ["description"] = "Where the split falls across the page, 0.5 for the middle" } }, "path", "output"),
            (input, output) => Options(["--divide-spreads", String(input, "path"), output], input, ("pages", "--pages"), ("direction", "--direction"), ("splitAt", "--position")));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_rasterize_region", "--rasterize-region <in.pdf>", "Turn one box of a page of a local PDF into an image, in a new PDF. The box is left,bottom,right,top in points on the unrotated page. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["page"] = Integer(1, 100000), ["box"] = Text(80, "^-?[0-9]+(?:\\.[0-9]+)?(?:,-?[0-9]+(?:\\.[0-9]+)?){3}$", "The region as left,bottom,right,top in PDF points: its four edges on the unrotated page, not a width and height"), ["dpi"] = Integer(36, 1200, 300) }, "path", "output", "page", "box"),
            (input, output) => ["--rasterize-region", String(input, "path"), Number(input, "page"), String(input, "box"), output, "--dpi", Number(input, "dpi", 300)]);

        // ---- Document tools reports -------------------------------------------------------------
        yield return ReportOperation(ToolSafety.ReadOnly, "killerpdf_print_production", "--print-production <in.pdf>", "Report the page boxes, inks and output intents of a local PDF without changing it.");
        yield return ReportOperation(ToolSafety.ReadOnly, "killerpdf_signatures", "--signatures <in.pdf>", "Report each digital signature in a local PDF: signer, signing time, certificate trust, timestamp, and whether the document changed after signing. Changes nothing.");
        yield return ReportOperation(ToolSafety.ReadOnly, "killerpdf_layers", "--layers <in.pdf>", "List the layers of a local PDF with their visibility and locks without changing it.");
        yield return ReportOperation(ToolSafety.ReadOnly, "killerpdf_portfolio", "--portfolio <in.pdf>", "Report a local PDF portfolio's presentation, fields and folders without changing it.");
        yield return ReportOperation(ToolSafety.ReadOnly, "killerpdf_comments", "--comments <in.pdf>", "List the review comments in a local PDF and their replies without changing it.");
        yield return ReportOperation(ToolSafety.ReadOnly, "killerpdf_navigation_audit", "--navigation-audit <in.pdf>", "Check the links, bookmarks and destinations of a local PDF for unsafe or broken targets without changing it.");
        yield return ReportOperation(ToolSafety.ReadOnly, "killerpdf_measurements", "--measurements <in.pdf>", "Report the distance, perimeter, area and angle measurements saved in a local PDF without changing it.");
        yield return ReportOperation(ToolSafety.ReadOnly, "killerpdf_separations", "--separations <in.pdf>", "List the process and spot inks used on each page of a local PDF without changing it.");
        yield return DirectoryOperation(ToolSafety.Additive, "killerpdf_render_separations", "--separations <in.pdf>", "Write each page's ink plates of a local PDF as images into a new folder. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["outputFolder"] = NewFolder(), ["pages"] = PageRange(), ["dpi"] = Integer(36, 1200, 150), ["password"] = Password() }, "path", "outputFolder"),
            (input, output) => Append(Options(["--separations", String(input, "path"), output, "--dpi", Number(input, "dpi", 150)], input, ("pages", "--pages")), input, "password", PasswordOption), 600);
        yield return new Operation("--compare-structure <original.pdf>", OutputKind.Report, new RuntimeTool(ToolSafety.ReadOnly, "killerpdf_compare_structure", "Compare what the pages of two local PDFs draw, their resources and their page size, and report what changed. It does not compare page rotation, comments, form fields, bookmarks or document properties. Changes neither file.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["changed"] = PdfPath() }, "path", "changed")),
            (input, _) => ["--compare-structure", String(input, "path"), String(input, "changed"), "--json"], 120)
            with { ExtraFiles = ["changed"], SuccessCodes = [0, 3] };
        yield return ReportOperation(ToolSafety.ReadOnly, "killerpdf_list_attachments", "--attachments <in.pdf>", "List the files embedded in a local PDF without changing it.");
        yield return DirectoryOperation(ToolSafety.Additive, "killerpdf_extract_attachments", "--attachments <in.pdf>", "Extract the files embedded in a local PDF into a new folder. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["outputFolder"] = NewFolder(), ["password"] = Password() }, "path", "outputFolder"),
            (input, output) => Append(["--attachments", String(input, "path"), output], input, "password", PasswordOption));
        yield return ReportOperation(ToolSafety.ReadOnly, "killerpdf_recognize_fields", "--recognize-fields <in.pdf>", "Find the places on a local PDF that look like form fields, such as text boxes and check boxes, without changing it.");

        // ---- Document tools edits ---------------------------------------------------------------
        yield return FileOperation(ToolSafety.Additive, "killerpdf_add_form_fields", "--recognize-fields <in.pdf>", "Add the text fields and check boxes recognized on a local PDF as fillable form fields, in a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["password"] = Password() }, "path", "output"),
            (input, output) => Append(["--recognize-fields", String(input, "path"), output], input, "password", PasswordOption));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_set_layer", "--set-layer <in.pdf>", "Rename a layer of a local PDF or change its saved visibility or lock, in a new PDF. Name the layer, or #object for its object number. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["layer"] = Positional(256), ["name"] = Text(256), ["visible"] = Switch(), ["locked"] = Switch() }, "path", "output", "layer"),
            (input, output) => OnOff(Options(["--set-layer", String(input, "path"), output, String(input, "layer")], input, ("name", "--name")), input, ("visible", "--visible"), ("locked", "--locked")));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_portfolio_view", "--portfolio-view <in.pdf>", "Set how a local PDF portfolio opens, as details, tiles or hidden with an initial attachment, or clear its portfolio settings, in a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["view"] = Choice("details", "tile", "hidden"), ["initial"] = Text(256), ["clear"] = Boolean(false) }, "path", "output"),
            (input, output) => Flag(input, "clear") ? ["--portfolio-view", String(input, "path"), output, "--clear"]
                : Options(["--portfolio-view", String(input, "path"), output], input, ("view", "--view"), ("initial", "--initial")));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_add_attachment", "--add-attachment <in.pdf>", "Embed local files in a local PDF, in a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["files"] = ListOf(FilePath("Absolute path to a local file to embed"), 1, 16), ["description"] = Text(1024), ["relationship"] = Relationship() }, "path", "output", "files"),
            (input, output) => Options(["--add-attachment", String(input, "path"), output, .. Strings(input, "files")], input, ("description", "--description"), ("relationship", "--relationship")))
            with { ExtraFiles = ["files"] };
        yield return FileOperation(ToolSafety.Additive, "killerpdf_edit_attachment", "--edit-attachment <in.pdf>", "Rename, describe, retype or remove one embedded file of a local PDF, in a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["name"] = Positional(256), ["rename"] = Text(256), ["description"] = Text(1024), ["mime"] = Text(128, "^[A-Za-z0-9_.+-]+/[A-Za-z0-9_.+-]+$", "MIME type such as text/csv"), ["relationship"] = Relationship(), ["remove"] = Boolean(false) }, "path", "output", "name"),
            (input, output) => Options(["--edit-attachment", String(input, "path"), output, String(input, "name")], input, ("rename", "--rename"), ("description", "--description"), ("mime", "--mime"), ("relationship", "--relationship"), ("remove", "--remove")));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_repair_links", "--repair-links <in.pdf>", "Remove unsafe links, broken links, or both (the default) from a local PDF, in a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["unsafe"] = Boolean(false), ["unresolved"] = Boolean(false) }, "path", "output"),
            (input, output) => Options(["--repair-links", String(input, "path"), output], input, ("unsafe", "--unsafe"), ("unresolved", "--unresolved")));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_table_of_contents", "--toc <in.pdf>", "Insert clickable table-of-contents pages built from the bookmarks of a local PDF, in a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["title"] = Text(256), ["depth"] = Integer(1, 6) }, "path", "output"),
            (input, output) => Options(["--toc", String(input, "path"), output], input, ("title", "--title"), ("depth", "--depth")));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_page_labels", "--page-labels <in.pdf>", "Set the page-label ranges of a local PDF, such as 1:lower-roman,5:decimal or 40:decimal:A-:1, in a new PDF. Styles: decimal, upper-roman, lower-roman, upper-letters, lower-letters, none. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["ranges"] = Text(1024, "^[0-9]+:[a-z-]+(?::[^:,]*(?::[0-9]+)?)?(?:,[0-9]+:[a-z-]+(?::[^:,]*(?::[0-9]+)?)?)*$", "page:style[:prefix[:start]], comma separated") }, "path", "output", "ranges"),
            (input, output) => ["--page-labels", String(input, "path"), output, String(input, "ranges")]);
        yield return FileOperation(ToolSafety.Additive, "killerpdf_initial_view", "--initial-view <in.pdf>", "Set how a local PDF opens: page, zoom, layout, side panel and window options, in a new PDF. Never changes the source.",
            Schema(new JsonObject
            {
                ["path"] = PdfPath(), ["output"] = NewPdf(), ["page"] = Integer(1, 100000),
                ["zoom"] = Text(10, "^(?:fit-page|fit-width|fit-height|actual|[0-9]{1,4})$", "fit-page, fit-width, fit-height, actual, or a percent"),
                ["layout"] = Choice("default", "single", "one-column", "two-column-left", "two-column-right", "two-page-left", "two-page-right"),
                ["panel"] = Choice("default", "none", "outlines", "thumbnails", "layers", "attachments", "full-screen"),
                ["hideToolbar"] = Switch(), ["hideMenu"] = Switch(), ["hideWindowUi"] = Switch(),
                ["fitWindow"] = Switch(), ["centerWindow"] = Switch(), ["showTitle"] = Switch(),
            }, "path", "output"),
            (input, output) => OnOff(Options(["--initial-view", String(input, "path"), output], input, ("page", "--page"), ("zoom", "--zoom"), ("layout", "--layout"), ("panel", "--panel")),
                input, ("hideToolbar", "--hide-toolbar"), ("hideMenu", "--hide-menu"), ("hideWindowUi", "--hide-window-ui"), ("fitWindow", "--fit-window"), ("centerWindow", "--center-window"), ("showTitle", "--show-title")));

        // ---- Redaction, protection, export and editing ------------------------------------------
        yield return FileOperation(ToolSafety.Additive, "killerpdf_redact", "--redact <in.pdf>", "Redact phrases, regex matches, common identifiers, whole pages or saved marks in a new PDF. If any affected page requires rasterization and rasterize is false, the call fails with no output. Hidden information (comments, attachments, forms, layers, scripts, links, bookmarks) is removed unless sanitize narrows it or keepHidden is true. KillerPDF checks whether text collected from search matches survives elsewhere. Whole-page selections and saved marks are verified geometrically and do not supply words for that search. Never changes the source.",
            Schema(new JsonObject
            {
                ["path"] = PdfPath(), ["output"] = NewPdf(), ["text"] = Text(512), ["terms"] = ListOf(Text(512), 1, 500), ["regex"] = Text(512),
                ["find"] = ListOf(Choice("email", "phone", "ssn", "card", "iban"), 1, 5), ["wholePages"] = PageRange(), ["marked"] = Boolean(false),
                ["matchCase"] = Boolean(false), ["fill"] = Text(32, "^(?:#?[0-9A-Fa-f]{6}|[A-Za-z]+)$", "Fill color such as #000000 or white"),
                ["overlay"] = Text(256, null, "Text drawn in each redacted area, such as a redaction code"), ["rasterize"] = Boolean(false),
                ["sanitize"] = Text(128, "^(?:all|[a-z]+(?:,[a-z]+)*)$", "Hidden information to remove: all (the default), or any of comments, attachments, forms, layers, scripts, links, bookmarks"),
                ["keepHidden"] = Boolean(false), ["allowMissing"] = Missing(),
            }, "path", "output"),
            (input, output) => Terms(Options(["--redact", String(input, "path"), output], input, ("text", "--text"), ("regex", "--regex"), ("wholePages", "--whole-pages"), ("marked", "--marked"), ("matchCase", "--match-case"), ("fill", "--fill"), ("overlay", "--overlay"), ("rasterize", "--rasterize"), ("sanitize", "--sanitize"), ("keepHidden", "--no-sanitize"), ("allowMissing", "--allow-missing"))
                .Concat(Joined(input, "find", "--find")).ToList(), input, output), 600);
        yield return Action(ToolSafety.ReadOnly, "killerpdf_preview_redaction", "--redact <in.pdf>", "List what killerpdf_redact would black out in a local PDF, by page, for the same phrases, regex, common identifiers, whole pages or saved marks. The matched text is part of the answer. Writes nothing.",
            Schema(new JsonObject
            {
                ["path"] = PdfPath(), ["text"] = Text(512), ["terms"] = ListOf(Text(512), 1, 500), ["regex"] = Text(512),
                ["find"] = ListOf(Choice("email", "phone", "ssn", "card", "iban"), 1, 5), ["wholePages"] = PageRange(), ["marked"] = Boolean(false), ["matchCase"] = Boolean(false),
            }, "path"), _ => [], 600) with
            {
                NeedsFolder = true,
                Arguments = (input, output) => Terms(Options(["--redact", String(input, "path"), output, "--dry-run"], input, ("text", "--text"), ("regex", "--regex"), ("wholePages", "--whole-pages"), ("marked", "--marked"), ("matchCase", "--match-case"))
                    .Concat(Joined(input, "find", "--find")).ToList(), input, output),
            };
        yield return FileOperation(ToolSafety.Additive, "killerpdf_protect", "--protect <in.pdf>", "Write an AES-256 encrypted copy of a local PDF protected by passwords with print, copy and edit permissions, or for certificate recipients. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["userPassword"] = Password("New password needed to open the copy"), ["ownerPassword"] = Password("New password needed to change the copy's permissions"), ["allow"] = ListOf(Choice("print", "copy", "edit"), 0, 3), ["recipients"] = ListOf(FilePath("Absolute path to a recipient certificate (.cer)", "^[^,]+$"), 1, 16), ["invalidateSignatures"] = Boolean(false) }, "path", "output"),
            (input, output) => Options(["--protect", String(input, "path"), output], input, ("userPassword", UserPasswordOption), ("ownerPassword", OwnerPasswordOption), ("invalidateSignatures", "--invalidate-signatures"))
                .Concat(Joined(input, "allow", "--allow")).Concat(Joined(input, "recipients", "--recipients")).ToList())
            with { ExtraFiles = ["recipients"] };
        yield return FileOperation(ToolSafety.Additive, "killerpdf_export", "--export <in.pdf>", "Export a local PDF to Word, Excel, PowerPoint, HTML, Markdown, plain text, JSON or a reflowable EPUB 3 book, chosen by the output extension. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewFile("Absolute path for a new .docx, .xlsx, .pptx, .html, .md, .txt, .json or .epub file"), ["pages"] = PageRange(), ["password"] = Password() }, "path", "output"),
            (input, output) => Options(["--export", String(input, "path"), output, "--report"], input, ("pages", "--pages"), ("password", PasswordOption)), 600)
            with { OutputExtensions = OfficeOutputs };
        yield return FileOperation(ToolSafety.Additive, "killerpdf_convert_office", "--convert-office <in.docx", "Convert a local Word or Excel file to a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = FilePath("Absolute path to a local .docx, .xlsx, .doc or .xls file"), ["output"] = NewPdf() }, "path", "output"),
            (input, output) => ["--convert-office", String(input, "path"), output], 300)
            with { InputExtensions = OfficeInputs };
        yield return FileOperation(ToolSafety.Additive, "killerpdf_convert_book", "--convert-book <in.epub", "Convert a local EPUB or DjVu book to a new PDF. For EPUB, set the page size with paper (A4 when omitted) or with width and height in millimeters, and the margin in millimeters; DjVu keeps its own pages and takes none of these. Book conversion of both formats is still in development in KillerPDF, and it reports any chapters or text it left out. Never changes the source.",
            BookSchema(), (input, output) => Options(["--convert-book", String(input, "path"), output], input, ("paper", "--paper"), ("width", "--width"), ("height", "--height"), ("margin", "--margin")), 600)
            with { InputExtensions = BookInputs };
        yield return DirectoryOperation(ToolSafety.Additive, "killerpdf_data_merge", "--data-merge <template.pdf>", "Fill one copy of a local PDF form per record of a CSV, JSON or XLSX file, writing the copies into a new folder. Never changes the sources.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["data"] = FilePath("Absolute path to a local .csv, .json or .xlsx file"), ["outputFolder"] = NewFolder(), ["name"] = Text(256, null, "File name template for each copy"), ["flatten"] = Boolean(false) }, "path", "data", "outputFolder"),
            (input, output) => Options(["--data-merge", String(input, "path"), String(input, "data"), output], input, ("name", "--name"), ("flatten", "--flatten")), 600)
            with { ExtraFiles = ["data"] };
        yield return FileOperation(ToolSafety.Additive, "killerpdf_replace_text", "--replace-text <in.pdf>", "Rewrite the lines of a local PDF that contain a phrase, replacing it in the line's own font, in a new PDF. Lines that cannot be rewritten are reported. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["find"] = Positional(512), ["replace"] = Positional(512, 0), ["matchCase"] = Boolean(false), ["wholeWord"] = Boolean(false) }, "path", "output", "find", "replace"),
            (input, output) => Options(["--replace-text", String(input, "path"), output, String(input, "find"), String(input, "replace")], input, ("matchCase", "--match-case"), ("wholeWord", "--whole-word")));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_export_form_data", "--export-form-data <in.pdf>", "Export the form field values of a local PDF to a new FDF, XFDF or JSON file, chosen by the output extension. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewFile("Absolute path for a new .fdf, .xfdf or .json file"), ["noComments"] = Boolean(false) }, "path", "output"),
            (input, output) => Options(["--export-form-data", String(input, "path"), output], input, ("noComments", "--no-comments")))
            with { OutputExtensions = FormDataOutputs };
        yield return FileOperation(ToolSafety.Additive, "killerpdf_import_form_data", "--import-form-data <in.pdf>", "Fill the form fields of a local PDF from a local FDF, XFDF, JSON or CSV file, in a new PDF. Never changes the sources.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["data"] = FilePath("Absolute path to a local .fdf, .xfdf, .json or .csv file. A .csv has a row of field names and one row of values. A .json looks like {\"Fields\":[{\"Name\":\"City\",\"Values\":[\"Rome\"]}]}, as killerpdf_export_form_data writes it"), ["output"] = NewPdf(), ["flatten"] = Boolean(false) }, "path", "data", "output"),
            (input, output) => Options(["--import-form-data", String(input, "path"), String(input, "data"), output], input, ("flatten", "--flatten")))
            with { ExtraFiles = ["data"], DataExtensions = [".fdf", ".xfdf", ".json", ".csv"] };
        yield return FileOperation(ToolSafety.Additive, "killerpdf_xfa_to_acroform", "--xfa-to-acroform <in.pdf>", "Convert the XFA form of a local PDF to standard form fields, in a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf(), ["flatten"] = Boolean(false) }, "path", "output"),
            (input, output) => Options(["--xfa-to-acroform", String(input, "path"), output], input, ("flatten", "--flatten")));
        yield return FileOperation(ToolSafety.Additive, "killerpdf_flatten_forms", "--flatten-forms <in.pdf>", "Turn the form fields of a local PDF into page content while the rest stays text and vectors, in a new PDF. Never changes the source.",
            Schema(new JsonObject { ["path"] = PdfPath(), ["output"] = NewPdf() }, "path", "output"),
            (input, output) => ["--flatten-forms", String(input, "path"), output]);

        // ---- Macros, signing and scanning -------------------------------------------------------
        yield return FileOperation(ToolSafety.AdditiveOpenWorld, "killerpdf_run_macro", "--macro <in.pdf>", "Run a KillerPDF macro on a local PDF into a new PDF: a saved macro by name, an exported macro file, or starter:archival, starter:sharing, starter:scanning or starter:privacy. Redact steps remove text and terms and the saved redaction marks. Never changes the source.",
            Schema(new JsonObject
            {
                ["path"] = PdfPath(), ["output"] = NewPdf(),
                ["macro"] = Text(128, "^(?:starter:(?:archival|sharing|scanning|privacy)|(?!--)[^\\\\/:*?\"<>|]+)$", "A saved macro's name, or starter:archival, starter:sharing, starter:scanning or starter:privacy"),
                ["macroFile"] = FilePath("Absolute path to an exported macro .json file", "\\.[Jj][Ss][Oo][Nn]$"),
                ["data"] = FilePath("Absolute path to a local .csv, .json or .xlsx file of records, for a macro with a data merge step", "\\.(?:[Cc][Ss][Vv]|[Jj][Ss][Oo][Nn]|[Xx][Ll][Ss][Xx])$"),
                ["language"] = Language(), ["text"] = Text(512), ["terms"] = ListOf(Text(512), 1, 500), ["rasterize"] = Boolean(false), ["allowMissing"] = Missing(), ["password"] = Password(),
            }, "path", "output"),
            (input, output) => Terms(Options(["--macro", String(input, "path"), input.TryGetProperty("macroFile", out var file) ? file.GetString()! : OptionalString(input, "macro", "starter:sharing"), output, "--lang", OptionalString(input, "language", "eng")],
                input, ("data", "--data"), ("text", "--text"), ("rasterize", "--rasterize"), ("allowMissing", "--allow-missing"), ("password", PasswordOption)), input, output), 900)
            with { ExtraFiles = ["macroFile", "data"] };
        yield return Action(ToolSafety.ReadOnly, "killerpdf_list_macros", "--macro <in.pdf>", "List the saved KillerPDF macros and the starter macros with their steps.",
            Schema(new JsonObject()), _ => ["--macro", "--list"]) with { InputExtensions = [] };
        // A signature puts the user's identity on a document, so it counts as destructive even though the source stays.
        yield return FileOperation(ToolSafety.DestructiveOpenWorld, "killerpdf_sign", "--sign <in.pdf>", "Digitally sign a local PDF into a new PDF with a .pfx certificate file or a certificate from the Windows personal store, optionally with a trusted timestamp from a timestamp server and a visible signature. The user approves each signature in a KillerMCP window first. Never changes the source.",
            SignatureSchema(new JsonObject
            {
                ["path"] = PdfPath(), ["output"] = NewPdf(), ["pfx"] = FilePath("Absolute path to a .pfx or .p12 certificate file"), ["pfxPassword"] = Password("Password of the certificate file"),
                ["certificate"] = Text(256, null, "Thumbprint or name of a signing certificate in the Windows personal store"),
                ["reason"] = Text(256), ["location"] = Text(256), ["contact"] = Text(256), ["timestamp"] = Boolean(false),
                ["timestampServer"] = Text(512, "^https://[!-~]+$", "RFC 3161 timestamp server https address on a public host name in ASCII, with an international host name in its xn-- form. KillerPDF sends the signature hash to this server."),
                ["appearancePage"] = Integer(1, 100000), ["appearanceCorner"] = Choice("bottom-left", "bottom-right", "top-left", "top-right"),
                ["appearanceText"] = Text(1024, null, "Visible signature text; {name}, {date}, {reason} and {location} are filled in"),
                ["width"] = Range(72, 14400), ["height"] = Range(36, 14400), ["fontSize"] = Range(6, 72),
            }),
            (input, output) => SignArguments(input, output), 120)
            with { ExtraFiles = ["pfx"] };
        yield return new Operation("--scan <out.pdf>", OutputKind.File, new RuntimeTool(ToolSafety.AdditiveOpenWorld, "killerpdf_scan", "Scan pages from a scanner connected to this computer into a new local PDF. Uses the named scanner, or the last one used, or the first found.",
            Schema(new JsonObject { ["output"] = NewPdf(), ["scanner"] = Text(256), ["showSettings"] = Boolean(false) }, "output")),
            (input, output) => Options(["--scan", output], input, ("scanner", "--scanner"), ("showSettings", "--show-settings")), 900)
            with { InputExtensions = [] };
        yield return Action(ToolSafety.ReadOnly, "killerpdf_list_scanners", "--scan <out.pdf>", "List the scanners KillerPDF can scan with, TWAIN ones on Windows.",
            Schema(new JsonObject()), _ => ["--scan", "--list"], 60) with { InputExtensions = [] };
        yield return new Operation("--merge <out.pdf>", OutputKind.File, new RuntimeTool(ToolSafety.Additive, "killerpdf_images_to_pdf", "Turn up to 50 local images, such as PNG or JPEG screenshots from KillerShot or TIFF scans, into one new PDF, one image per page in the order given. Never changes the images.",
            Schema(new JsonObject { ["images"] = ListOf(FilePath("Absolute path to a local .png, .jpg, .jpeg, .tif, .tiff, .bmp or .gif image", "\\.(?:[Pp][Nn][Gg]|[Jj][Pp][Ee]?[Gg]|[Tt][Ii][Ff][Ff]?|[Bb][Mm][Pp]|[Gg][Ii][Ff])$"), 1, 50), ["output"] = NewPdf() }, "images", "output")),
            (input, output) => ["--merge", output, .. Strings(input, "images")], 300)
            with { InputExtensions = [], ExtraFiles = ["images"] };
    }

    // Book layout sizes are millimeters, unlike the points other KillerPDF tools take. Paper has no schema
    // default, because a client that fills defaults in would send it with a DjVu book, which refuses it.
    private static JsonObject BookSchema()
    {
        static JsonObject Side(string description) => new() { ["type"] = "number", ["exclusiveMinimum"] = 0, ["maximum"] = 5080, ["description"] = description };
        var paper = Choice("a4", "letter", "legal");
        paper["description"] = "EPUB page size, A4 when omitted. Not for DjVu.";
        var schema = Schema(new JsonObject
        {
            ["path"] = FilePath("Absolute path to a local .epub, .djvu or .djv book", "\\.(?:[Ee][Pp][Uu][Bb]|[Dd][Jj][Vv][Uu]?)$"),
            ["output"] = NewPdf(),
            ["paper"] = paper,
            ["width"] = Side("EPUB page width in millimeters, given with height; replaces paper. Not for DjVu."),
            ["height"] = Side("EPUB page height in millimeters, given with width; replaces paper. Not for DjVu."),
            ["margin"] = new JsonObject { ["type"] = "number", ["minimum"] = 0, ["maximum"] = 1000, ["description"] = "EPUB page margin in millimeters. Not for DjVu." },
        }, "path", "output");
        schema["dependentRequired"] = new JsonObject { ["width"] = new JsonArray("height"), ["height"] = new JsonArray("width") };
        return schema;
    }

    private static JsonObject SignatureSchema(JsonObject properties)
    {
        var schema = Schema(properties, "path", "output");
        var dependencies = new JsonObject();
        foreach (var name in new[] { "appearanceCorner", "appearanceText", "width", "height", "fontSize" })
            dependencies[name] = new JsonArray("appearancePage");
        schema["dependentRequired"] = dependencies;
        return schema;
    }

    private const string TimestampServerRefusal = "The timestamp server must be an https address on a public host name, not an IP address, this PC or a private network.";

    private const string SignDeclined = "The signature was not approved, so the PDF was not signed.";

    // What the user approves before a signature is made. It names everything the agent chose and never the
    // certificate password, because the record reaches the approval window on its command line.
    private static KillerBenchConfirmation SignConfirmation(JsonElement input)
    {
        var source = String(input, "path");
        var output = String(input, "output");
        var certificate = input.TryGetProperty("pfx", out var pfx) && pfx.ValueKind == JsonValueKind.String
            ? "Certificate file " + OneLine(pfx.GetString()!)
            : input.TryGetProperty("certificate", out var stored) && stored.ValueKind == JsonValueKind.String ? "Windows certificate " + OneLine(stored.GetString()!) : "No certificate named";
        var timestamped = input.TryGetProperty("timestamp", out var flag) && flag.ValueKind == JsonValueKind.True || input.TryGetProperty("timestampServer", out _);
        var server = input.TryGetProperty("timestampServer", out var named) && named.ValueKind == JsonValueKind.String ? OneLine(named.GetString()!) : "KillerPDF's default";
        var details = new List<string> { "Source: " + OneLine(source), "Signed copy: " + OneLine(output), certificate };
        if (timestamped) details.Add("Timestamp server: " + server);
        foreach (var (property, label) in new[] { ("reason", "Reason"), ("location", "Location"), ("contact", "Contact"), ("appearanceText", "Appearance text") })
            if (input.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String) details.Add(label + ": " + OneLine(value.GetString()!));
        if (input.TryGetProperty("appearancePage", out var page)) details.Add("Visible signature on page " + OneLine(page.GetRawText()));
        return new KillerBenchConfirmation("killerpdf_sign", "Sign " + Path.GetFileName(source), "Signature",
            "An agent asked KillerPDF to sign this PDF with your certificate, which puts your name on it. KillerPDF writes a signed copy and leaves the source unchanged."
                + (timestamped ? " The signature hash goes to the timestamp server." : string.Empty),
            output, string.Join("\n", details));
    }

    // An agent's text gets exactly one approval line: line breaks, Unicode line separators and other control
    // characters become spaces, so a value can never add a line of its own to what the user approves.
    private static string OneLine(string value)
    {
        var flat = new string(value.Select(c => char.IsControl(c) || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.LineSeparator
            or System.Globalization.UnicodeCategory.ParagraphSeparator ? ' ' : c).ToArray()).Trim();
        return flat.Length <= 300 ? flat : flat[..300] + "...";
    }

    private static List<string> SignArguments(JsonElement input, string output)
    {
        // The signing request goes out from this PC, so a timestamp server can never point it at a local service.
        if (input.TryGetProperty("timestampServer", out var server) && server.ValueKind == JsonValueKind.String)
        {
            if (!Uri.TryCreate(server.GetString(), UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps || address.UserInfo.Length > 0
                || !AgentPaths.IsPublicHostAsync(address.IdnHost, CancellationToken.None).GetAwaiter().GetResult())
                // ArgumentException reaches the agent as a tool error, like other refused input.
                throw new ArgumentException(TimestampServerRefusal);
        }
        var args = Options(["--sign", String(input, "path"), output], input, ("pfx", "--pfx"), ("pfxPassword", PfxPasswordOption), ("certificate", "--cert"),
            ("reason", "--reason"), ("location", "--location"), ("contact", "--contact"), ("timestamp", "--timestamp"), ("timestampServer", "--timestamp-server"),
            ("appearanceText", "--appearance-text"), ("width", "--width"), ("height", "--height"), ("fontSize", "--font-size"));
        if (input.TryGetProperty("appearancePage", out var page))
            args.AddRange(["--appearance", page.GetRawText() + (input.TryGetProperty("appearanceCorner", out var corner) ? ":" + corner.GetString() : string.Empty)]);
        return args;
    }

    // Adds "--flag value" for each present text or number, and "--flag" alone for each true boolean.
    private static List<string> Options(List<string> args, JsonElement input, params (string Property, string Flag)[] options)
    {
        foreach (var (property, flag) in options)
        {
            if (!input.TryGetProperty(property, out var value)) continue;
            switch (value.ValueKind)
            {
                case JsonValueKind.String when !string.IsNullOrEmpty(value.GetString()): args.AddRange([flag, value.GetString()!]); break;
                case JsonValueKind.Number: args.AddRange([flag, value.GetRawText()]); break;
                case JsonValueKind.True: args.Add(flag); break;
            }
        }
        return args;
    }

    // Adds "--flag on" or "--flag off" for each present boolean.
    private static List<string> OnOff(List<string> args, JsonElement input, params (string Property, string Flag)[] options)
    {
        foreach (var (property, flag) in options)
            if (input.TryGetProperty(property, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                args.AddRange([flag, value.ValueKind == JsonValueKind.True ? "on" : "off"]);
        return args;
    }

    private static IEnumerable<string> Joined(JsonElement input, string property, string flag) =>
        input.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0
            ? [flag, string.Join(",", value.EnumerateArray().Select(item => item.GetString()))] : [];

    // KillerPDF reads a list of phrases from a file, written beside the staged output.
    private static List<string> Terms(List<string> args, JsonElement input, string output)
    {
        if (!input.TryGetProperty("terms", out var terms) || terms.ValueKind != JsonValueKind.Array || terms.GetArrayLength() == 0) return args;
        var file = Path.Combine(Path.GetDirectoryName(output)!, "terms.txt");
        File.WriteAllLines(file, terms.EnumerateArray().Select(item => item.GetString()!.Replace('\r', ' ').Replace('\n', ' ')));
        args.AddRange(["--terms", file]);
        return args;
    }

    // The words a review asked to keep as scanned, written beside the staged output.
    private static List<string> KeepScanned(List<string> args, JsonElement input, string output)
    {
        if (!input.TryGetProperty("keepScanned", out var ids) || ids.ValueKind != JsonValueKind.Array || ids.GetArrayLength() == 0) return args;
        var file = Path.Combine(Path.GetDirectoryName(output)!, "keep-scanned.txt");
        File.WriteAllLines(file, ids.EnumerateArray().Select(item => item.GetString()!));
        args.AddRange(["--keep-scanned", file]);
        return args;
    }

    // Each named property, when given, is an absolute path for a new folder in an existing one.
    private static string? ValidateNewFolders(JsonElement input, IEnumerable<string> properties)
    {
        foreach (var property in properties)
        {
            if (!input.TryGetProperty(property, out var value)) continue;
            if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 and <= 1024 } path || !Path.IsPathFullyQualified(path)) return $"{property} must be an absolute path";
            if (File.Exists(path) || Directory.Exists(path)) return $"{property} already exists";
            if (!Directory.Exists(Path.GetDirectoryName(path))) return $"{property} parent folder does not exist";
        }
        return null;
    }

    private static bool Flag(JsonElement input, string property) => input.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;
    private static string[] Strings(JsonElement input, string property) => [.. input.GetProperty(property).EnumerateArray().Select(item => item.GetString()!)];

    private static Operation ReportOperation(ToolSafety safety, string name, string marker, string description) =>
        new(marker, OutputKind.Report, new RuntimeTool(safety, name, description, Schema(new JsonObject { ["path"] = PdfPath(), ["password"] = Password() }, "path")),
            (input, _) => Append([marker[..marker.IndexOf(' ', StringComparison.Ordinal)], String(input, "path"), "--json"], input, "password", PasswordOption), 120) { SuccessCodes = [0, 3] };

    // Schema patterns are JSON Schema (ECMAScript) patterns, where $ is the end of the text. They spell
    // digits, word characters and other characters as ASCII ranges, never as \d, \w or \s classes,
    // whose meaning differs between the two engines, and a match must reach the end of the value, since
    // .NET's $ also matches before a final line break.
    private static bool MatchesPattern(string text, string pattern)
    {
        var match = Regex.Match(text, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return match.Success && (!pattern.EndsWith('$') || match.Index + match.Length == text.Length);
    }

    // A property of a PDF, which can also be emptied.
    private static JsonObject Field(string description)
    {
        var value = AdapterHelpers.Text(1024, 0);
        value["description"] = description;
        return value;
    }
    private static JsonObject Text(int maxLength, string? pattern = null, string? description = null)
    {
        var value = AdapterHelpers.Text(maxLength);
        if (pattern is not null) value["pattern"] = pattern;
        if (description is not null) value["description"] = description;
        return value;
    }

    // Text passed to KillerPDF on its own, which must not look like an option.
    private static JsonObject Positional(int maxLength, int minLength = 1) => new() { ["type"] = "string", ["minLength"] = minLength, ["maxLength"] = maxLength, ["pattern"] = "^(?!--)" };
    private static JsonObject FilePath(string description, string? pattern = null) { var value = new JsonObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 1024, ["description"] = description }; if (pattern is not null) value["pattern"] = pattern; return value; }
    private static JsonObject NewFile(string description) => new() { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 1024, ["description"] = description };
    private static JsonObject ListOf(JsonObject items, int minItems, int maxItems) => new() { ["type"] = "array", ["items"] = items, ["minItems"] = minItems, ["maxItems"] = maxItems };
    private static JsonObject Range(double minimum, double maximum) => new() { ["type"] = "number", ["minimum"] = minimum, ["maximum"] = maximum };
    private static JsonObject Points(double maximum) => Range(0, maximum);
    private static JsonObject Sheet() => Text(32, "^(?:[A-Za-z0-9]+|[0-9]+(?:\\.[0-9]+)?x[0-9]+(?:\\.[0-9]+)?)$", "Sheet name such as letter, tabloid or a4, or WxH in points");
    private static JsonObject Choice(params string[] values) => Enum(values);
    private static JsonObject Relationship() => Choice("data", "source", "alternative", "supplement", "unspecified");
    private static JsonObject Language() => new() { ["type"] = "string", ["minLength"] = 3, ["maxLength"] = 32, ["pattern"] = "^[A-Za-z0-9_]+$", ["default"] = "eng" };

    // Checks every supplied value against its property schema: type, enum, length, pattern,
    // range and array items.
    private static string? ValidateValues(JsonElement input, JsonObject schema)
    {
        if (schema["dependentRequired"] is JsonObject dependencies)
            foreach (var (name, required) in dependencies)
                if (input.TryGetProperty(name, out _) && required is JsonArray names)
                    foreach (var dependency in names)
                        if (!input.TryGetProperty(dependency!.GetValue<string>(), out _))
                            return $"{name} requires {dependency.GetValue<string>()}";
        foreach (var (name, node) in schema["properties"]!.AsObject())
            if (node is JsonObject property && input.TryGetProperty(name, out var value) && !Matches(value, property))
                return $"Invalid {name}";
        return null;
    }

    private static bool Matches(JsonElement value, JsonObject schema)
    {
        if (schema["enum"] is JsonArray choices && !choices.Any(choice => choice is not null && JsonNode.DeepEquals(choice, JsonNode.Parse(value.GetRawText())))) return false;
        switch (schema["type"]?.GetValue<string>())
        {
            case "string":
                if (value.ValueKind != JsonValueKind.String) return false;
                var text = value.GetString()!;
                if (Bound(schema, "minLength") is double minLength && text.Length < minLength) return false;
                if (Bound(schema, "maxLength") is double maxLength && text.Length > maxLength) return false;
                return schema["pattern"] is not JsonValue pattern || MatchesPattern(text, pattern.GetValue<string>());
            case "integer":
                return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var whole) && InRange(whole, schema);
            case "number":
                return value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number) && InRange(number, schema);
            case "boolean":
                return value.ValueKind is JsonValueKind.True or JsonValueKind.False;
            case "array":
                if (value.ValueKind != JsonValueKind.Array) return false;
                var count = value.GetArrayLength();
                if (Bound(schema, "minItems") is double minItems && count < minItems) return false;
                if (Bound(schema, "maxItems") is double maxItems && count > maxItems) return false;
                return schema["items"] is not JsonObject items || value.EnumerateArray().All(item => Matches(item, items));
            default:
                return true;
        }
    }

    private static bool InRange(double number, JsonObject schema) =>
        (Bound(schema, "minimum") is not double minimum || number >= minimum)
        && (Bound(schema, "maximum") is not double maximum || number <= maximum)
        && (Bound(schema, "exclusiveMinimum") is not double exclusive || number > exclusive);

    private static double? Bound(JsonObject schema, string name) =>
        schema[name] is JsonNode node ? double.Parse(node.ToJsonString(), CultureInfo.InvariantCulture) : null;

    // Each named property holds one absolute path, or a list of them, to an existing local file.
    private static string? ValidateFiles(JsonElement input, IEnumerable<string> properties)
    {
        foreach (var property in properties)
        {
            if (!input.TryGetProperty(property, out var value)) continue;
            var paths = value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToArray() : [value];
            foreach (var path in paths)
            {
                if (path.ValueKind != JsonValueKind.String || path.GetString() is not { Length: > 0 and <= 1024 } text || !Path.IsPathFullyQualified(text)) return $"{property} must be absolute file paths";
                if (AgentPaths.ReadRefusal(text) is { } refusal) return refusal;
                try
                {
                    var info = new FileInfo(text);
                    if (!info.Exists || info.Length > MaxPdfBytes) return $"Each {property} file must exist and be no larger than {MaxPdfBytes / 1024 / 1024} MiB";
                }
                catch { return $"Unable to read a {property} file"; }
            }
        }
        return null;
    }
}
