using KillerMCP;
using KillerMCP.Services.Mcp;
using System.Text.Json;

/// <summary>Checks that tools say what really happened: cut-off lists, timeouts, failed jobs and refused input.</summary>
internal static class ToolResultReviewChecks
{
    private const string FixtureVariable = "KILLERMCP_TOOL_RESULT_FIXTURE";
    private const string NoteVariable = "KILLERMCP_TOOL_RESULT_NOTE";
    private const int FixtureDevices = 150;

    public static bool Serve(string[] args)
    {
        if (Environment.GetEnvironmentVariable(FixtureVariable) != "1" || args.Length == 0 || args[0].StartsWith("--review", StringComparison.Ordinal)) return false;
        int Value(string flag) => int.Parse(args[Array.IndexOf(args, flag) + 1], System.Globalization.CultureInfo.InvariantCulture);
        switch (args[0])
        {
            case "--help": Console.Write("create --title title --content-file path\nversion-get\nagenda <yyyy-MM-dd>\ncreate <json> appointment-request-id-v1\n"); return true;
            case "/help": Console.Write("killerscan network killerscan locations /scan [targets] /probe <IPv4>"); return true;
            case "/network": Console.Write("SUBNET  192.168.1.0/24"); return true;
            case "/locations": Console.Write("[]"); return true;
            case "/scan":
                Console.Write(JsonSerializer.Serialize(Enumerable.Range(1, Math.Min(FixtureDevices, Value("/limit"))).Select(item => new { IpAddress = "192.168.1." + item, Hostname = "host" + item })));
                return true;
            case "create":
                File.WriteAllText(Environment.GetEnvironmentVariable(NoteVariable)!, args.Contains("--content-file") ? File.ReadAllText(args[Array.IndexOf(args, "--content-file") + 1]) : args[Array.IndexOf(args, "--content") + 1]);
                Console.Write("{\"id\":7}");
                return true;
            case "version-get": Console.Write(JsonSerializer.Serialize(new { content = new string('\u00fc', Value("--version-id")) })); return true;
            case "help": Console.Write("full-scan"); return true;
            case "capabilities": Console.Write("{\"schemaVersion\":1,\"version\":\"fixture\",\"commands\":[\"winrm-listeners\",\"task-inventory\",\"device-check\",\"shadow-storage\",\"storage-reliability\"]}"); return true;
            // From KillerBench 2.0.1 a check that Windows only answers for administrators says so, alone or in a list.
            case "shadow-storage":
                Console.Write(NeedsRights("Shadow storage"));
                Environment.ExitCode = 3;
                return true;
            case "storage-reliability" or "device-check" when args[0] == "storage-reliability" || args[1] == "storage":
                Console.Write($"[{NeedsRights("Disk 0")},{{\"name\":\"Disk 1\",\"state\":\"Clear\",\"detail\":\"No faults.\"}},{NeedsRights("Disk 2")}]");
                Environment.ExitCode = 3;
                return true;
            // KillerBench ends like this when an exception stops it: part of an answer at most, and an exit code of Windows' own.
            case "device-check" or "dhcp-renew" or "vitals-check":
                Thread.Sleep(300);
                Console.Write("{\"state\":\"Clear\"}");
                Console.Error.Write("Unhandled exception. System.NullReferenceException");
                Environment.ExitCode = -532462766;
                return true;
            // A check whose app never finishes is stopped with the job, which then holds no report.
            case "task-inventory" or "crash-review": Thread.Sleep(Timeout.Infinite); return true;
            // 1 says that KillerBench couldn't do it, and 130 that it stopped at a time limit of its own.
            case "update-history": Console.Error.Write("Update history unavailable: fixture"); Environment.ExitCode = 1; return true;
            case "update-search": Console.Write("{\"state\":\"Clear\"}"); Console.Error.Write("Diagnostic stopped."); Environment.ExitCode = 130; return true;
            case "dns-cache": Console.Write("{\"outcome\":\"Preview\",\"execution\":\"Preview only. Add --execute to request the repair.\"}"); return true;
            case "winrm-listeners": Console.Write("{\"state\":\"Clear\"}"); return true;
        }
        return false;
    }

