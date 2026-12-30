using KillerMCP;
using System.Text.Json;

/// <summary>Checks which KillerPDF options each version gets, and that passwords never reach its command line.</summary>
internal static class PdfOptionReviewChecks
{
    private const string VersionVariable = "KILLERMCP_PDF_OPTION_VERSION";
    private const string LogVariable = "KILLERMCP_PDF_OPTION_LOG";
    private const string Secret = "open-sesame-fixture";

    private static readonly string[] Markers =
    [
        "--optimize", "--to-image", "--flatten", "--print", "--batch-render", "--ocr-to-text", "--scan-to-text", "--separations", "--attachments", "--recognize-fields",
        "--set-layer", "--initial-view", "--redact", "--protect", "--export", "--comments", "--measurements", "--macro", "--sign", "--preflight", "--accessibility",
        "--set-metadata", "--set-bookmarks", "--add-comment", "--delete-comments", "--crop",
        "--document-info", "--search-text", "--signatures", "--layers", "--print-production", "--navigation-audit", "--portfolio",
    ];

    public static bool Serve(string[] args)
    {
        if (Environment.GetEnvironmentVariable(VersionVariable) is not { Length: > 0 } version || args.Length == 0 || args[0].StartsWith("--review", StringComparison.Ordinal)) return false;
        if (args[0] == "--version") { Console.Write(version); return true; }
        if (args[0] == "--help") { Console.Write(string.Join("\n", Markers.Select(marker => "  " + marker + " <in.pdf>  ").Append("  --batch-render <in> <out>").Append(version == "2.0.2" ? "  killerpdf set-metadata <in.pdf> <out.pdf> [--creator <c>] [--producer <p>]" : "")) + "\n"); return true; }
        File.WriteAllText(Environment.GetEnvironmentVariable(LogVariable)!, JsonSerializer.Serialize(new { arguments = args, input = args.Contains("--secrets-stdin") ? Console.In.ReadToEnd() : "" }));
        if (args.Contains("--dry-run")) { Console.Write("Would redact 2 areas on 1 pages:\n  Page 1: 2 matches"); return true; }
        foreach (var path in args.Where(argument => Path.GetFileName(Path.GetDirectoryName(argument) ?? "").StartsWith("killermcp-pdf-", StringComparison.Ordinal)))
            if (Path.HasExtension(path)) File.WriteAllText(path, "fixture"); else Directory.CreateDirectory(path);
        Console.Write(args[0] switch
        {
            "--set-metadata" => "Fixture note about a signed file",
            "--export" => "Exported (2 things could not carry over exactly; run with --report to list them)",
            _ => "{}",
        });
        return true;
    }

