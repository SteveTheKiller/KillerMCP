using KillerMCP;
using System.Text.Json;

/// <summary>Checks how long the scan reports let KillerScan work, and that devices it found before its time ran out are never lost.</summary>
internal static class ScanTimeLimitChecks
{
    private const string ModeVariable = "KILLERMCP_SCAN_TIME_FIXTURE";
    private const string FolderVariable = "KILLERMCP_SCAN_TIME_FOLDER";
    private const string Devices = "[{\"IpAddress\":\"192.168.8.10\",\"Hostname\":\"first\"},{\"IpAddress\":\"192.168.8.11\",\"Hostname\":\"second\"}]";

    /// <summary>Stands in for KillerScan, KillerNotes and Microsoft Edge.</summary>
    public static bool Serve(string[] args)
    {
        if (Environment.GetEnvironmentVariable(ModeVariable) is not { Length: > 0 } mode || args.Length == 0 || args[0].StartsWith("--review", StringComparison.Ordinal)) return false;
        var folder = Environment.GetEnvironmentVariable(FolderVariable)!;
        if (args.FirstOrDefault(value => value.StartsWith("--print-to-pdf=", StringComparison.Ordinal)) is { } printed)
        {
            File.Copy(new Uri(args[^1]).LocalPath, Path.Combine(folder, "page.html"), true);
            File.WriteAllText(printed[15..], "%PDF-1.7\ncompleted\n%%EOF\n");
            return true;
        }
        string Value(string flag) => args[Array.IndexOf(args, flag) + 1];
        switch (args[0])
        {
            case "--help": Console.Write("create --title title --content-file path\n"); return true;
            case "/help": Console.Write("killerscan network killerscan locations /scan [targets] /probe <IPv4>\n  /location <name|id>  a saved Location\n"); return true;
            case "/network": Console.Write("SUBNET  192.168.8.0/22"); return true;
            case "create":
                File.WriteAllText(Path.Combine(folder, "note.txt"), args.Contains("--content-file") ? File.ReadAllText(Value("--content-file")) : Value("--content"));
                Console.Write("{\"id\":7}");
                return true;
            case "/scan":
                // The late scans run side by side and would write over each other. Nothing reads this file then.
                if (mode != "late") File.WriteAllText(Path.Combine(folder, "scan.txt"), string.Join(' ', args));
                if (mode == "late") Thread.Sleep(TimeSpan.FromSeconds(int.Parse(Value("/timeout"), System.Globalization.CultureInfo.InvariantCulture) + 12));
                if (mode is "partial" or "cut" or "nothing")
                {
                    Console.Error.WriteLine("Operation timed out after " + Value("/timeout") + " seconds.");
                    Environment.ExitCode = 1;
                }
                if (mode is "stopped" or "stopped empty")
                {
                    // The words and the exit code of KillerScan 2.0.2 (its commits 1e272ca8 and 12aba5fb).
                    Console.Error.WriteLine("Operation timed out after " + Value("/timeout") + " seconds, 43% through, while it was "
                        + (mode == "stopped" ? "checking the devices it found. It had found 2 devices by then. 1 of them wasn't checked yet, so its details are missing: 192.168.8.11." : "still looking for devices. It had found no devices by then.")
                        + " A longer /timeout scans the whole range." + (args.Contains("/location") ? " The run isn't in the history of Office, because it isn't a whole scan." : ""));
                    Environment.ExitCode = 4;
                    if (mode == "stopped empty" && !args.Contains("/export")) { Console.Write("[]"); return true; }
                }
                if (mode == "quiet partial") Console.Error.WriteLine("Operation timed out after " + Value("/timeout") + " seconds.");
                if (mode == "fails")
                {
                    Console.Error.WriteLine("Error: the adapter went away.");
                    Environment.ExitCode = 1;
                }
                if (mode == "nothing") return true;
                if (args.Contains("/export")) { if (mode != "cut") File.WriteAllText(Value("/export"), "<!doctype html><title>KillerScan report</title>"); }
                else Console.Write(mode == "cut" ? Devices[..60] : Devices);
                return true;
        }
        return false;
    }

