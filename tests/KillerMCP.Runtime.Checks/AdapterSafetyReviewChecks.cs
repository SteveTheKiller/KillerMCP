using KillerMCP;
using System.Text.Json;

internal static class AdapterSafetyReviewChecks
{
    private const string FixtureVariable = "KILLERMCP_ADAPTER_REVIEW_FIXTURE";

    public static bool Serve(string[] args)
    {
        if (Environment.GetEnvironmentVariable(FixtureVariable) != "1") return false;
        if (args.SequenceEqual(["--help"]))
        {
            Console.Write("search <folder> [--max-seconds 1..3600] list <folder> info <path> read <file> processes [ services [ --detail --filter events <Application|System|Security> [--filter <text>] [--level Critical|Error] registry < hash <file> drives storage < --max-seconds\nKillerShot command line\nmonitors\nwindows [--limit\ncapture [options]\nrecord --seconds\nrecent [options]\nopen <image>\nsettings\ntext --languages\nqr\nrecording\nedit\n"); return true;
        }
        if (args[0] == "version") { Console.Write("1.1.1"); return true; }
        if (args[0] == "processes")
        {
            var filter = Array.IndexOf(args, "--filter");
            var rows = new[]
            {
                new { pid = 42, name = "fixture", path = @"C:\fixture.exe", commandLine = "fixture --password hunter-secret --mode status" },
                new { pid = 43, name = "long-fixture", path = @"C:\fixture.exe", commandLine = new string('x', 2000) + " match-beyond-cut --password hunter-secret" }
            };
            Console.Write(JsonSerializer.Serialize(new { processes = rows.Where(row => filter < 0 || row.commandLine.Contains(args[filter + 1], StringComparison.OrdinalIgnoreCase) || row.name.Contains(args[filter + 1], StringComparison.OrdinalIgnoreCase)).ToArray(), limitReached = true })); return true;
        }
        if (args[0] == "events")
        {
            // Scans, stops and reports its limits the way KillerShell does.
            string? Option(string name) => Array.IndexOf(args, name) is >= 0 and var at ? args[at + 1] : null;
            var limit = int.Parse(Option("--limit")!, System.Globalization.CultureInfo.InvariantCulture);
            // The System log is longer than the 100 entries that the adapter reads for a filter.
            var log = Enumerable.Range(0, args[1] == "System" ? 150 : 6).Select(number => number < 3 ? "Password=events-secret; ordinary" : "plain entry " + number)
                .Select(message => new { id = 7, provider = "Fixture", message, level = Option("--level") ?? "" }).ToArray();
            var matched = log.Where(row => Option("--filter") is not { } text || row.message.Contains(text, StringComparison.OrdinalIgnoreCase)).ToArray();
            var more = matched.Length > limit;
            Console.Write(JsonSerializer.Serialize(new { events = matched.Take(limit), limitReached = more, scanLimitReached = !more }));
            return true;
        }
        if (args[0] == "registry") { Console.Write("{\"values\":[{\"name\":\"ApiToken\",\"data\":\"registry-secret\"},{\"name\":\"Connection\",\"data\":\"Password=connection-secret; ordinary\"}]}"); return true; }
        if (args[0] == "capture") { Console.Write(JsonSerializer.Serialize(new { path = @"C:\fixture.png", arguments = args })); return true; }
        if (args[0] == "storage")
        {
            Console.Write(JsonSerializer.Serialize(new
            {
                path = args[1], totalBytes = 400,
                topFolders = new[] { new { path = args[1] + @"\Documents", bytes = 100 }, new { path = args[1] + @"\.ssh", bytes = 100 } },
                topFiles = new[] { new { path = args[1] + @"\big.iso", bytes = 100 }, new { path = Path.Combine(KillerBenchSettings.Folder, "config.json"), bytes = 100 } },
            }));
            return true;
        }
        if (args[0] == "hash") { Thread.Sleep(11000); Console.Write("{\"hash\":\"fixture-sha256\"}"); return true; }
        if (args[0] == "search") { Console.Write(JsonSerializer.Serialize(new { results = new[] { new { path = args[1] + @"\match.txt" }, new { path = args[1] + @"\app\.env" }, new { path = Path.Combine(KillerBenchSettings.Folder, "killermcp-settings-fixture.json") } }, stoppedEarly = args.Contains("--max-seconds") })); return true; }
        if (args.SequenceEqual(["/help"]))
        {
            Console.Write("killerscan network killerscan locations /scan [targets] /probe <IPv4> /vendor <MAC> /ping <target> /trace <target> /diagnose <target> /watch <targets> /location <name|id> /max-seconds <n>");
            return true;
        }
        if (args[0] is "/ping" or "/trace" or "/diagnose" or "/watch")
        {
            Console.Write(JsonSerializer.Serialize(new { reachable = false, samples = Array.Empty<object>(), stoppedEarly = args.Contains("/max-seconds"), arguments = args })); Environment.ExitCode = 3; return true;
        }
        if (args[0] == "/vendor") { Console.Write("Unknown"); Environment.ExitCode = 3; return true; }
        if (args[0] == "/locations") { Console.Write("[{\"id\":\"saved-public-id\",\"name\":\"Saved Public\",\"lastTargets\":\"203.0.113.0/24\"},{\"id\":\"saved-range-id\",\"name\":\"Saved Range\",\"lastTargets\":\"203.0.114.10-50\"}]"); return true; }
        if (args[0] is "/scan" or "/probe") { Console.Write("[]"); return true; }
        if (args[0] == "/network") { Console.Write("SUBNET  192.168.1.0/24"); return true; }
        Console.Error.Write("Unsupported adapter review fixture command"); Environment.ExitCode = 2; return true;
    }