    public static async Task RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "killermcp-pdf-options-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var log = Path.Combine(root, "call.json");
        var source = Path.Combine(root, "source.pdf");
        var records = Path.Combine(root, "records.csv");
        File.WriteAllText(source, "fixture");
        File.WriteAllText(records, "name\nfixture");
        Environment.SetEnvironmentVariable(LogVariable, log);
        var serial = 0;
        void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        async Task<Dictionary<string, AppAdapter>> Tools(string version)
        {
            Environment.SetEnvironmentVariable(VersionVariable, version);
            return (await KillerPdfAdapter.CreateAsync(Environment.ProcessPath)).ToDictionary(item => item.Tool.Name);
        }
        async Task<(string[] Arguments, string Input, AppCallResult Result)> Call(AppAdapter tool, params (string Name, object Value)[] extra)
        {
            var schema = tool.Tool.InputSchema["properties"]!.AsObject();
            var input = new Dictionary<string, object> { ["path"] = source };
            if (schema.ContainsKey("output")) input["output"] = Path.Combine(root, ++serial + (tool.Tool.Name == "killerpdf_export" ? ".txt" : ".pdf"));
            if (schema.ContainsKey("outputFolder")) input["outputFolder"] = Path.Combine(root, "folder" + ++serial);
            foreach (var (name, value) in extra) input[name] = value;
            File.Delete(log);
            var result = await tool.CallAsync(JsonSerializer.SerializeToElement(input), CancellationToken.None);
            Require(!result.IsError, tool.Tool.Name + ": " + result.Text);
            using var call = JsonDocument.Parse(File.ReadAllText(log));
            return (call.RootElement.GetProperty("arguments").EnumerateArray().Select(item => item.GetString()!).ToArray(), call.RootElement.GetProperty("input").GetString()!, result);
        }
        bool Has(AppAdapter tool, string property) => tool.Tool.InputSchema["properties"]!.AsObject().ContainsKey(property);
        try
        {
            string[] locked =
            [
                "killerpdf_preflight", "killerpdf_scan_to_text", "killerpdf_separations", "killerpdf_list_attachments", "killerpdf_extract_attachments", "killerpdf_export", "killerpdf_comments",
                "killerpdf_measurements", "killerpdf_recognize_fields", "killerpdf_add_form_fields", "killerpdf_run_macro", "killerpdf_benchmark_render",
            ];
            var older = await Tools("1.9.4");
            foreach (var name in locked) Require(!older.TryGetValue(name, out var tool) || !Has(tool, "password"), name + " offered a password to KillerPDF 1.9.4.");
            Require(!older.ContainsKey("killerpdf_preview_redaction"), "Redaction preview was offered to KillerPDF 1.9.4.");

            var current = await Tools("1.9.5");
            foreach (var name in new[] { "killerpdf_set_metadata", "killerpdf_set_bookmarks", "killerpdf_add_comment", "killerpdf_delete_comments", "killerpdf_crop" })
                Require(!ToolSafetyChecks.Hints(current[name]).GetProperty("destructiveHint").GetBoolean(), name + " writes a new PDF, so it is not destructive.");
            async Task Opens(Dictionary<string, AppAdapter> tools, string name)
            {
                (string, object)[] query = name == "killerpdf_search_text" ? [("query", "fixture")] : [];
                Require(tools.ContainsKey(name), name + " is missing.");
                Require(Has(tools[name], "password"), name + " cannot open a protected PDF.");
                var call = await Call(tools[name], [.. query, ("password", Secret)]);
                Require(!call.Arguments.Any(argument => argument.Contains(Secret, StringComparison.Ordinal)), name + " put the password on the command line.");
                Require(call.Input.Contains("\"password\":\"" + Secret + "\"", StringComparison.Ordinal), name + " did not send the password: " + call.Input);
                Require(!(await Call(tools[name], query)).Arguments.Contains("--secrets-stdin"), name + " announced a password it was not given.");
            }
            foreach (var name in locked) await Opens(current, name);
            Console.WriteLine("PASS protected PDFs open in every tool that can take a password (12 tools)");

            // KillerPDF 2.0.2 takes a password in its other reports too.
            string[] reports =
            [
                "killerpdf_document_info", "killerpdf_search_text", "killerpdf_accessibility", "killerpdf_signatures", "killerpdf_layers",
                "killerpdf_print_production", "killerpdf_navigation_audit", "killerpdf_portfolio",
            ];
            var before = await Tools("2.0.1");
            foreach (var name in reports) Require(before.ContainsKey(name) && !Has(before[name], "password"), name + " offered a password to KillerPDF 2.0.1.");
            var latest = await Tools("2.0.2");
            foreach (var name in reports) await Opens(latest, name);
            Console.WriteLine("PASS KillerPDF 2.0.2 opens protected PDFs in its reports");

            Environment.SetEnvironmentVariable(VersionVariable, "1.9.5");
            Require((await Call(current["killerpdf_export"])).Arguments.Contains("--report"), "An export must name what it could not carry over.");
            using (var export = JsonDocument.Parse(JsonSerializer.Serialize(new { path = source, output = Path.Combine(root, "words.docx") })))
            {
                var exported = (await current["killerpdf_export"].CallAsync(export.RootElement, CancellationToken.None)).Text;
                Require(exported.Contains("(2 things could not carry over exactly)", StringComparison.Ordinal) && !exported.Contains("--report", StringComparison.Ordinal), "An export told the agent to ask for the report it already has: " + exported);
            }
            Require(current["killerpdf_set_bookmarks"].Tool.InputSchema["properties"]!["bookmarks"]!["description"]!.GetValue<string>().Contains("\"pageIndex\": 0", StringComparison.Ordinal), "The bookmark file's format is not described.");

            foreach (var name in new[] { "killerpdf_render_pages", "killerpdf_flatten", "killerpdf_print" })
            {
                Require((await Call(current[name], ("allowIncomplete", true))).Arguments.Contains("--allow-incomplete"), name + " dropped allowIncomplete.");
                Require(!(await Call(current[name])).Arguments.Contains("--allow-incomplete"), name + " allowed incomplete pages unasked.");
            }
            var macro = (await Call(current["killerpdf_run_macro"], ("macro", "starter:sharing"), ("data", records))).Arguments;
            Require(macro.SkipWhile(argument => argument != "--data").Skip(1).FirstOrDefault() == records, "A macro did not get its records file.");
            Console.WriteLine("PASS incomplete pages and macro records");

            var preview = await Call(current["killerpdf_preview_redaction"], ("text", "fixture"), ("wholePages", "2"));
            Require(preview.Arguments[0] == "--redact" && preview.Arguments.Contains("--dry-run") && preview.Arguments.Contains("--whole-pages"), "The preview was not a dry run.");
            Require(preview.Result.Text.Contains("Would redact 2 areas", StringComparison.Ordinal) && !File.Exists(preview.Arguments[2]), "The preview did not report what it found: " + preview.Result.Text);
            Require(!Has(current["killerpdf_preview_redaction"], "output"), "The preview asks for an output it never writes.");
            Console.WriteLine("PASS redaction preview writes nothing");

            foreach (var name in new[] { "killerpdf_redact", "killerpdf_run_macro" }) Require(!Has(current[name], "allowMissing"), name + " offered allowMissing before KillerPDF 2.0.0.");
            var next = await Tools("2.0.0");
            foreach (var name in new[] { "killerpdf_redact", "killerpdf_run_macro" })
                Require((await Call(next[name], ("text", "fixture"), ("allowMissing", true))).Arguments.Contains("--allow-missing"), name + " dropped allowMissing.");
            Console.WriteLine("PASS allowMissing waits for KillerPDF 2.0.0");

            // Until 2.0.2 KillerPDF leaves the old properties readable in the file, and someone may be removing a name.
            var old = await Call(next["killerpdf_set_metadata"], ("author", ""));
            Require(!Has(next["killerpdf_set_metadata"], "producer"), "Producer was offered to a KillerPDF that can't set it.");
            Require(old.Result.Text.Contains("\"warning\":", StringComparison.Ordinal) && old.Result.Text.Contains("2.0.2", StringComparison.Ordinal), "Nothing says that the old values are still in the file: " + old.Result.Text);
            Require(next["killerpdf_set_metadata"].Tool.Description.Contains("2.0.2", StringComparison.Ordinal), "The description does not say it either.");
            var metadata = (await Tools("2.0.2"))["killerpdf_set_metadata"];
            var renewed = await Call(metadata, ("title", "Fixture"), ("producer", "Own"));
            Require(renewed.Arguments.SkipWhile(argument => argument != "--producer").Skip(1).FirstOrDefault() == "Own", "Producer was dropped.");
            Require(!renewed.Result.Text.Contains("\"warning\":", StringComparison.Ordinal) && renewed.Result.Text.Contains("Fixture note about a signed file", StringComparison.Ordinal), "The answer must have KillerPDF's own words only: " + renewed.Result.Text);
            Require(!(await Call(metadata, ("title", "Fixture"))).Arguments.Contains("--producer"), "Producer was set unasked.");
            Console.WriteLine("PASS PDF properties, and what an older KillerPDF leaves behind");

            // Leaving these out keeps what the PDF has, so a default would tell a client the wrong thing.
            foreach (var (name, properties) in new[] { ("killerpdf_set_layer", new[] { "visible", "locked" }), ("killerpdf_initial_view", ["hideToolbar", "hideMenu", "hideWindowUi", "fitWindow", "centerWindow", "showTitle"]) })
                foreach (var property in properties)
                    Require(!current[name].Tool.InputSchema["properties"]![property]!.AsObject().ContainsKey("default"), name + "." + property + " claims a default.");
            var passwords = new[] { current["killerpdf_protect"], current["killerpdf_protect"], current["killerpdf_flatten"] }
                .Zip(["userPassword", "ownerPassword", "password"], (tool, property) => tool.Tool.InputSchema["properties"]![property]!["description"]!.GetValue<string>()).ToArray();
            Require(passwords.Distinct().Count() == 3, "Different passwords share one description.");
            Console.WriteLine("PASS unchanged settings have no default and each password is explained");
        }
        finally
        {
            Environment.SetEnvironmentVariable(VersionVariable, null);
            Environment.SetEnvironmentVariable(LogVariable, null);
            try { Directory.Delete(root, true); } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
    }
}