    private const string RightsSentence = "This check needs administrator rights. Run KillerBench as administrator and check again.";
    private static string NeedsRights(string name) => $"{{\"name\":\"{name}\",\"state\":\"Unknown\",\"requiresElevation\":true,\"detail\":\"{RightsSentence} Collection failed.\"}}";

    public static async Task RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "killermcp-tool-results-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var note = Path.Combine(root, "note.txt");
        Environment.SetEnvironmentVariable(FixtureVariable, "1");
        Environment.SetEnvironmentVariable(NoteVariable, note);
        var failures = new List<string>();
        async Task Check(string name, Func<Task<string?>> check)
        {
            string? problem;
            try { problem = await check(); }
            catch (Exception exception) { problem = exception.GetType().Name + ": " + exception.Message; }
            if (problem is null) Console.WriteLine("PASS " + name);
            else { failures.Add(name); Console.WriteLine("FAIL " + name + ": " + (problem.Length > 300 ? problem[..300] : problem)); }
        }
        try
        {
            var app = Environment.ProcessPath!;
            var scan = await KillerScanAdapter.CreateAsync(app);
            var notes = await KillerNotesAdapter.CreateAsync(app);
            var workflows = IntegrationAdapter.Create(app, null, null, app, null);

            await Check("a scan cut at its limit says so", async () =>
            {
                var cut = Json(await Call(scan, "killerscan_scan_network", new { target = "192.168.1.0/24", limit = 100 }));
                if (cut.GetProperty("devices").GetArrayLength() != 100 || !cut.GetProperty("limitReached").GetBoolean()) return cut.GetRawText();
                var small = Json(await Call(scan, "killerscan_scan_network", new { target = "192.168.1.0/24", limit = 5 }));
                return small.GetProperty("devices").GetArrayLength() == 5 && small.GetProperty("limitReached").GetBoolean() ? null : small.GetRawText();
            });
            await Check("a saved scan report cut at its limit says so", async () =>
            {
                var saved = await Call(workflows, "killerscan_save_report_note", new { target = "192.168.1.0/24", limit = 100 });
                var text = File.ReadAllText(note);
                return !saved.IsError && text.Contains("First 100 devices shown", StringComparison.Ordinal) && text.Contains("192.168.1.100", StringComparison.Ordinal) && !text.Contains("192.168.1.101", StringComparison.Ordinal) ? null : saved.Text + text;
            });
            await Check("long saved note versions are read whole", async () =>
            {
                foreach (var length in new[] { 70_000, 500_000 })
                {
                    var version = await Call(notes, "killernotes_version_get", new { id = 1, versionId = length });
                    if (version.IsError || Json(version).GetProperty("content").GetString()!.Length != length) return length + ": " + version.Text;
                }
                return null;
            });
            await Check("a title with too many emoji names the field and limit", async () =>
            {
                var titled = await Call(notes, "killernotes_create", new { title = string.Concat(Enumerable.Repeat("\U0001F600", 200)), content = "x" });
                if (!titled.IsError || !titled.Text.Contains("title", StringComparison.Ordinal) || !titled.Text.Contains("240", StringComparison.Ordinal) || !titled.Text.Contains("emoji", StringComparison.Ordinal)) return titled.Text;
                var calendar = (await KillendarAdapter.CreateAppointmentAsync(app))!;
                var booked = await calendar.CallAsync(JsonSerializer.SerializeToElement(new { requestId = Guid.NewGuid().ToString("D"), title = string.Concat(Enumerable.Repeat("\U0001F600", 150)), start = "2026-12-18T09:00", end = "2026-12-18T10:00" }), CancellationToken.None);
                return booked.IsError && booked.Text.Contains("title", StringComparison.Ordinal) && booked.Text.Contains("200", StringComparison.Ordinal) && booked.Text.Contains("emoji", StringComparison.Ordinal) ? null : booked.Text;
            });
            await Check("every check can be saved as a note and an unfinished one cannot", async () =>
            {
                var bench = await KillerBenchAdapter.CreateAsync(app, app, new KillerBenchOptions { Wait = TimeSpan.FromSeconds(20) });
                var done = Json(await Call(bench, "killerbench_check", new { check = "winrm" }));
                var saved = await Call(bench, "killerbench_save_scan_note", new { jobId = done.GetProperty("jobId").GetString() });
                if (saved.IsError) return "check: " + saved.Text;
                using var stop = new CancellationTokenSource();
                var quick = await KillerBenchAdapter.CreateAsync(app, app, new KillerBenchOptions { Wait = TimeSpan.FromMilliseconds(100) });
                var started = Json(await Call(quick, "killerbench_check", new { check = "task_inventory" }, stop.Token));
                var id = started.GetProperty("jobId").GetString();
                stop.Cancel();
                for (var attempt = 0; attempt < 100 && Json(await Call(quick, "killerbench_job", new { jobId = id })).GetProperty("status").GetString() == "running"; attempt++) await Task.Delay(50);
                File.Delete(note);
                var refused = await Call(quick, "killerbench_save_scan_note", new { jobId = id });
                return refused.IsError && refused.Text.Contains("cancelled", StringComparison.Ordinal) && !File.Exists(note) ? null : "cancelled job: " + refused.Text;
            });
            await Check("a KillerBench that crashed is an error, in every tool that ran it", async () =>
            {
                string? Problem(string what, AppCallResult answer) => answer.IsError && answer.Text.Contains("crashed", StringComparison.Ordinal) && answer.Text.Contains("NullReferenceException", StringComparison.Ordinal) ? null : what + ": " + answer.Text;
                var bench = await KillerBenchAdapter.CreateAsync(app, app, new KillerBenchOptions { Wait = TimeSpan.FromSeconds(20) });
                if (Problem("review", await Call(bench, "killerbench_review", new { operation = "device", category = "audio" })) is { } review) return review;
                if (Problem("preview", await Call(bench, "killerbench_repair_preview", new { action = "dhcp_renew" })) is { } preview) return preview;
                var check = await Call(bench, "killerbench_check", new { check = "vitals" });
                if (Problem("check", check) is { } direct) return direct;
                File.Delete(note);
                var saved = await Call(bench, "killerbench_save_scan_note", new { jobId = JsonDocument.Parse(check.Text).RootElement.GetProperty("jobId").GetString() });
                if (!saved.IsError || File.Exists(note)) return "saved: " + saved.Text;
                // The job tool says the same about one that was still running when its call came back.
                var quick = await KillerBenchAdapter.CreateAsync(app, app, new KillerBenchOptions { Wait = TimeSpan.FromMilliseconds(1) });
                var started = Json(await Call(quick, "killerbench_check", new { check = "vitals" }));
                AppCallResult polled;
                var attempt = 0;
                do { await Task.Delay(50); polled = await Call(quick, "killerbench_job", new { jobId = started.GetProperty("jobId").GetString() }); }
                while (!polled.IsError && attempt++ < 100 && Json(polled).GetProperty("status").GetString() == "running");
                return Problem("job", polled);
            });
            await Check("a KillerBench check that needs administrator rights says so", async () =>
            {
                var bench = await KillerBenchAdapter.CreateAsync(app, null, new KillerBenchOptions { Wait = TimeSpan.FromSeconds(20) });
                const string several = "These checks need administrator rights: Disk 0, Disk 2. Run KillerBench as administrator and check again.";
                foreach (var (tool, input, says) in new (string, object, string)[]
                {
                    ("killerbench_check", new { check = "shadow_storage" }, RightsSentence),
                    ("killerbench_check", new { check = "storage_reliability" }, several),
                    ("killerbench_review", new { operation = "device", category = "storage" }, several),
                })
                {
                    var result = Json(await Call(bench, tool, input)).GetProperty("result");
                    if (!result.TryGetProperty("requiresElevation", out var needs) || !needs.GetBoolean() || !result.GetProperty("meaning").GetString()!.EndsWith(". " + says, StringComparison.Ordinal)
                        || !result.GetProperty("data").GetRawText().Contains(RightsSentence, StringComparison.Ordinal)) return tool + ": " + result.GetRawText();
                }
                var clear = Json(await Call(bench, "killerbench_check", new { check = "winrm" })).GetProperty("result");
                return clear.TryGetProperty("requiresElevation", out _) || clear.GetProperty("meaning").GetString() != "ok" ? clear.GetRawText() : null;
            });
            await Check("a KillerBench job that timed out or couldn't be done is an error", async () =>
            {
                foreach (var (check, limit, says) in new (string, int?, string)[] { ("update_history", null, "Update history unavailable"), ("update_search", null, "stopped before it finished"), ("crash_review", 1, "timed out"), ("task_inventory", 1, "timed out") })
                {
                    var bench = await KillerBenchAdapter.CreateAsync(app, app, new KillerBenchOptions { Wait = TimeSpan.FromSeconds(20), Limit = limit is { } seconds ? TimeSpan.FromSeconds(seconds) : null });
                    var answer = await Call(bench, "killerbench_check", new { check });
                    var job = JsonDocument.Parse(answer.Text).RootElement;
                    if (!answer.IsError || !answer.Text.Contains(says, StringComparison.Ordinal) || job.GetProperty("status").GetString() != "failed") return check + ": " + answer.Text;
                    var id = job.GetProperty("jobId").GetString();
                    var polled = await Call(bench, "killerbench_job", new { jobId = id });
                    if (!polled.IsError || polled.Text != answer.Text) return check + " polled: " + polled.Text;
                    File.Delete(note);
                    var saved = await Call(bench, "killerbench_save_scan_note", new { jobId = id });
                    if (!saved.IsError || File.Exists(note)) return check + " saved: " + saved.Text;
                }
                return null;
            });
            await Check("a repair that timed out is an error, stays uncertain and locks repairs", async () =>
            {
                using var folders = KillerBenchSettings.UseTestFolders(Path.Combine(root, "state"), Path.Combine(root, "bench"));
                KillerBenchSettings.WriteLevel(KillerBenchRepairLevel.Safe);
                var bench = await KillerBenchAdapter.CreateAsync(app, null, new KillerBenchOptions
                {
                    Wait = TimeSpan.FromSeconds(20),
                    Confirm = (_, _) => Task.FromResult(true),
                    RunElevated = (_, _, _, _) => throw new TimeoutException("The application command timed out."),
                });
                var preview = Json(await Call(bench, "killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } })).GetProperty("result");
                var repair = await Call(bench, "killerbench_repair_execute", new { token = preview.GetProperty("token").GetString() });
                var outcome = JsonDocument.Parse(repair.Text).RootElement.GetProperty("result");
                return repair.IsError && outcome.GetProperty("outcome").GetString() == "Uncertain" && outcome.GetProperty("detail").GetString()!.Contains("killerbench_repair_recover", StringComparison.Ordinal)
                    && KillerBenchSettings.ReadLock()?.Action == "dns_cache_flush" ? null : repair.Text;
            });
            await Check("an app's error names the tool's parameters, not command line options", async () =>
            {
                var schema = new System.Text.Json.Nodes.JsonObject { ["properties"] = new System.Text.Json.Nodes.JsonObject { ["trim"] = true, ["resize"] = true, ["marginColor"] = true, ["output"] = true } };
                foreach (var (printed, expected) in new[]
                {
                    ("edit needs at least one of --trim or --resize.", "edit needs at least one of trim or resize."),
                    ("--margin-color takes a hex color.", "the marginColor parameter takes a hex color."),
                    ("The --out file already exists.", "The output file already exists."),
                    ("Use --overwrite, not a--trim.png", "Use --overwrite, not a--trim.png"),
                })
                {
                    var adapter = new AppAdapter(new(ToolSafety.Additive, "killershot_edit_image", "Fixture", schema), (_, _) => Task.FromResult(new AppCallResult(printed, true)));
                    var text = (await adapter.CallAsync(default, CancellationToken.None)).Text;
                    if (text != expected) return text;
                }
                var answered = new AppAdapter(new(ToolSafety.Additive, "killershot_edit_image", "Fixture", schema), (_, _) => Task.FromResult(new AppCallResult("A document about --trim")));
                return (await answered.CallAsync(default, CancellationToken.None)).Text == "A document about --trim" ? null : "An answer that is no error was changed.";
            });
            await Check("a repair preview names the tool that runs it", async () =>
            {
                using var folders = KillerBenchSettings.UseTestFolders(Path.Combine(root, "preview-state"), Path.Combine(root, "preview-bench"));
                KillerBenchSettings.WriteLevel(KillerBenchRepairLevel.Safe);
                var bench = await KillerBenchAdapter.CreateAsync(app, null, new KillerBenchOptions { Wait = TimeSpan.FromSeconds(20) });
                var preview = Json(await Call(bench, "killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } })).GetRawText();
                return !preview.Contains("--execute", StringComparison.Ordinal) && preview.Contains("Preview only. Use killerbench_repair_execute to request the repair.", StringComparison.Ordinal) ? null : preview;
            });
            await Check("a timed out app call says what that means", async () =>
            {
                ToolRegistry.SetAdapters([new AppAdapter(new(ToolSafety.DestructiveOpenWorld, "killerpdf_print","Fixture", new() { ["type"] = "object" }), (_, _) => throw new TimeoutException(@"C:\private\path"))]);
                try
                {
                    var result = JsonSerializer.SerializeToElement(await ToolRegistry.CallAsync(JsonSerializer.SerializeToElement(new { name = "killerpdf_print" }), new JsonSerializerOptions()));
                    var text = result.GetProperty("content")[0].GetProperty("text").GetString()!;
                    return result.GetProperty("isError").GetBoolean() && text.Contains("time limit", StringComparison.Ordinal) && text.Contains("already", StringComparison.Ordinal) && !text.Contains("private", StringComparison.Ordinal) ? null : text;
                }
                finally { ToolRegistry.SetAdapters([]); }
            });
            await Check("abandoned KillerPDF folders are swept", async () =>
            {
                var sweep = Path.Combine(root, "sweep");
                var old = Path.Combine(sweep, "killermcp-pdf-" + Guid.NewGuid().ToString("N"));
                var recent = Path.Combine(sweep, "killermcp-pdf-" + Guid.NewGuid().ToString("N"));
                var named = Path.Combine(sweep, "killermcp-pdf-keep");
                foreach (var folder in new[] { old, recent, named }) { Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "part.pdf"), "fixture"); }
                foreach (var folder in new[] { old, named }) Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow.AddDays(-2));
                await IntegrationAdapter.SweepStaleTemporaryFoldersAsync(sweep);
                return !Directory.Exists(old) && Directory.Exists(recent) && Directory.Exists(named) ? null : "Wrong folders were removed.";
            });
            if (failures.Count > 0) throw new InvalidOperationException(failures.Count + " tool result checks failed.");
        }
        finally
        {
            Environment.SetEnvironmentVariable(FixtureVariable, null);
            Environment.SetEnvironmentVariable(NoteVariable, null);
            try { Directory.Delete(root, true); } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
    }

    private static JsonElement Json(AppCallResult result) => result.IsError ? throw new InvalidOperationException(result.Text) : JsonDocument.Parse(result.Text).RootElement.Clone();

    private static Task<AppCallResult> Call(IReadOnlyList<AppAdapter> tools, string name, object input, CancellationToken token = default) =>
        tools.Single(item => item.Tool.Name == name).CallAsync(JsonSerializer.SerializeToElement(input), token);
}