    private static async Task<AppCallResult> Call(IReadOnlyList<AppAdapter> tools, string name, object input)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(input));
        return await tools.Single(item => item.Tool.Name == name).CallAsync(document.RootElement, CancellationToken.None);
    }

    public static async Task RunAsync()
    {
        var previous = Environment.GetEnvironmentVariable(FixtureVariable);
        Environment.SetEnvironmentVariable(FixtureVariable, "1");
        try
        {
            var tools = await KillerScanAdapter.CreateAsync(Environment.ProcessPath!);
            // Diagnose opens TCP connections, so it keeps to private, link-local, CGNAT and loopback hosts,
            // including a hostname that resolves to a public address.
            foreach (var target in new[] { "8.8.8.8", "203.0.113.7", "example.com", "dns.google" })
                if (!(await Call(tools, "killerscan_diagnose_host", new { target })).IsError) throw new InvalidOperationException("Diagnose accepted the public target " + target + ".");
            foreach (var target in new[] { "10.0.0.1", "192.168.1.1", "100.64.0.1", "127.0.0.1", "localhost" })
                if ((await Call(tools, "killerscan_diagnose_host", new { target })).IsError) throw new InvalidOperationException("Diagnose refused the local target " + target + ".");
            Console.WriteLine("PASS diagnose keeps to private and local hosts");
            foreach (var (name, down) in new[] { ("killerscan_ping", "8.8.8.8"), ("killerscan_trace_route", "8.8.8.8"), ("killerscan_diagnose_host", "192.168.1.1") })
            {
                var result = await Call(tools, name, new { target = down });
                if (result.IsError || !result.Text.Contains("false")) throw new InvalidOperationException(name + " discarded the down-target JSON.");
            }
            var watch = await Call(tools, "killerscan_watch_hosts", new { targets = new[] { "8.8.8.8" } });
            if (watch.IsError || !watch.Text.Contains("samples")) throw new InvalidOperationException("Watch discarded down-target samples.");
            Console.WriteLine("PASS down-target JSON for ping, trace, diagnose and watch");
            var vendor = await Call(tools, "killerscan_mac_vendor", new { mac = "00:11:22:33:44:55" });
            if (vendor.IsError || !vendor.Text.Contains("Unknown")) throw new InvalidOperationException("An unknown MAC vendor was reported as failure.");
            Console.WriteLine("PASS unknown MAC vendor");
            foreach (var name in new[] { "killerscan_scan_network", "killerscan_probe_host" })
            {
                if (!(await Call(tools, name, new { target = "8.8.8.8" })).IsError) throw new InvalidOperationException(name + " accepted an unsaved public target.");
                if (!(await Call(tools, name, new { target = "8.8.8.8", location = "invented" })).IsError) throw new InvalidOperationException(name + " accepted an invented Location bypass.");
                if (!(await Call(tools, name, new { target = "8.8.8.8", location = "Saved Public" })).IsError) throw new InvalidOperationException(name + " accepted a public target outside its saved Location.");
                if ((await Call(tools, name, new { target = "203.0.113.7", location = "Saved Public" })).IsError) throw new InvalidOperationException(name + " refused a verified saved target.");
                if ((await Call(tools, name, new { target = "203.0.114.11", location = "Saved Range" })).IsError) throw new InvalidOperationException(name + " refused the native short-range syntax in a saved Location.");
                foreach (var target in new[] { "10.0.0.1", "172.16.0.1", "192.168.1.1", "169.254.1.1", "100.64.0.1" })
                    if ((await Call(tools, name, new { target })).IsError) throw new InvalidOperationException(name + " refused an approved private target.");
            }
            Console.WriteLine("PASS private and verified saved-Location scan boundaries");
            var shell = await KillerShellAdapter.CreateAsync(Environment.ProcessPath!);
            var hidden = await Call(shell, "killershell_list_processes", new { detail = true, filter = "hunter-secret" });
            if (hidden.IsError || JsonDocument.Parse(hidden.Text).RootElement.GetProperty("processes").GetArrayLength() != 0)
                throw new InvalidOperationException("The process filter disclosed a masked secret.");
            var visible = await Call(shell, "killershell_list_processes", new { detail = true, filter = "status" });
            if (visible.IsError || visible.Text.Contains("hunter-secret") || JsonDocument.Parse(visible.Text).RootElement.GetProperty("processes").GetArrayLength() != 1)
                throw new InvalidOperationException("Masked process filtering lost a visible match.");
            var longMatch = await Call(shell, "killershell_list_processes", new { detail = true, filter = "match-beyond-cut" });
            if (longMatch.IsError || JsonDocument.Parse(longMatch.Text).RootElement.GetProperty("processes").GetArrayLength() != 1)
                throw new InvalidOperationException("Process filtering lost a nonsecret match beyond the display truncation.");
            Console.WriteLine("PASS process filters run after masking");
            var found = await Call(shell, "killershell_read_event_log", new { log = "Application", filter = "ORDINARY", level = "Error" });
            if (found.IsError || !found.Text.Contains("ordinary") || !found.Text.Contains("\"level\":\"Error\"")) throw new InvalidOperationException("An event filter or level was lost: " + found.Text);
            foreach (var limit in new[] { 1, 2, 50 })
            {
                var probed = await Call(shell, "killershell_read_event_log", new { log = "Application", filter = "events-secret", limit });
                var missed = await Call(shell, "killershell_read_event_log", new { log = "Application", filter = "no-such-text", limit });
                if (probed.IsError || probed.Text != missed.Text) throw new InvalidOperationException("The event filter disclosed a masked secret: " + probed.Text);
            }
            var cut = JsonDocument.Parse((await Call(shell, "killershell_read_event_log", new { log = "Application", filter = "ordinary", limit = 2 })).Text).RootElement;
            if (cut.GetProperty("events").GetArrayLength() != 2 || !cut.GetProperty("limitReached").GetBoolean()) throw new InvalidOperationException("A cut event list did not say so: " + cut);
            // limitReached means more matches than asked for. scanLimitReached means rows that nobody looked at.
            foreach (var (tool, property, input, rows, limitReached, scanLimitReached) in new (string, string, object, int, bool, bool)[]
            {
                ("killershell_read_event_log", "events", new { log = "System", filter = "no-such-text" }, 0, false, true),
                ("killershell_read_event_log", "events", new { log = "System", filter = "ordinary", limit = 3 }, 3, false, true),
                ("killershell_read_event_log", "events", new { log = "System", filter = "ordinary", limit = 2 }, 2, true, true),
                ("killershell_list_processes", "processes", new { detail = true, filter = "no-such-text" }, 0, false, true),
                ("killershell_list_processes", "processes", new { detail = true, filter = "fixture", limit = 1 }, 1, true, true),
            })
            {
                var answer = await Call(shell, tool, input);
                if (answer.IsError) throw new InvalidOperationException(tool + " failed: " + answer.Text);
                var limits = JsonDocument.Parse(answer.Text).RootElement;
                if (limits.GetProperty(property).GetArrayLength() != rows || limits.GetProperty("limitReached").GetBoolean() != limitReached
                    || !limits.TryGetProperty("scanLimitReached", out var scan) || scan.GetBoolean() != scanLimitReached)
                    throw new InvalidOperationException(tool + " gave the wrong limits for " + input + ": " + answer.Text);
            }
            Console.WriteLine("PASS a filter tells more matches from rows it didn't look at");
            foreach (object bad in new object[] { new { log = "Application", level = "Loud" }, new { log = "Application", filter = "--level" }, new { log = "Application", filter = 4 } })
                if (!(await Call(shell, "killershell_read_event_log", bad)).IsError) throw new InvalidOperationException("The event log accepted bad input " + bad);
            Console.WriteLine("PASS event filters run after masking");
            var events = await Call(shell, "killershell_read_event_log", new { log = "Application" });
            var registry = await Call(shell, "killershell_read_registry_key", new { path = @"HKEY_CURRENT_USER\Software\Fixture" });
            if (events.IsError || registry.IsError || events.Text.Contains("events-secret") || registry.Text.Contains("registry-secret") || registry.Text.Contains("connection-secret"))
                throw new InvalidOperationException("Registry or event output disclosed likely secrets.");
            if (!events.Text.Contains("ordinary") || !registry.Text.Contains("ordinary")) throw new InvalidOperationException("Masking removed ordinary result text.");
            // Keys that hold saved sessions, recent paths and machine secrets are refused before KillerShell runs.
            foreach (var key in new[]
            {
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\RunMRU", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\TypedPaths",
                @"hkcu/software/microsoft/windows/currentversion/explorer/RecentDocs", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\ComDlg32\OpenSavePidlMRU",
                @"HKCU\Software\Microsoft\Terminal Server Client\Servers", @"HKCU\Software\SimonTatham\PuTTY\Sessions\prod", @"HKCU\Software\Martin Prikryl\WinSCP 2\Sessions",
                @"HKLM\SAM", @"HKEY_LOCAL_MACHINE\SECURITY\Policy", @"HKLM\SYSTEM\CurrentControlSet\Control\Lsa", @"HKLM\SYSTEM\ControlSet002\Control\Lsa\JD", @"HKEY_USERS\S-1-5-21-1-2-3-1001\Software\Microsoft\Windows\CurrentVersion\Explorer\RunMRU",
            })
            {
                var refused = await Call(shell, "killershell_read_registry_key", new { path = key });
                if (!refused.IsError || refused.Text.Contains("Fixture") || refused.Text.Contains("ordinary")) throw new InvalidOperationException("Registry read accepted the protected key " + key + ".");
            }
            if ((await Call(shell, "killershell_read_registry_key", new { path = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" })).IsError) throw new InvalidOperationException("Registry read refused an ordinary Explorer key.");
            if ((await Call(shell, "killershell_read_registry_key", new { path = @"HKLM\SYSTEM\ControlSet002\Control\Print" })).IsError) throw new InvalidOperationException("Registry read refused an ordinary control set key.");
            // A storage report on an ordinary root still runs, without naming anything inside a protected folder.
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var storage = await KillerShellAdapter.StorageAsync(Environment.ProcessPath!, JsonSerializer.SerializeToElement(new { path = home }), true, CancellationToken.None);
            if (storage.IsError) throw new InvalidOperationException("The storage report refused the home folder: " + storage.Text);
            using (var report = JsonDocument.Parse(storage.Text))
            {
                if (storage.Text.Contains(".ssh", StringComparison.Ordinal) || storage.Text.Contains("config.json", StringComparison.Ordinal)) throw new InvalidOperationException("The storage report named a protected file or folder.");
                if (report.RootElement.GetProperty("topFolders").GetArrayLength() != 1 || report.RootElement.GetProperty("topFiles").GetArrayLength() != 1) throw new InvalidOperationException("The storage report lost an ordinary row.");
                if (report.RootElement.GetProperty("protectedRowsOmitted").GetInt32() != 2) throw new InvalidOperationException("The storage report did not say how many rows it left out.");
            }
            var settingsSearch = await Call(shell, "killershell_search_files", new { root = Path.GetTempPath().TrimEnd('\\'), name = "*" });
            if (settingsSearch.IsError) throw new InvalidOperationException("A name search of an ordinary folder failed: " + settingsSearch.Text);
            if (settingsSearch.Text.Contains("killermcp-settings-fixture", StringComparison.Ordinal)) throw new InvalidOperationException("A name search listed a file in the KillerMCP settings folder.");
            Console.WriteLine("PASS storage reports and name searches leave out protected folders");
            Console.WriteLine("PASS registry and event secret masking and protected registry keys");
            var shot = await KillerShotAdapter.CreateAsync(Environment.ProcessPath!);
            var capture = await Call(shot, "killershot_capture_monitor", new { });
            if (capture.IsError || capture.Text.Contains("--no-shutter")) throw new InvalidOperationException("Agent capture forced the shutter off.");
            if (!shot.Single(item => item.Tool.Name == "killershot_record").Tool.Description.Contains("room", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Recording does not explain room audio.");
            Console.WriteLine("PASS capture shutter preference and recording audio description");
            // The report workflows run the same LAN scan as killerscan_scan_network, so they say they reach the network too.
            var workflows = IntegrationAdapter.Create(Environment.ProcessPath, null, null, Environment.ProcessPath, null, new IntegrationPdfOptions { EdgePath = Environment.ProcessPath }).ToDictionary(item => item.Tool.Name);
            foreach (var name in new[] { "killerscan_export_report_html", "killerscan_export_report_pdf", "killerscan_save_report_note" })
                if (!ToolSafetyChecks.Hints(workflows[name]).GetProperty("openWorldHint").GetBoolean()) throw new InvalidOperationException(name + " scans the network but is not marked open-world.");
            KillerMCP.Services.Mcp.ToolRegistry.SetAdapters([.. tools, .. shell, .. shot]);
            if (KillerMCP.Services.Mcp.ToolRegistry.Tools.Length < 100) throw new InvalidOperationException("Annotation coverage selected no meaningful tool set.");
            foreach (var adapter in (AppAdapter[])[.. tools, .. shell, .. shot])
            {
                var entry = JsonSerializer.SerializeToElement(KillerMCP.Services.Mcp.ToolRegistry.Tools.Single(tool => KillerMCP.Services.Mcp.ToolSession.NameOf(tool) == adapter.Tool.Name));
                if (entry.GetProperty("annotations").GetRawText() != ToolSafetyChecks.Hints(adapter).GetRawText()) throw new InvalidOperationException(adapter.Tool.Name + " is listed with other annotations than it declares.");
            }
            Console.WriteLine("PASS app tools are listed with the annotations they declare");
            using var registryInput = JsonDocument.Parse(JsonSerializer.Serialize(new { name = "killershell_read_registry_key", arguments = new { path = @"HKEY_CURRENT_USER\Software\Fixture" } }));
            var registryCall = JsonSerializer.SerializeToElement(await KillerMCP.Services.Mcp.ToolRegistry.CallAsync(registryInput.RootElement, new JsonSerializerOptions()));
            if (registryCall.GetProperty("isError").GetBoolean()) throw new InvalidOperationException("The host treated a registry key as a filesystem path.");
            Console.WriteLine("PASS registry key exemption through the host call path");
            var root = Environment.GetEnvironmentVariable("KILLERMCP_ADAPTER_CHECK_ROOT") ?? throw new InvalidOperationException("Set KILLERMCP_ADAPTER_CHECK_ROOT to an owned scratch folder.");
            Directory.CreateDirectory(root);
            var largeFile = Path.Combine(root, "hash-fixture.bin");
            using (var file = new FileStream(largeFile, FileMode.CreateNew)) file.SetLength(64L * 1024 * 1024);
            try
            {
                var hash = await Call(shell, "killershell_hash_file", new { path = largeFile });
                if (hash.IsError || !hash.Text.Contains("fixture-sha256")) throw new InvalidOperationException("Hashing kept the directory-list timeout for a large file.");
            }
            finally { File.Delete(largeFile); }
            Console.WriteLine("PASS file-size-aware hashing deadline");
            var search = await Call(shell, "killershell_search_files", new { root, content = "needle" });
            if (search.IsError || !JsonDocument.Parse(search.Text).RootElement.GetProperty("stoppedEarly").GetBoolean()) throw new InvalidOperationException("The search adapter did not request or preserve bounded partial results.");
            var hits = JsonDocument.Parse(search.Text).RootElement.GetProperty("results");
            if (hits.GetArrayLength() != 1 || hits[0].GetProperty("path").GetString()!.EndsWith(".env", StringComparison.Ordinal)) throw new InvalidOperationException("Search returned a match inside a .env file.");
            var maximalWatch = await Call(tools, "killerscan_watch_hosts", new { targets = Enumerable.Range(1, 16).Select(i => "192.168.1." + i).ToArray(), count = 20, interval = 10 });
            using var watchResult = JsonDocument.Parse(maximalWatch.Text);
            var arguments = watchResult.RootElement.GetProperty("arguments").EnumerateArray().Select(value => value.GetString()).ToArray();
            var at = Array.IndexOf(arguments, "/max-seconds");
            if (maximalWatch.IsError || at < 0 || arguments[at + 1] != "579" || !watchResult.RootElement.GetProperty("stoppedEarly").GetBoolean()) throw new InvalidOperationException("The watch adapter did not budget for all targets and retain partial samples.");
            Console.WriteLine("PASS search and maximal watch bounded partial-result contracts");
        }
        finally { Environment.SetEnvironmentVariable(FixtureVariable, previous); }
    }
}