    public static async Task RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "killermcp-scan-time-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        using var allowed = TestOutputRoot.Allow(root);
        Environment.SetEnvironmentVariable(FolderVariable, root);
        Environment.SetEnvironmentVariable(ModeVariable, "works");
        try
        {
            var app = Environment.ProcessPath!;
            var tools = IntegrationAdapter.Create(app, null, null, app, null, new IntegrationPdfOptions { EdgePath = app, TemporaryRoot = root })
                .Concat(await KillerScanAdapter.CreateAsync(app)).ToDictionary(tool => tool.Tool.Name);
            var serial = 0;
            async Task<AppCallResult> Call(string mode, string name, string? target = null, object? timeout = null)
            {
                Environment.SetEnvironmentVariable(ModeVariable, mode);
                foreach (var old in new[] { "page.html", "note.txt", "scan.txt" }) File.Delete(Path.Combine(root, old));
                var input = new Dictionary<string, object>();
                if (target is not null) input["target"] = target;
                if (timeout is not null) input["timeout"] = timeout;
                if (name.Contains("_export_", StringComparison.Ordinal)) input["output"] = Path.Combine(root, ++serial + (name.EndsWith("_pdf", StringComparison.Ordinal) ? ".pdf" : ".html"));
                return await tools[name].CallAsync(JsonSerializer.SerializeToElement(input), CancellationToken.None);
            }
            string Arguments() => File.ReadAllText(Path.Combine(root, "scan.txt"));
            string[] reports = ["killerscan_export_report_pdf", "killerscan_export_report_html", "killerscan_save_report_note"];

            foreach (var name in reports)
            {
                foreach (var (target, seconds) in new (string?, int)[] { ("192.168.8.5", 60), ("192.168.8.0/24", 60), ("192.168.8.0/23", 120), ("192.168.8.0/22", 180), (null, 180) })
                {
                    var result = await Call("works", name, target);
                    Require(!result.IsError && Arguments().Contains($"/timeout {seconds} ", StringComparison.Ordinal), $"{name} on {target ?? "the local network"} did not get {seconds} seconds: {result.Text}");
                    Require(name.EndsWith("_note", StringComparison.Ordinal) || !JsonDocument.Parse(result.Text).RootElement.GetProperty("timedOut").GetBoolean(), name + " calls a finished scan incomplete: " + result.Text);
                }
                Require(!(await Call("works", name, "192.168.8.0/22", 45)).IsError && Arguments().Contains("/timeout 45 ", StringComparison.Ordinal), name + " did not pass the timeout on.");
                foreach (var refused in new object[] { 9, 301, "60", 60.5 })
                {
                    var result = await Call("works", name, "192.168.8.5", refused);
                    Require(result.IsError && result.Text.Contains("10 to 300", StringComparison.Ordinal) && !File.Exists(Path.Combine(root, "scan.txt")), $"{name} accepted a timeout of {refused}: {result.Text}");
                }
                var limits = tools[name].Tool.InputSchema["properties"]!["timeout"]!;
                Require(limits["minimum"]!.GetValue<int>() == 10 && limits["maximum"]!.GetValue<int>() == 300 && limits["default"] is null && limits["description"]!.GetValue<string>().Contains("180", StringComparison.Ordinal), name + " does not describe its timeout: " + limits.ToJsonString());
            }
            Console.WriteLine("PASS scan reports take a timeout, and larger ranges get more time without one");

            foreach (var mode in new[] { "partial", "quiet partial", "stopped" })
            {
                var direct = await Call(mode, "killerscan_scan_network", "192.168.8.0/24");
                Require(!direct.IsError && JsonDocument.Parse(direct.Text).RootElement is var answer && answer.GetProperty("devices").GetArrayLength() == 2 && answer.GetProperty("timedOut").GetBoolean(), "A scan that ran out of time lost its devices: " + direct.Text);
                var pdf = await Call(mode, "killerscan_export_report_pdf", "192.168.8.0/24");
                Require(!pdf.IsError && JsonDocument.Parse(pdf.Text).RootElement.GetProperty("timedOut").GetBoolean() && File.ReadAllText(Path.Combine(root, "page.html")) is var page && page.Contains("192.168.8.11", StringComparison.Ordinal) && page.Contains("ran out of time after 60 seconds", StringComparison.Ordinal), "The PDF report lost devices or does not say that some may be missing: " + pdf.Text);
                var html = await Call(mode, "killerscan_export_report_html", "192.168.8.0/24");
                Require(!html.IsError && JsonDocument.Parse(html.Text).RootElement is var saved && saved.GetProperty("timedOut").GetBoolean() && File.Exists(saved.GetProperty("output").GetString()), "The HTML report was thrown away: " + html.Text);
                var note = await Call(mode, "killerscan_save_report_note", "192.168.8.0/24");
                Require(!note.IsError && File.ReadAllText(Path.Combine(root, "note.txt")) is var text && text.Contains("192.168.8.11", StringComparison.Ordinal) && text.Contains("ran out of time after 60 seconds", StringComparison.Ordinal), "The note lost devices or does not say that some may be missing: " + note.Text);
            }
            // KillerScan names the devices it had no time to check. Without that, their missing ports and names read as a result.
            foreach (var name in reports.Append("killerscan_scan_network"))
            {
                var stopped = await Call("stopped", name, "192.168.8.0/24");
                Require(!stopped.IsError && JsonDocument.Parse(stopped.Text).RootElement.TryGetProperty("scanNote", out var said) && said.GetString()!.Contains("details are missing: 192.168.8.11", StringComparison.Ordinal), name + " does not say which devices were not checked: " + stopped.Text);
                var whole = await Call("works", name, "192.168.8.0/24");
                Require(!whole.IsError && !whole.Text.Contains("scanNote", StringComparison.Ordinal), name + " has a note about a finished scan: " + whole.Text);
                var empty = await Call("stopped empty", name, "192.168.8.0/24");
                Require(!empty.IsError && empty.Text.Contains("found no devices", StringComparison.Ordinal), name + " fails when the time ran out before the first device: " + empty.Text);
            }
            await Call("stopped", "killerscan_export_report_pdf", "192.168.8.0/24");
            Require(File.ReadAllText(Path.Combine(root, "page.html")).Contains("details are missing: 192.168.8.11", StringComparison.Ordinal), "The PDF report does not name the device that was not checked.");
            await Call("stopped", "killerscan_save_report_note", "192.168.8.0/24");
            Require(File.ReadAllText(Path.Combine(root, "note.txt")).Contains("details are missing: 192.168.8.11", StringComparison.Ordinal), "The note does not name the device that was not checked.");

            // KillerScan records only whole scans in a Location's history.
            foreach (var (mode, saved) in new[] { ("works", "true"), ("stopped", "false") })
            {
                Environment.SetEnvironmentVariable(ModeVariable, mode);
                var located = await tools["killerscan_scan_network"].CallAsync(JsonSerializer.SerializeToElement(new { target = "192.168.8.0/24", location = "Office" }), CancellationToken.None);
                Require(!located.IsError && JsonDocument.Parse(located.Text).RootElement.GetProperty("saved").GetRawText() == saved, $"A scan into a Location ({mode}) does not report saved as {saved}: {located.Text}");
            }
            foreach (var name in reports.Append("killerscan_scan_network"))
            {
                foreach (var mode in new[] { "nothing", "cut" })
                {
                    var result = await Call(mode, name, "192.168.8.0/24");
                    Require(result.IsError && result.Text.Contains("timed out after 60 seconds", StringComparison.Ordinal) && result.Text.Contains("longer timeout", StringComparison.Ordinal), $"{name} does not say what to do after a timeout ({mode}): {result.Text}");
                }
                var failed = await Call("fails", name, "192.168.8.0/24");
                Require(failed.IsError && failed.Text.Contains("adapter went away", StringComparison.Ordinal), name + " took a failed scan for a finished one: " + failed.Text);
            }
            Console.WriteLine("PASS devices found before the time ran out are kept, and the report says it is incomplete");

            // KillerScan stops a scan itself. What it hands over after that still has to arrive.
            Environment.SetEnvironmentVariable(ModeVariable, "late");
            var late = await Task.WhenAll(reports.Append("killerscan_scan_network").Select(async name =>
            {
                var input = new Dictionary<string, object> { ["target"] = "192.168.8.5", ["timeout"] = 10 };
                if (name.Contains("_export_", StringComparison.Ordinal)) input["output"] = Path.Combine(root, "late-" + name + (name.EndsWith("_pdf", StringComparison.Ordinal) ? ".pdf" : ".html"));
                try { return (name, result: await tools[name].CallAsync(JsonSerializer.SerializeToElement(input), CancellationToken.None)); }
                catch (TimeoutException exception) { return (name, result: new AppCallResult(exception.Message, true)); }
            }));
            Require(late.All(item => !item.result.IsError), "A late answer was thrown away: " + string.Join(" | ", late.Where(item => item.result.IsError).Select(item => item.name + ": " + item.result.Text)));
            Console.WriteLine("PASS an answer that comes 12 seconds after the time limit is used");
        }
        finally
        {
            Environment.SetEnvironmentVariable(ModeVariable, null);
            Environment.SetEnvironmentVariable(FolderVariable, null);
            Directory.Delete(root, true);
        }
    }

    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
