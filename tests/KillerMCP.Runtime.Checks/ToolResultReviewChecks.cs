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
            case "capabilities": Console.Write("{\"schemaVersion\":1,\"version\":\"fixture\",\"commands\":[\"winrm-listeners\",\"task-inventory\",\"device-check\"]}"); return true;
            // KillerBench ends like this when an exception stops it: part of an answer at most, and an exit code of Windows' own.
            case "device-check" or "dhcp-renew" or "vitals-check":
                Thread.Sleep(300);
                Console.Write("{\"state\":\"Clear\"}");
                Console.Error.Write("Unhandled exception. System.NullReferenceException");
                Environment.ExitCode = -532462766;
                return true;
            // A check whose app never finishes is stopped with the job, which then holds no report.
            case "task-inventory": Thread.Sleep(Timeout.Infinite); return true;
            case "winrm-listeners": Console.Write("{\"state\":\"Clear\"}"); return true;
        }
        return false;
    }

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
