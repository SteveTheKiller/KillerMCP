using KillerMCP;
using System.Text.Json;

if (args.SequenceEqual(["--review-adapter-095"])) { await Adapter095Checks.RunAsync(); return; }
if (Adapter095Checks.Serve(args)) return;
if (AiAppChecks.Serve(args)) return;
if (await NativeHostFixture.TryRunAsync(args)) return;
if (await UacConsentReviewChecks.ServeAsync(args)) return;
if (args.SequenceEqual(["--review-uac-consent"])) { await UacConsentReviewChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-uac-live"])) { await UacConsentReviewChecks.RunLiveAsync(); return; }
if (ChildInputReviewChecks.Serve(args)) return;
if (ReleaseGapReviewChecks.Serve(args)) return;
if (args.SequenceEqual(["--review-release-gaps"])) { await ReleaseGapReviewChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-update-flavor"])) { await UpdateFlavorReviewChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-open-questions"])) { await OpenQuestionReviewChecks.RunAsync(); return; }
if (NotesBridgeReviewChecks.Serve(args)) return;
if (NotesWorkflowReviewChecks.Serve(args)) return;
if (args.SequenceEqual(["--review-notes-staging"])) { await NotesStagingReviewChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-notes-bridge"])) { await NotesBridgeReviewChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-notes-workflows"])) { await NotesWorkflowReviewChecks.RunAsync(); return; }
if (ElevatedOutputReviewChecks.Serve(args)) return;
if (RepairTrustReviewChecks.Serve(args)) return;
if (PdfDataMoveReviewChecks.Serve(args)) return;
if (await ElevatedRepairBridge.TryRunAsync(args)) return;
if (PositionalInputReviewChecks.Serve(args)) return;
if (PdfWithoutEdgeChecks.Serve(args)) return;
if (args.SequenceEqual(["--review-pdf-without-edge"])) { await PdfWithoutEdgeChecks.RunAsync(); return; }
if (args is ["--review-pdf-without-edge-real", var contentFile, var contentFormat, var realOutput]) { await PdfWithoutEdgeChecks.RunRealAsync(contentFile, contentFormat, realOutput); return; }
if (ScanTimeLimitChecks.Serve(args)) return;
if (ScanAnswerChecks.Serve(args)) return;
if (args.SequenceEqual(["--review-scan-answers"])) { await ScanAnswerChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-scan-time-limit"])) { await ScanTimeLimitChecks.RunAsync(); return; }
if (PdfFromPageChecks.Serve(args)) return;
if (IntegrationPdfReviewChecks.Serve(args)) return;
if (PdfOptionReviewChecks.Serve(args)) return;
if (PdfAnswerChecks.Serve(args)) return;
if (args.SequenceEqual(["--review-pdf-answers"])) { await PdfAnswerChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-pdf-options"])) { await PdfOptionReviewChecks.RunAsync(); await PdfAnswerChecks.RunAsync(); return; }
if (ToolResultReviewChecks.Serve(args)) return;
if (args.SequenceEqual(["--review-tool-results"])) { await ToolResultReviewChecks.RunAsync(); return; }
if (AdapterSafetyReviewChecks.Serve(args)) return;
if (args.SequenceEqual(["--review-adapter-safety"])) { await AdapterSafetyReviewChecks.RunAsync(); await ScanAnswerChecks.RunAsync(); await ScanTimeLimitChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-input-probe"])) { await ChildInputReviewChecks.ProbeAsync(); return; }
if (args.SequenceEqual(["--review-child-input"])) { await ChildInputReviewChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-positional-input"]))
{
    await PositionalInputReviewChecks.RunPdfAsync();
    await PositionalInputReviewChecks.RunNotesAsync();
    await PositionalInputReviewChecks.RunBenchAsync();
    return;
}
if (args.SequenceEqual(["--review-pdf-from-page"])) { await PdfFromPageChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-integration-pdf"])) { await IntegrationPdfReviewChecks.RunAsync(); await PdfWithoutEdgeChecks.RunAsync(); await PdfFromPageChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-integration-pdf-real"])) { await IntegrationPdfReviewChecks.RunRealAsync(); return; }
if (args.SequenceEqual(["--review-download-paths"])) { DownloadWriteReviewChecks.Run(); PathPolicyReviewChecks.Run(); ProtectedReadReviewChecks.Run(); return; }
if (args.SequenceEqual(["--review-linux"])) { LinuxReviewChecks.Run(); return; }
if (args.SequenceEqual(["--review-agent-writes"])) { AgentWriteBoundaryChecks.Run(); return; }
if (args.SequenceEqual(["--review-network-tools"])) { await NetworkToolChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-dns-caps"])) { await DnsCapReviewChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-sign-confirm"])) { await SignConfirmReviewChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-data-moves"])) { DataMoveLimitReviewChecks.Run(); await PdfDataMoveReviewChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-repair-trust"])) { ApprovalTextReviewChecks.Run(); RepairTrustReviewChecks.Run(); await ElevatedOutputReviewChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-elevated-request"])) { await ElevatedRequestReviewChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-async"])) { await McpAsyncReviewChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-ai-apps"])) { await AiAppChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-progressive-discovery"])) { await ProgressiveDiscoveryChecks.RunAsync(); await AiAppChecks.RunAsync(); return; }
if (args.SequenceEqual(["--review-tool-safety"])) { ToolSafetyChecks.Run(); return; }
if (args.SequenceEqual(["--review-wrong-input"])) { WrongInputChecks.RunBlockedLog(); WrongInputChecks.Run(); return; }

if (NetworkPathReviewChecks.Serve(args)) return;
if (args.SequenceEqual(["--review-network-path"])) { await NetworkPathReviewChecks.RunAsync(); return; }
if (BenchReadOnlyChecks.Serve(args)) return;
if (args.SequenceEqual(["--bench-readonly"])) { await BenchReadOnlyChecks.RunAsync(); return; }
if (args.SequenceEqual(["--bench-readonly-real"])) { await BenchReadOnlyChecks.RunRealAsync(); return; }

if (Environment.GetEnvironmentVariable("KILLERMCP_REAL_SHOT") is { Length: > 0 } realShot)
{
    string isolated = Environment.GetEnvironmentVariable("KILLERMCP_REAL_SHOT_ROOT") ?? throw new InvalidOperationException("Missing owned Shot test directory");
    var response = await ProcessRunner.RunAsync(realShot, new[] { "--selftest-cli-safety", isolated, "account" }.Concat(args), TimeSpan.FromSeconds(150), 262144, CancellationToken.None);
    Console.Write(response.StandardOutput);
    Console.Error.Write(response.StandardError);
    Environment.ExitCode = response.ExitCode;
    return;
}

// Stands in for an app that never answers, so the host checks can show it is left out.
if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_HANG") == "1") Thread.Sleep(Timeout.Infinite);

if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_BENCH") == "1")
{
    var bench = Environment.GetCommandLineArgs().Skip(1).ToArray();
    var execute = bench.Contains("--execute");
    if (bench.SequenceEqual(["help"])) { Console.WriteLine("killerbench-cli full-scan [--recipes ID[,ID]] [--json]"); return; }
    if (bench.SequenceEqual(["capabilities"])) { Environment.ExitCode = 2; return; }
    if (bench.SequenceEqual(["vitals-check"])) { Console.Write(JsonSerializer.Serialize(new { name = "Vitals", state = "Clear" })); return; }
    if (bench.Length == 2 && bench[0] == "update-code") { Console.Write(JsonSerializer.Serialize(new { code = bench[1], meaning = "Fixture" })); return; }
    if (bench.SequenceEqual(["recipes"]))
    {
        Console.Write(JsonSerializer.Serialize(new object[]
        {
            new { id = "printing.spooler", title = "Print Spooler availability", dependencies = Array.Empty<string>(), canAutoExecute = true, requiresExplicitOptions = false, diagnosticOnly = false, recoveryContract = "ExactServiceState", effects = "Starts the spooler." },
            new { id = "windows.component-store", title = "Windows component store", dependencies = Array.Empty<string>(), canAutoExecute = true, requiresExplicitOptions = false, diagnosticOnly = false, recoveryContract = "ServicingHealth", effects = "DISM may replace content." },
        }));
        return;
    }
    if (bench.Length > 0 && bench[0] == "full-scan")
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_BENCH_SLOW") == "1") Thread.Sleep(1500);
        Console.Write(JsonSerializer.Serialize(new { outcome = execute || bench.Contains("--auto-repair") ? "Completed" : "Preview", results = new[] { new { title = "Print Spooler availability", state = "Attention", detail = "Fixture finding." } } }));
        return;
    }
    if (bench.Length > 0 && bench[0] == "dhcp-renew") { Console.WriteLine("Preview only."); Console.Write(JsonSerializer.Serialize(new { name = "DHCP leases", state = "Clear" })); return; }
    if (bench.Length > 0 && bench[0] is "dns-cache" or "repair" or "privacy-setting")
    {
        Console.WriteLine("Fixture preamble line.");
        if (execute && Environment.GetEnvironmentVariable("KILLERMCP_FAKE_BENCH_STARTED") is { Length: > 0 } startedFile) File.WriteAllText(startedFile, "started");
        if (execute && Environment.GetEnvironmentVariable("KILLERMCP_FAKE_BENCH_SLOW_REPAIR") == "1") Thread.Sleep(3000);
        if (execute && int.TryParse(Environment.GetEnvironmentVariable("KILLERMCP_FAKE_BENCH_EXIT"), out var exit) && exit != 0)
        {
            Console.Write(JsonSerializer.Serialize(new { outcome = "Failed" }));
            Environment.ExitCode = exit;
            return;
        }
        // Results that exit 0 but do not prove the change, as a broken or newer KillerBench could write them.
        if (execute && Environment.GetEnvironmentVariable("KILLERMCP_FAKE_BENCH_RESULT") is { Length: > 0 } unproven)
        {
            Console.Write(unproven switch { "empty" => "", "malformed" => "{\"outcome\":", "failed" => "{\"outcome\":\"Failed\"}", _ => "{\"outcome\":\"Verified\"}" });
            return;
        }
        // DISM and SFC repairs report in text; the others report a Verified outcome once KillerBench has checked the change.
        if (execute && bench[0] == "repair") { Console.Write("Verification reported no corruption in the checked scope; not an overall health verdict\nJournal: C:\\fixture"); return; }
        Console.Write(JsonSerializer.Serialize(new { outcome = execute ? "Verified" : "Preview", args = bench }));
        return;
    }
    if (bench.SequenceEqual(["dns-cache-recover"])) { Console.Write(JsonSerializer.Serialize(new { outcome = "Recovered" })); return; }
}

if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SHOT") == "1")
{
    var shot = Environment.GetCommandLineArgs().Skip(1).ToArray();
    if (shot.SequenceEqual(["version"])) { Console.WriteLine(Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SHOT_VERSION") ?? "1.1.1"); return; }
    if (shot.Length == 3 && shot[0] == "recording") { Console.Write(JsonSerializer.Serialize(new { sent = shot[1], args = shot })); return; }
    if (shot.Length > 0 && shot[0] == "edit")
    {
        int destination = Array.IndexOf(shot, "--out");
        if (destination < 0) { Environment.ExitCode = 2; return; }
        File.WriteAllText(shot[destination + 1], "edited fixture");
        Console.Write(JsonSerializer.Serialize(new { path = shot[destination + 1], args = shot }));
        return;
    }
    if (shot.SequenceEqual(["text", "--languages", "--json"])) { Console.Write(JsonSerializer.Serialize(new { languages = new[] { new { tag = "en-US", name = "English" } } })); return; }
    if (shot.Length > 0 && shot[0] == "qr") { Console.Write(JsonSerializer.Serialize(new { codes = new[] { new { text = "https://example.com/", link = new { disposition = "Web" } } }, args = shot })); return; }
    if (shot.Length > 0 && shot[0] == "text" && !shot.Contains("--languages")) { Console.Write(JsonSerializer.Serialize(new { text = "Fixture recognized text", args = shot })); return; }
    string? Option(string name) { int i = Array.IndexOf(shot, name); return i >= 0 && i + 1 < shot.Length ? shot[i + 1] : null; }
    if (shot.SequenceEqual(["monitors", "--json"])) { Console.Write(JsonSerializer.Serialize(new { monitors = new[] { new { index = 1, primary = true, left = 0, top = 0, width = 1920, height = 1080 } } })); return; }
    if (shot.Length == 4 && shot[0] == "windows") { Console.Write(JsonSerializer.Serialize(new { windows = new[] { new { handle = "0x10", title = "Fixture", process = "fixture", limit = shot[2] } }, limitReached = false })); return; }
    if (shot.Length > 0 && shot[0] == "capture" && int.TryParse(Option("--delay"), out var delaySeconds) && delaySeconds > 0)
    {
        // Lets the host checks hold a call open, then shows whether cancelling it ended this process.
        Thread.Sleep(TimeSpan.FromSeconds(delaySeconds));
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SHOT_MARK") is { Length: > 0 } mark) File.WriteAllText(mark, "finished");
    }
    if (shot.Length > 0 && shot[0] == "capture" && Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SHOT_ORPHAN") is { Length: > 0 } orphanPid)
    {
        // Leaves a process behind that inherits this one's output and never exits.
        var orphanInfo = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        orphanInfo.Environment["KILLERMCP_FAKE_HANG"] = "1";
        orphanInfo.Environment.Remove("KILLERMCP_FAKE_SHOT_ORPHAN");
        using var orphan = System.Diagnostics.Process.Start(orphanInfo)!;
        File.WriteAllText(orphanPid, orphan.Id.ToString());
    }
    if (shot.Length > 0 && shot[0] == "capture") { Console.Write(JsonSerializer.Serialize(new { path = Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SHOT_NULL_PATH") == "1" ? null : "C:\\fixture.png", mode = Option("--mode"), args = shot })); return; }
    if (shot.Length > 0 && shot[0] == "record") { Console.Write(JsonSerializer.Serialize(new { path = "C:\\fixture.mp4", mode = Option("--mode"), args = shot })); return; }
    if (shot.Length > 2 && shot[0] == "recent" && shot[1] is "--export" or "--copy" or "--open" or "--note" or "--move" or "--delete")
    {
        string action = shot[1][2..];
        Console.Write(action == "export"
            ? JsonSerializer.Serialize(new { index = 1, id = long.Parse(shot[2][3..]), path = Option("--out"), action, args = shot })
            : JsonSerializer.Serialize(new { index = 1, id = long.Parse(shot[2][3..]), action, args = shot }));
        return;
    }
    if (shot.SequenceEqual(["collections", "--json"])) { Console.Write(JsonSerializer.Serialize(new { collections = new[] { new { name = "Camera club", captures = 3 } }, args = shot })); return; }
    if (shot.Length > 2 && shot[0] == "collections") { Console.Write(JsonSerializer.Serialize(new { action = shot[1], collection = shot[^2] == "--yes" ? shot[^3] : shot[^2], args = shot })); return; }
    if (shot.Length >= 4 && shot[0] == "recent") { Console.Write(JsonSerializer.Serialize(new { folder = "C:\\Recent", items = Array.Empty<object>(), limit = shot[2], args = shot })); return; }
    if (shot.Length == 3 && shot[0] == "open") { Console.Write(JsonSerializer.Serialize(new { opened = shot[1] })); return; }
    if (shot.SequenceEqual(["settings", "--json"])) { Console.Write(JsonSerializer.Serialize(new { capture = new { format = "png" } })); return; }
}

if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SHOT") == "1" || Environment.GetEnvironmentVariable("KILLERMCP_FAKE_BENCH") == "1" || Environment.GetEnvironmentVariable("KILLERMCP_FAKE_NOTES") == "1" || Environment.GetEnvironmentVariable("KILLERMCP_FAKE_KILLENDAR") == "1" || Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SHELL") == "1" || Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN") == "1" || Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF") == "1")
{
    var arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();
    if (arguments.SequenceEqual(["/help"]) && Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN") == "1")
    {
        // KillerScan 1.8.2 and later list commands by name; earlier versions list the slash forms.
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_HELP_STYLE") == "modern")
            Console.WriteLine("KillerScan command line\n  killerscan scan [targets]        scan one or several CIDRs, hosts, or ranges\n  killerscan uiscan [targets]      open the interface and begin scanning\n  killerscan probe <IPv4>          deep-probe one host, including ports 1-1024\n  killerscan network               show the detected interface, subnet, gateway, and DNS\n  killerscan vendor <MAC>          look up a MAC address in the offline OUI database\n  killerscan ping <target>         send a bounded set of ICMP checks\n  killerscan trace <target>        trace the network path to an IPv4 target\n  killerscan diagnose <target>     check DNS, ping, route, and TCP ports\n  killerscan watch <targets>       sample up to 16 IPv4 targets for availability\n  killerscan speedtest             run the native KillerSpeed test\n  killerscan version               print the version             /help  show this text");
        // KillerScan 1.9.0 and later also list these scan and probe options.
        else if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_HELP_STYLE") == "options")
            Console.WriteLine("KillerScan command line\r\n  killerscan scan [targets]        scan one or several CIDRs, hosts, or ranges\r\n  killerscan probe <IPv4>          deep-probe one host, including ports 1-1024\r\n  killerscan network               show the detected interface, subnet, gateway, and DNS\r\n  killerscan locations             list saved Locations and their IDs; changes nothing\r\n  killerscan vendor <MAC>          look up a MAC address in the offline OUI database\r\n  killerscan ping <target>         send a bounded set of ICMP checks\r\n  killerscan trace <target>        trace the network path to an IPv4 target\r\n  killerscan diagnose <target>     check DNS, ping, route, and TCP ports\r\n  killerscan watch <targets>       sample up to 16 IPv4 targets for availability\r\n  killerscan speedtest             run the native KillerSpeed test\r\n  /location <name|id>    use and record into a saved Location; without it nothing is saved\r\n  /skip <check,...>      turn checks off: neighbor-cache, arp, icmp, tcp-liveness, dns, mdns, ssdp, ports, http, tls, ssh, snmp, netbios\r\n  /adapter <name|ip>     send every probe from one adapter; only its own network is reachable\r\n");
        // KillerScan 1.9.6 and later answer network and vendor as JSON and read History.
        else if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_HELP_STYLE") == "history")
            Console.WriteLine("KillerScan command line\r\n  killerscan scan [targets]        scan one or several CIDRs, hosts, or ranges\r\n  killerscan probe <IPv4>          deep-probe one host, including ports 1-1024\r\n  killerscan network               show the detected interface, subnet, gateway, and DNS\r\n  killerscan locations             list saved Locations and their IDs; changes nothing\r\n  killerscan history [run]         list saved scans, or show one run's devices\r\n  killerscan vendor <MAC>          look up a MAC address in the offline OUI database\r\n  killerscan ping <target>         send a bounded set of ICMP checks\r\n  killerscan trace <target>        trace the network path to an IPv4 target\r\n  killerscan diagnose <target>     check reverse DNS, ping, route, and TCP ports\r\n  killerscan watch <targets>       sample up to 16 IPv4 targets for availability\r\n  killerscan speedtest             run the native KillerSpeed test\r\n  /location <name|id>    use and record into a saved Location; without it nothing is saved\r\n  /skip <check,...>      turn checks off: neighbor-cache, arp, icmp, tcp-liveness, dns, mdns, ssdp, ports, http, tls, ssh, snmp, netbios\r\n  /adapter <name|ip>     send every probe from one adapter; only its own network is reachable\r\nEXAMPLES\r\n  killerscan network /json\r\n  killerscan vendor 00:11:22:33:44:55 /json\r\n");
        // The first version that takes a speed test measured by another program.
        else if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_HELP_STYLE") == "record")
            Console.WriteLine("KillerScan command line\r\n  killerscan speedtest             run the native KillerSpeed test\r\n  killerscan speedtest --record <file>  save a speed test another program measured in History");
        else Console.WriteLine("/network /scan [targets] /probe <IPv4> /vendor <MAC> /ping <target> /trace <target> /diagnose <target> /watch <targets> /speedtest");
        return;
    }
    if (arguments.SequenceEqual(["/network"]))
    {
        Console.WriteLine($"INTERFACE  Ethernet\nLOCAL IP   192.168.50.10\nSUBNET     {Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_SUBNET") ?? "192.168.50.0/24"}\nGATEWAY    192.168.50.1\nDNS        192.168.50.53");
        return;
    }
    if (arguments.SequenceEqual(["/network", "/json"]))
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_NETWORK_JSON") is { Length: > 0 } networkJson) { Console.Write(networkJson); return; }
        Console.Write("{\"interface\":\"Ethernet\",\"adapter\":\"Intel(R) Ethernet Controller I225-V\",\"localIp\":\"192.168.50.10\",\"subnet\":\"192.168.50.0/24\",\"gateway\":\"192.168.50.1\",\"dns\":\"192.168.50.53\",\"wireless\":false,\"linkSpeed\":2500000000}");
        return;
    }
    if (arguments.Length == 3 && arguments[0] == "/vendor" && arguments[2] == "/json")
    {
        bool unknown = Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_VENDOR_UNKNOWN") == "1";
        Console.Write(JsonSerializer.Serialize(new { mac = arguments[1], vendor = unknown ? "" : "Cisco Systems", known = !unknown }));
        Environment.ExitCode = Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT") is { Length: > 0 } vendorExit ? int.Parse(vendorExit) : unknown ? 3 : 0;
        return;
    }
    if (arguments.Length > 0 && arguments[0] == "/history")
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_ARGS_LOG") is { Length: > 0 } historyLog) File.WriteAllText(historyLog, string.Join(" ", arguments));
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT") is { Length: > 0 } historyExit) { Console.Error.Write("Error: no saved run matches 99."); Environment.ExitCode = int.Parse(historyExit); return; }
        if (arguments.Contains("/compare")) Console.Write("{\"run\":\"2026-11-21T10:13:54.8350707-08:00\",\"baseline\":\"2026-11-20T09:00:00.0000000-08:00\",\"added\":[],\"removed\":[],\"changed\":[]}");
        else if (arguments.Length > 1 && !arguments[1].StartsWith('/')) Console.Write("{\"scannedAt\":\"2026-11-21T10:13:54.8350707-08:00\",\"devices\":[{\"IpAddress\":\"192.168.50.10\"}]}");
        else Console.Write("[{\"number\":1,\"scannedAt\":\"2026-11-21T10:13:54.8350707-08:00\",\"location\":\"Main Office\",\"devices\":2}]");
        return;
    }
    if (arguments.SequenceEqual(["/locations", "/json"]))
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT") is { Length: > 0 } listExit) { Console.Error.Write("Error: Locations are unavailable - the catalog is damaged."); Environment.ExitCode = int.Parse(listExit); return; }
        Console.Write("[{\"id\":\"a1\",\"name\":\"Main Office\",\"customer\":\"Acme\",\"lastTargets\":\"192.168.50.0/24\",\"lastAdapter\":\"\"}]");
        return;
    }
    if (arguments.Length >= 2 && arguments[0] == "/vendor")
    {
        Console.Write("Cisco Systems");
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT") is { Length: > 0 } scanExit) Environment.ExitCode = int.Parse(scanExit);
        return;
    }
    if (arguments.Length > 0 && arguments[0] == "/scan")
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_ARGS_LOG") is { Length: > 0 } scanLog) File.WriteAllText(scanLog, string.Join(" ", arguments));
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_STDERR") is { Length: > 0 } scanNotes) Console.Error.Write(scanNotes);
        // An export writes the report file and prints nothing, the way KillerScan does with /quiet.
        var exportAt = Array.IndexOf(arguments, "/export");
        if (exportAt >= 0)
        {
            if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_NO_EXPORT") != "1") File.WriteAllText(arguments[exportAt + 1], "<!doctype html><title>KillerScan report</title>");
            return;
        }
        Console.Write("[{\"IpAddress\":\"192.168.50.10\",\"Hostname\":\"workstation.example\",\"MacAddress\":\"00:11:22:33:44:55\",\"Vendor\":\"Example Devices\",\"DeviceType\":\"Computer\",\"OpenPortsDisplay\":\"80, 443\"},{\"IpAddress\":\"192.168.50.1\",\"Hostname\":\"gateway.example\",\"MacAddress\":\"00:11:22:33:44:01\",\"Vendor\":\"Example Networks\",\"DeviceType\":\"Router\",\"OpenPortsDisplay\":\"443\"}]");
        return;
    }
    if (arguments.Length > 0 && arguments[0] == "/probe")
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_ARGS_LOG") is { Length: > 0 } probeLog) File.WriteAllText(probeLog, string.Join(" ", arguments));
        Console.Write("[{\"IpAddress\":\"192.168.50.20\",\"Hostname\":\"probe.example\"}]");
        return;
    }
    if (arguments.Length > 2 && arguments[0] == "/speedtest" && arguments[1] == "/record")
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_ARGS_LOG") is { Length: > 0 } recordLog) File.WriteAllText(recordLog, string.Join(" ", arguments[3..]) + "\n" + File.ReadAllText(arguments[2]));
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT") is { Length: > 0 } recordExit) { Console.Error.Write(recordExit == "3" ? "Error: nothing was saved, because no Place knows this network's router. Scan this network in KillerScan once, or name a Place with /place." : "Error: no saved Location is named \"Nowhere\"."); Environment.ExitCode = int.Parse(recordExit); return; }
        Console.Write("{\"kind\":\"speedtest\",\"location\":\"Main Office\"}");
        return;
    }
    if (arguments.Length > 0 && arguments[0] is "/ping" or "/trace" or "/diagnose" or "/watch" or "/speedtest")
    {
        Console.Write(JsonSerializer.Serialize(new { command = arguments[0], ok = true }));
        return;
    }
    if (arguments.SequenceEqual(["--help"]))
    {
        // Fails the first help request only, as an app that is starting or briefly busy can.
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_HELP_FAIL_ONCE") is { Length: > 0 } helpMarker && !File.Exists(helpMarker))
        {
            File.WriteAllText(helpMarker, "failed once");
            Environment.ExitCode = 1;
            return;
        }
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF_HELP_STYLE") == "modern")
        {
            Console.WriteLine("KillerPDF command line usage\nExisting --command forms stay compatible.\n  killerpdf merge <out.pdf> <in1> <in2>\n  killerpdf optimize <in.pdf> <out.pdf>\n  killerpdf split <in.pdf> <outDir>\n  killerpdf export <in.pdf> <out.docx|.md>\n  killerpdf signatures <in.pdf> [--json]\n  killerpdf preflight <in.pdf> [--json]\n  killerpdf verify | /verify");
            return;
        }
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF") == "1") Console.WriteLine("  --merge <out.pdf>\n--extract-pages <in.pdf>\n--split <in.pdf>\n--decrypt <in.pdf>\n--to-image <in.pdf>\n--flatten <in.pdf>\n--print <in.pdf>\n--ocr <in.pdf>\n--batch-resave <in>\n--batch-render <in>\n--rotate-pages <in.pdf>\n--delete-pages <in.pdf>\n--move-pages <in.pdf>\n--insert-blank <in.pdf>\n--duplicate-page <in.pdf>\n--document-info <in.pdf>\n--search-text <in.pdf>\n--preflight <in.pdf>\n--accessibility <in.pdf>\n--pdfua <in.pdf>\n--optimize <in.pdf>\n--number-pages <in.pdf>\n--bates <outDir>\n--booklet <in.pdf>\n--nup <in.pdf>\n--auto-bookmarks <in.pdf>\n--scan-to-text <in.pdf>\n--reverse-pages <in.pdf>\n--fix-orientation <in.pdf>\n--straighten <in.pdf>\n--divide-spreads <in.pdf>\n--rasterize-region <in.pdf>\n--print-production <in.pdf>\n--signatures <in.pdf>\n--layers <in.pdf>\n--portfolio <in.pdf>\n--comments <in.pdf>\n--navigation-audit <in.pdf>\n--measurements <in.pdf>\n--separations <in.pdf>\n--compare-structure <original.pdf>\n--attachments <in.pdf>\n--recognize-fields <in.pdf>\n--set-layer <in.pdf>\n--portfolio-view <in.pdf>\n--add-attachment <in.pdf>\n--edit-attachment <in.pdf>\n--repair-links <in.pdf>\n--toc <in.pdf>\n--page-labels <in.pdf>\n--initial-view <in.pdf>\n--redact <in.pdf>\n--protect <in.pdf>\n--export <in.pdf>\n--convert-office <in.docx\n--convert-book <in.epub\n--data-merge <template.pdf>\n--replace-text <in.pdf>\n--export-form-data <in.pdf>\n--import-form-data <in.pdf>\n--xfa-to-acroform <in.pdf>\n--flatten-forms <in.pdf>\n--macro <in.pdf>\n--sign <in.pdf>\n--scan <out.pdf>\n  KillerPDF.exe --verify | /verify   verify every installed payload file");
        // KILLERMCP_FAKE_PDF_SECRETS=0 stands in for a KillerPDF from before passwords moved to standard input.
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF_SECRETS") != "0") Console.WriteLine("  --secrets-stdin    read passwords from standard input as one JSON object");
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_NOTES") == "1") Console.WriteLine("search <query>\ncreate --title title (--content markdown | --content-file absolute.md)");
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_KILLENDAR") == "1") Console.WriteLine("agenda <yyyy-MM-dd>\ncreate <json> appointment-request-id-v1");
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SHELL") == "1") Console.WriteLine("search <folder>\nlist <folder>\ninfo <path>\nread <file>\nprocesses [--limit] [--detail] [--filter <text>]\nservices [--limit] [--detail] [--filter <text>]\nstorage <folder> [--limit]\nevents <log>\nregistry <key>\ndrives\nhash <file>");
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SHOT") == "1")
        {
            Console.WriteLine("KillerShot command line\n  capture [options]\n  record --seconds <n> [options]\n  recent [options]\n  open <image>\n  monitors\n  windows [--limit <n>]\n  settings");
            if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SHOT_LIBRARY") == "1") Console.WriteLine("  collections [create|rename|delete]  List or manage collections; delete needs --yes.\nA capture n is a position in the list, or id:<id> with the id from --json. A position");
            if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SHOT_RECORD_CLIPBOARD") == "1") Console.WriteLine("  --clipboard, --no-clipboard     Copy the finished file to the clipboard.");
            if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_SHOT_ENHANCED") == "1") Console.WriteLine("  text <image|region> [--copy]\n  text --languages\n  qr <image|region> [--json]\n  recording pause|resume|stop|cancel\n  edit <image> [options]\n  --search <words>  Filter recent captures");
        }
        return;
    }
    if (arguments.SequenceEqual(["--version"]) && Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF") == "1")
    {
        Console.WriteLine(Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF_VERSION") ?? "1.9.0");
        return;
    }
    if (arguments.SequenceEqual(["--verify"]))
    {
        Console.WriteLine("PASS: verified 3 payload files.");
        return;
    }
    if (arguments.Length > 0 && arguments[0] is "--preflight" or "--accessibility" or "--pdfua")
    {
        Console.Write(JsonSerializer.Serialize(new { valid = true, command = arguments[0] }));
        return;
    }
    if (arguments.Length > 0 && arguments[0] is "--print" or "--document-info" or "--search-text")
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF_INFO_JSON") == "1") { Console.Write(JsonSerializer.Serialize(new { pages = 1, title = new string('t', 3000) })); return; }
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF_PARTIAL_SEARCH") == "1")
        {
            Console.Write(JsonSerializer.Serialize(new { totalHits = 1, pages = new[] { 1 }, unreadablePages = new[] { 2 } }));
            Environment.ExitCode = 3;
            return;
        }
        Console.Write("Fixture action completed");
        return;
    }
    if (arguments.Length == 2 && arguments[0].StartsWith("--", StringComparison.Ordinal) && File.Exists(arguments[1]) && Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF") == "1")
    {
        Console.Write("Signatures: 0");
        Environment.ExitCode = 3;
        return;
    }
    if (arguments.Length > 0 && arguments[0].StartsWith("--", StringComparison.Ordinal) && arguments.Contains("--json"))
    {
        Console.Write(JsonSerializer.Serialize(new { valid = true, command = arguments[0] }));
        return;
    }
    if (arguments.Length == 2 && arguments[0] is "--macro" or "--scan" && arguments[1] == "--list")
    {
        Console.Write("Fixture list");
        return;
    }
    // Records what an operation received on its command line and on standard input.
    if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF_ARGS_LOG") is { Length: > 0 } argumentsLog)
        File.WriteAllText(argumentsLog, JsonSerializer.Serialize(new { args = arguments, input = arguments.Contains("--secrets-stdin") ? new StreamReader(Console.OpenStandardInput(), new System.Text.UTF8Encoding(false)).ReadToEnd() : null }));
    // Stands in for KillerPDF refusing a command line it cannot use, which it reports with exit code 2.
    if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF_USAGE_ERROR") is { Length: > 0 } usageError)
    {
        Console.Error.Write(usageError);
        Environment.ExitCode = 2;
        return;
    }
    var stagedOutput = arguments.FirstOrDefault(argument => argument.Contains("killermcp-pdf-", StringComparison.Ordinal) && Path.GetFileName(argument).StartsWith("output", StringComparison.Ordinal));
    if (stagedOutput is not null && arguments[0] == "--macro" && Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF_RENAME") == "1")
        stagedOutput = Path.Combine(Path.GetDirectoryName(stagedOutput)!, "renamed.pdf");
    if (arguments.Length > 0 && arguments[0].StartsWith("--", StringComparison.Ordinal) && stagedOutput is not null)
    {
        foreach (var listed in new[] { "--terms", "--keep-scanned" })
        {
            var listIndex = Array.IndexOf(arguments, listed);
            if (listIndex >= 0 && (listIndex + 1 >= arguments.Length || !File.Exists(arguments[listIndex + 1]))) { Environment.ExitCode = 1; return; }
        }
        if (Path.HasExtension(stagedOutput)) File.WriteAllText(stagedOutput, "fixture output");
        else
        {
            Directory.CreateDirectory(stagedOutput);
            File.WriteAllText(Path.Combine(stagedOutput, "item-1.pdf"), "fixture");
        }
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF_WARNING") is { Length: > 0 } stagedWarning) Console.Write(stagedWarning.Replace("{staged}", stagedOutput, StringComparison.Ordinal));
        return;
    }
    if (arguments.Length > 0 && arguments[0].StartsWith("--", StringComparison.Ordinal))
    {
        var outputIndex = arguments[0] switch
        {
            "--merge" => 1,
            "--extract-pages" or "--delete-pages" or "--insert-blank" or "--duplicate-page" => 3,
            "--rotate-pages" or "--move-pages" => 4,
            _ => 2,
        };
        if (arguments.Length > outputIndex)
        {
            var output = arguments[outputIndex];
            if (arguments[0] is "--split" or "--to-image" or "--batch-render")
            {
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, "page-1.png"), "fixture");
                if (arguments.Contains("1-2")) File.WriteAllText(Path.Combine(output, "page-2.png"), "fixture");
            }
            else
            {
                File.WriteAllText(output, "fixture pdf");
            }
            if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_PDF_WARNING") is { Length: > 0 } warning) Console.Write(warning);
            return;
        }
    }
    if (arguments.Length == 4 && arguments[0] == "search" && arguments[2] == "--limit")
    {
        Console.Write(JsonSerializer.Serialize(new[] { new { title = "Subnet plans", snippet = arguments[1] } }));
        return;
    }
    if (arguments.Length == 5 && arguments[0] == "agenda" && arguments[3] == "--limit")
    {
        Console.Write(JsonSerializer.Serialize(new[] { new { title = "Field visit", date = arguments[1], days = arguments[2] } }));
        return;
    }
    if (arguments.Length >= 5 && arguments[0] == "search" && Path.IsPathFullyQualified(arguments[1]))
    {
        Console.Write(JsonSerializer.Serialize(new { results = new[] { new { path = Path.Combine(arguments[1], "notes.txt") } }, truncated = false }));
        return;
    }
    if (arguments.Length == 2 && arguments[0] == "create" && Environment.GetEnvironmentVariable("KILLERMCP_FAKE_KILLENDAR") == "1")
    {
        using var appointment = JsonDocument.Parse(arguments[1]);
        Console.Write(JsonSerializer.Serialize(new { id = Guid.Empty, title = appointment.RootElement.GetProperty("title").GetString() }));
        return;
    }
    if (arguments.Length >= 5 && arguments[0] == "create" && arguments[1] == "--title")
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_NOTES_ARGS_LOG") is { Length: > 0 } notesLog) File.WriteAllText(notesLog, string.Join("\n", arguments));
        var fileIndex = Array.IndexOf(arguments, "--content-file");
        if (fileIndex >= 0 && (fileIndex + 1 >= arguments.Length || !File.Exists(arguments[fileIndex + 1]))) { Environment.ExitCode = 1; return; }
        Console.Write(JsonSerializer.Serialize(new { id = 42, title = arguments[2], characters = fileIndex >= 0 ? File.ReadAllText(arguments[fileIndex + 1]).Length : arguments[4].Length }));
        return;
    }
    if (arguments.Length == 5 && arguments[0] == "export" && arguments[1] == "--id" && arguments[3] == "--output")
    {
        var noteHtml = Environment.GetEnvironmentVariable("KILLERMCP_FAKE_NOTES_HTML");
        File.WriteAllText(arguments[4], noteHtml is { Length: > 0 } ? File.ReadAllText(noteHtml) : "<!doctype html><html><body><h1>Fixture note</h1></body></html>");
        Console.Write(JsonSerializer.Serialize(new { output = arguments[4] }));
        return;
    }
    if (arguments.Length >= 3 && arguments[0] == "import-image" && arguments[1] == "--path")
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_NOTES_IMPORT_FAIL") is { Length: > 0 } failing && arguments[2].Contains(failing, StringComparison.Ordinal))
        {
            Console.Error.Write("Fixture import failure");
            Environment.ExitCode = 1;
            return;
        }
        Console.Write(JsonSerializer.Serialize(new { id = 43, path = arguments[2] }));
        return;
    }
    if (arguments.Length == 4 && arguments[0] == "list" && Path.IsPathFullyQualified(arguments[1]))
    {
        Console.Write(JsonSerializer.Serialize(new { path = arguments[1], entries = new[] { new { name = "notes.txt", path = Path.Combine(arguments[1], "notes.txt"), isDirectory = false } }, limitReached = false }));
        return;
    }
    if (arguments.Length == 2 && arguments[0] == "info" && Path.IsPathFullyQualified(arguments[1]))
    {
        Console.Write(JsonSerializer.Serialize(new { path = arguments[1], isDirectory = false, sizeBytes = 12 }));
        return;
    }
    if (arguments.Length == 4 && arguments[0] == "read" && Path.IsPathFullyQualified(arguments[1]))
    {
        Console.Write(JsonSerializer.Serialize(new { path = arguments[1], text = "fixture text", truncated = false }));
        return;
    }
    if (arguments.Length > 3 && arguments[0] == "processes")
    {
        int filterAt = Array.IndexOf(arguments, "--filter");
        Console.Write(JsonSerializer.Serialize(new { processes = new[] { new { name = "fixture", pid = 42, commandLine = arguments.Contains("--detail") ? "fixture.exe /detail" : null, filter = filterAt >= 0 ? arguments[filterAt + 1] : null } } }));
        return;
    }
    if (arguments.Length == 3 && arguments[0] == "processes") { Console.Write(JsonSerializer.Serialize(new { processes = new[] { new { name = "fixture", pid = 42 } } })); return; }
    if (arguments.Length == 3 && arguments[0] == "services") { Console.Write(JsonSerializer.Serialize(new { services = new[] { new { name = "Fixture", status = "Running" } } })); return; }
    if (arguments.Length == 4 && arguments[0] == "events") { Console.Write(JsonSerializer.Serialize(new { events = new[] { new { id = 1000, provider = "Fixture" } } })); return; }
    if (arguments.Length == 4 && arguments[0] == "registry") { Console.Write(JsonSerializer.Serialize(new { subkeys = new[] { "Software" }, values = new[] { new { name = "Fixture", data = "Value" } } })); return; }
    if (arguments.Length == 1 && arguments[0] == "drives") { Console.Write(JsonSerializer.Serialize(new { drives = new[] { new { name = "C:\\", ready = true } } })); return; }
    if (arguments.Length == 2 && arguments[0] == "hash") { Console.Write(JsonSerializer.Serialize(new { hash = new string('a', 64) })); return; }
    Environment.ExitCode = 2;
    Console.Error.Write("Unknown fixture command");
    return;
}

var root = Path.Combine(Path.GetTempPath(), "killermcp-discovery-" + Guid.NewGuid().ToString("N"));
try
{
    if (args.Length == 4 && args[0] == "--real-print")
    {
        await RealAppCompatibilityChecks.PrintAsync(args[1], args[2], args[3]);
        return;
    }
    if (args.Length == 2 && args[0] == "--real-shot")
    {
        Directory.CreateDirectory(root);
        await RealAppCompatibilityChecks.ShotAsync(args[1], root);
        return;
    }
    if (args.Contains("--shot-review-only", StringComparer.Ordinal))
    {
        Directory.CreateDirectory(root);
        await KillerShotReviewChecks.RunAsync(Environment.ProcessPath!, root);
        await KillerShotEnhancedChecks.RunAsync(Environment.ProcessPath!, root);
        await KillerShotLibraryChecks.RunAsync(Environment.ProcessPath!, root);
        return;
    }
    if (args.Contains("--pdf-create-only", StringComparer.Ordinal))
    {
        Directory.CreateDirectory(root);
        await PdfCreationChecks.RunAsync(root);
        return;
    }
    if (args.Contains("--pdf-review-only", StringComparer.Ordinal))
    {
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF", "1");
        await PdfReviewChecks.RunAsync(Environment.ProcessPath!, root);
        return;
    }
    var local = Path.Combine(root, "Local");
    var machine = Path.Combine(root, "Machine");
    var expected = new Dictionary<string, string>
    {
        ["killerpdf"] = Path.Combine(local, "Programs", "KillerPDF", "KillerPDF.App.exe"),
        ["killerscan"] = Path.Combine(machine, "KillerScan", "KillerScan.exe"),
        ["killershell"] = Path.Combine(local, "Programs", "KillerShell", "KillerShell.exe"),
        ["killernotes"] = Path.Combine(machine, "KillerNotes", "KillerNotes.exe"),
        ["killendar"] = Path.Combine(local, "Programs", "Killendar", "Killendar.exe"),
        ["killerbench"] = Path.Combine(local, "Programs", "KillerBench", "killerbench-cli.exe"),
        ["killershot"] = Path.Combine(local, "Programs", "KillerShot", "KillerShot.exe"),
    };
    foreach (var path in expected.Values)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "fixture");
    }

    var environment = new Dictionary<string, string?> { ["LOCALAPPDATA"] = local, ["ProgramFiles"] = machine };
    foreach (var item in expected)
    {
        Equal(item.Value, AppDiscovery.Discover(item.Key, environment));
    }

    Equal(expected.Count, AppDiscovery.DiscoverAll(environment).Count);
    environment["KILLERPDF_CLI"] = expected["killerpdf"];
    Equal(expected["killerpdf"], AppDiscovery.Discover("killerpdf", environment));
    environment["KILLERPDF_CLI"] = Path.Combine(root, "missing.exe");
    Equal<string?>(null, AppDiscovery.Discover("killerpdf", environment));
    Throws<ArgumentException>(() => AppDiscovery.Discover("unknown", environment));
    Console.WriteLine("PASS native KillerMCP app discovery");

    // Servers on the local network are allowed for network paths; everything else needs the user's list.
    foreach (var localAddress in new[] { "10.1.2.3", "172.16.0.1", "172.31.255.254", "192.168.1.20", "169.254.10.10", "127.0.0.1", "::1", "fe80::1", "fd12:3456::1", "::ffff:192.168.0.5" })
        Equal(true, AgentPaths.IsLocalNetwork(System.Net.IPAddress.Parse(localAddress)));
    foreach (var remoteAddress in new[] { "203.0.113.5", "8.8.8.8", "172.32.0.1", "100.64.0.1", "2001:db8::1", "::ffff:8.8.8.8" })
        Equal(false, AgentPaths.IsLocalNetwork(System.Net.IPAddress.Parse(remoteAddress)));
    Equal<string?>(null, AgentPaths.AccessRefusal(@"\\192.168.1.20\share\a.pdf"));
    Equal<string?>(null, AgentPaths.AccessRefusal(@"\\[fe80::1]\share\a.pdf"));
    Equal(AgentPaths.NetworkMessage, AgentPaths.AccessRefusal(@"\\8.8.8.8\share\a.pdf"));
    Equal(AgentPaths.DeviceMessage, AgentPaths.AccessRefusal(@"\\?\GLOBALROOT\Device\HarddiskVolume1\a.pdf"));
    Equal<string?>(null, AgentPaths.AccessRefusal(Path.Combine(root, "a.pdf")));
    Console.WriteLine("PASS network path rule");

    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_KILLENDAR", "1");
    var calendarAdapter = await KillendarAdapter.CreateAsync(Environment.ProcessPath);
    if (calendarAdapter is null)
    {
        throw new InvalidOperationException("The Killendar fixture adapter was not discovered.");
    }
    Equal("killendar_agenda", calendarAdapter.Tool.Name);
    using var agenda = JsonDocument.Parse("{\"date\":\"2026-09-28\",\"days\":7,\"limit\":5}");
    var agendaResult = await calendarAdapter.CallAsync(agenda.RootElement, CancellationToken.None);
    Equal(false, agendaResult.IsError);
    Equal("Field visit", JsonDocument.Parse(agendaResult.Text).RootElement[0].GetProperty("title").GetString());
    using var badDate = JsonDocument.Parse("{\"date\":\"2026-02-30\"}");
    Equal(true, (await calendarAdapter.CallAsync(badDate.RootElement, CancellationToken.None)).IsError);
    var createAdapter = await KillendarAdapter.CreateAppointmentAsync(Environment.ProcessPath);
    if (createAdapter is null) throw new InvalidOperationException("The Killendar create tool was not discovered.");
    Equal("killendar_create_appointment", createAdapter.Tool.Name);
    await Adapter095Checks.CalendarAsync(false);
    using var invalidAppointment = JsonDocument.Parse("{\"title\":\"Site visit\",\"start\":\"2026-10-01T10:00\",\"end\":\"2026-10-01T09:00\"}");
    Equal(true, (await createAdapter.CallAsync(invalidAppointment.RootElement, CancellationToken.None)).IsError);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_KILLENDAR", null);
    Console.WriteLine("PASS native Killendar adapter");

    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH", "1");
    KillerBenchAdapter.ElevatedProcessStartForChecks = start => UacConsentReviewChecks.StartFixture(start);
    var stateDir = Path.Combine(root, "state");
    Environment.SetEnvironmentVariable("KILLERMCP_STATE_DIR", stateDir);
    Environment.SetEnvironmentVariable("KILLERBENCH_STATE_DIR", Path.Combine(root, "bench-state"));
    using var benchTestFolders = KillerBenchSettings.UseTestFolders(stateDir, Path.Combine(root, "bench-state"));
    var clock = DateTimeOffset.UtcNow;
    var confirmations = new List<KillerBenchConfirmation>();
    var approve = false;
    var cancelConfirm = false;
    Action? whileConfirming = null;
    var elevated = new List<string>();
    var benchOptions = new KillerBenchOptions
    {
        Now = () => clock,
        Wait = TimeSpan.FromSeconds(20),
        Confirm = (request, _) => { if (cancelConfirm) throw new OperationCanceledException(); confirmations.Add(request); whileConfirming?.Invoke(); return Task.FromResult(approve); },
        RunElevated = async (exe, args, timeout, token) =>
        {
            elevated.Add(string.Join(" ", args));
            var info = new System.Diagnostics.ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (var argument in args) info.ArgumentList.Add(argument);
            using var process = System.Diagnostics.Process.Start(info)!;
            var stdout = await process.StandardOutput.ReadToEndAsync(token);
            var stderr = await process.StandardError.ReadToEndAsync(token);
            await process.WaitForExitAsync(token);
            return new KillerBenchRun(process.ExitCode, stdout, stderr, Environment.GetEnvironmentVariable("KILLERMCP_FAKE_BENCH_RESULT") == "truncated");
        },
    };
    var benchAdapters = await KillerBenchAdapter.CreateAsync(Environment.ProcessPath, Environment.ProcessPath, benchOptions);
    Equal(10, benchAdapters.Count);
    var benchByName = benchAdapters.ToDictionary(item => item.Tool.Name);
    async Task<JsonElement> Bench(string name, object arguments, bool expectError = false)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(arguments));
        var response = await benchByName[name].CallAsync(document.RootElement, CancellationToken.None);
        Equal(expectError, response.IsError);
        return expectError ? default : JsonDocument.Parse(response.Text).RootElement.Clone();
    }
    JsonElement Finished(JsonElement job) { Equal("completed", job.GetProperty("status").GetString()); return job.GetProperty("result"); }

    Equal("Clear", Finished(await Bench("killerbench_check", new { check = "vitals" })).GetProperty("data").GetProperty("state").GetString());
    await Bench("killerbench_check", new { check = "format_disk" }, true);
    await Bench("killerbench_check", new { check = "dns" }, true);
    Equal("Fixture", (await Bench("killerbench_code_lookup", new { kind = "update", code = "0x80070005" })).GetProperty("data").GetProperty("meaning").GetString());
    await Bench("killerbench_code_lookup", new { kind = "update", code = "0x8007&calc" }, true);

    Equal("off", (await Bench("killerbench_repair_actions", new { })).GetProperty("repairLevel").GetString());
    var offPreview = Finished(await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } }));
    Equal(false, offPreview.GetProperty("canExecute").GetBoolean());
    Equal(false, offPreview.TryGetProperty("token", out _));
    Equal("Fixture preamble line.", offPreview.GetProperty("preview").GetProperty("notes").GetString());
    await Bench("killerbench_repair_preview", new { action = "bitlocker_decrypt" }, true);
    await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "bad host;" } }, true);
    // Checked values end where the value ends, not before a trailing line break.
    await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "ok.example\n" } }, true);
    await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "ok.example", extra = 1 } }, true);

    KillerBenchSettings.WriteLevel(KillerBenchRepairLevel.Safe);
    Equal(KillerBenchRepairLevel.Safe, KillerBenchSettings.ReadLevel());
    Equal(false, Finished(await Bench("killerbench_repair_preview", new { action = "dhcp_renew" })).GetProperty("canExecute").GetBoolean());
    // Anything that can write a file can write the setting, so the first repair after the setting
    // appears or changes waits for a person at the desktop, even a safe one.
    var unconfirmed = Finished(await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } }));
    Equal("NotApproved", Finished(await Bench("killerbench_repair_execute", new { token = unconfirmed.GetProperty("token").GetString() })).GetProperty("outcome").GetString());
    Equal(1, confirmations.Count);
    Equal(true, confirmations[0].Effects.Contains("repair setting is new or has changed", StringComparison.Ordinal));
    Equal("Safe", confirmations[0].Tier);
    Equal(0, elevated.Count);
    approve = true;
    var safePreview = Finished(await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } }));
    var safeToken = safePreview.GetProperty("token").GetString()!;
    var safeRun = Finished(await Bench("killerbench_repair_execute", new { token = safeToken }));
    Equal("Completed", safeRun.GetProperty("outcome").GetString());
    Equal("dns-cache missing.example --execute", elevated.Single());
    Equal(2, confirmations.Count);
    approve = false;
    await Bench("killerbench_repair_execute", new { token = safeToken }, true);

    // A privacy setting runs as the user after a consent-only approval, so it needs the approval fixture.
    var skipPrivacy = UacConsentReviewChecks.SkipHere("the privacy setting repairs");
    if (!skipPrivacy)
    {
        var privacy = Finished(await Bench("killerbench_repair_preview", new { action = "privacy_setting", options = new { key = "camera-access", state = "off" } }));
        var privacyRun = Finished(await Bench("killerbench_repair_execute", new { token = privacy.GetProperty("token").GetString() }));
        Equal("Completed", privacyRun.GetProperty("outcome").GetString() + (privacyRun.TryGetProperty("detail", out var privacyDetail) ? ": " + privacyDetail.GetString() : ""));
    }
    Equal(1, elevated.Count);
    Equal(2, confirmations.Count);

    var expiring = Finished(await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } }));
    clock = clock.AddMinutes(11);
    await Bench("killerbench_repair_execute", new { token = expiring.GetProperty("token").GetString() }, true);

    Equal(false, Finished(await Bench("killerbench_repair_preview", new { action = "system_image_repair", options = new { tool = "dism" } })).GetProperty("canExecute").GetBoolean());
    // KillerBench refuses full-scan --auto-repair by design, so recipe repairs are not offered at all.
    await Bench("killerbench_repair_preview", new { action = "recipe_repair", options = new { recipes = new[] { "printing.spooler" } } }, true);
    var listedRepairs = await Bench("killerbench_repair_actions", new { });
    Equal(false, listedRepairs.GetProperty("actions").EnumerateArray().Any(item => item.GetProperty("action").GetString() == "recipe_repair"));
    Equal(false, listedRepairs.TryGetProperty("recipes", out _));
    // KillerBench 1.1.1 moved the repair switch from About to App Settings, so the directions name both.
    foreach (var place in new[] { "KillerMCP Options", "App Settings", "About window in KillerBench 1.1.0" })
        Equal(true, listedRepairs.GetProperty("changeLevel").GetString()!.Contains(place, StringComparison.Ordinal));

    KillerBenchSettings.WriteLevel(KillerBenchRepairLevel.All);
    var dism = Finished(await Bench("killerbench_repair_preview", new { action = "system_image_repair", options = new { tool = "dism" } }));
    Equal("NotApproved", Finished(await Bench("killerbench_repair_execute", new { token = dism.GetProperty("token").GetString() })).GetProperty("outcome").GetString());
    Equal(3, confirmations.Count);
    Equal(1, elevated.Count);
    approve = true;
    dism = Finished(await Bench("killerbench_repair_preview", new { action = "system_image_repair", options = new { tool = "dism" } }));
    Equal("Completed", Finished(await Bench("killerbench_repair_execute", new { token = dism.GetProperty("token").GetString() })).GetProperty("outcome").GetString());
    Equal("repair dism --execute", elevated[^1]);

    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_EXIT", "3");
    var failing = Finished(await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } }));
    Equal("Uncertain", Finished(await Bench("killerbench_repair_execute", new { token = failing.GetProperty("token").GetString() })).GetProperty("outcome").GetString());
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_EXIT", null);
    Equal(4, confirmations.Count);
    Equal("dns_cache_flush", KillerBenchSettings.ReadLock()!.Action);
    Equal("Flush one hostname from the DNS cache", KillerBenchSettings.ReadLock()!.Title);
    Equal(true, File.Exists(Path.Combine(root, "bench-state", "agent-repair-lock.json")));
    Equal(false, Finished(await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } })).GetProperty("canExecute").GetBoolean());
    Equal("Recovered", Finished(await Bench("killerbench_repair_recover", new { action = "dns_cache_flush", options = new { host = "missing.example" } })).GetProperty("data").GetProperty("outcome").GetString());
    Equal(true, KillerBenchSettings.ClearLock());
    Equal(skipPrivacy ? 2 : 3, File.ReadAllLines(KillerBenchSettings.AuditPath).Count(line => line.Contains("\"completed\"")));

    // A repair running in another KillerMCP host blocks this one; the hold is a file in the KillerMCP state folder.
    var otherHost = Finished(await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } }));
    using (var held = KillerBenchSettings.HoldRepair())
    {
        Equal(true, held is not null);
        await Bench("killerbench_repair_execute", new { token = otherHost.GetProperty("token").GetString() }, true);
    }
    var afterOtherHost = Finished(await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } }));
    Equal("Completed", Finished(await Bench("killerbench_repair_execute", new { token = afterOtherHost.GetProperty("token").GetString() })).GetProperty("outcome").GetString());

    // A repair hold that cannot be opened is an error, and later repairs in this host still run.
    Directory.CreateDirectory(KillerBenchSettings.RepairHoldPath);
    var unopened = Finished(await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } }));
    await Bench("killerbench_repair_execute", new { token = unopened.GetProperty("token").GetString() }, true);
    Directory.Delete(KillerBenchSettings.RepairHoldPath);
    var afterUnopened = Finished(await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } }));
    Equal("Completed", Finished(await Bench("killerbench_repair_execute", new { token = afterUnopened.GetProperty("token").GetString() })).GetProperty("outcome").GetString());

    // A repair that has started runs to its end even when the request that started it is cancelled, for
    // example because the agent client closed, so the PC is not left half repaired. The host can wait for it.
    // Both the elevated path and the direct path used for privacy settings are checked.
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_SLOW_REPAIR", "1");
    foreach (var unattendedPlan in new object[] { new { action = "dns_cache_flush", options = new { host = "missing.example" } }, new { action = "privacy_setting", options = new { key = "camera-access", state = "off" } } }.Take(skipPrivacy ? 1 : 2))
    {
    var unattended = Finished(await Bench("killerbench_repair_preview", unattendedPlan));
    using (var closing = new CancellationTokenSource())
    using (var unattendedRequest = JsonDocument.Parse(JsonSerializer.Serialize(new { token = unattended.GetProperty("token").GetString() })))
    {
        // A request cancelled before Windows approved it starts nothing, and how long the approval takes depends on the
        // computer. So the repair itself says that it has started.
        var repairStarted = Path.Combine(root, "repair-started-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_STARTED", repairStarted);
        var call = benchByName["killerbench_repair_execute"].CallAsync(unattendedRequest.RootElement, closing.Token);
        for (var wait = 0; wait < 150 && !File.Exists(repairStarted); wait++) await Task.Delay(100);
        Equal(true, File.Exists(repairStarted));
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_STARTED", null);
        closing.Cancel();
        var accepted = JsonDocument.Parse((await call).Text).RootElement.Clone();
        Equal("running", accepted.GetProperty("status").GetString());
        Equal(true, KillerBenchRepairJobs.WaitForRunning(TimeSpan.FromSeconds(30)));
        using var repairPoll = JsonDocument.Parse(JsonSerializer.Serialize(new { jobId = accepted.GetProperty("jobId").GetString() }));
        var unattendedResult = JsonDocument.Parse((await benchByName["killerbench_job"].CallAsync(repairPoll.RootElement, CancellationToken.None)).Text).RootElement.Clone();
        Equal("Completed", unattendedResult.GetProperty("result").GetProperty("outcome").GetString());
    }
    }
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_SLOW_REPAIR", null);
    Equal(null, KillerBenchSettings.ReadLock());

    // A desktop approval cancelled with its request counts as not approved, and the audit says so.
    cancelConfirm = true;
    var cancelledApproval = Finished(await Bench("killerbench_repair_preview", new { action = "system_image_repair", options = new { tool = "dism" } }));
    var deniedBefore = File.ReadAllLines(KillerBenchSettings.AuditPath).Count(line => line.Contains("\"denied\""));
    Equal("NotApproved", Finished(await Bench("killerbench_repair_execute", new { token = cancelledApproval.GetProperty("token").GetString() })).GetProperty("outcome").GetString());
    Equal(deniedBefore + 1, File.ReadAllLines(KillerBenchSettings.AuditPath).Count(line => line.Contains("\"denied\"")));
    cancelConfirm = false;

    // A repair lock that cannot be saved still blocks repairs in this host, and the result says so. The folder
    // that stops the lock being written appears while the repair runs, because one already there locks repairs.
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_EXIT", "3");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_SLOW_REPAIR", "1");
    var unsaved = Finished(await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } }));
    var unsavedCall = Bench("killerbench_repair_execute", new { token = unsaved.GetProperty("token").GetString() });
    await Task.Delay(1000);
    Directory.CreateDirectory(KillerBenchSettings.LockPath);
    var unsavedRun = Finished(await unsavedCall);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_SLOW_REPAIR", null);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_EXIT", null);
    Equal("Uncertain", unsavedRun.GetProperty("outcome").GetString());
    Equal(true, unsavedRun.GetProperty("detail").GetString()!.Contains("could not be saved", StringComparison.Ordinal));
    Equal(false, Finished(await Bench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } })).GetProperty("canExecute").GetBoolean());
    Directory.Delete(KillerBenchSettings.LockPath);

    // Exit code 0 alone is not proof. An empty, malformed, cut-off or failed result is uncertain and locks repairs.
    var benchRepairs = (await KillerBenchAdapter.CreateAsync(Environment.ProcessPath, Environment.ProcessPath, benchOptions)).ToDictionary(item => item.Tool.Name);
    async Task<JsonElement> FreshBench(string name, object arguments)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(arguments));
        var response = await benchRepairs[name].CallAsync(document.RootElement, CancellationToken.None);
        Equal(false, response.IsError);
        return JsonDocument.Parse(response.Text).RootElement.GetProperty("result").Clone();
    }
    foreach (var unproven in new[] { "empty", "malformed", "truncated", "failed" })
    {
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_RESULT", unproven);
        var unprovenPreview = await FreshBench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } });
        var unprovenRun = await FreshBench("killerbench_repair_execute", new { token = unprovenPreview.GetProperty("token").GetString() });
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_RESULT", null);
        Equal("Uncertain:" + unproven, unprovenRun.GetProperty("outcome").GetString() + ":" + unproven);
        Equal(true, KillerBenchSettings.ReadLock() is not null);
        Equal(false, (await FreshBench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } })).GetProperty("canExecute").GetBoolean());
        Equal(true, KillerBenchSettings.ClearLock());
    }

    // A lock file that exists but cannot be read still blocks repairs.
    File.WriteAllText(KillerBenchSettings.LockPath, "not a lock");
    Equal(false, (await FreshBench("killerbench_repair_preview", new { action = "dns_cache_flush", options = new { host = "missing.example" } })).GetProperty("canExecute").GetBoolean());
    Equal(true, KillerBenchSettings.ReadLock() is not null);
    File.Delete(KillerBenchSettings.LockPath);
    // A folder in the lock file's place also locks repairs, and the reason names it, because KillerBench
    // only clears a lock file.
    Directory.CreateDirectory(KillerBenchSettings.LockPath);
    Equal(true, KillerBenchSettings.ReadLock()!.Reason.Contains(KillerBenchSettings.LockPath, StringComparison.Ordinal));
    Directory.Delete(KillerBenchSettings.LockPath);

    // Turning repairs off while the desktop approval is open stops the repair, even when it is then approved.
    approve = true;
    var revokedBefore = elevated.Count;
    var revoked = await FreshBench("killerbench_repair_preview", new { action = "system_image_repair", options = new { tool = "dism" } });
    whileConfirming = () => KillerBenchSettings.WriteLevel(KillerBenchRepairLevel.Off);
    Equal("NotApproved", (await FreshBench("killerbench_repair_execute", new { token = revoked.GetProperty("token").GetString() })).GetProperty("outcome").GetString());
    whileConfirming = null;
    Equal(revokedBefore, elevated.Count);
    KillerBenchSettings.WriteLevel(KillerBenchRepairLevel.All);
    approve = false;

    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_SLOW", "1");
    var slowAdapters = (await KillerBenchAdapter.CreateAsync(Environment.ProcessPath, Environment.ProcessPath, new KillerBenchOptions { Wait = TimeSpan.FromMilliseconds(100) })).ToDictionary(item => item.Tool.Name);
    using var scopes = JsonDocument.Parse("{\"scopes\":[\"PrintingReadiness\"]}");
    var started = JsonDocument.Parse((await slowAdapters["killerbench_scan"].CallAsync(scopes.RootElement, CancellationToken.None)).Text).RootElement.Clone();
    Equal("running", started.GetProperty("status").GetString());
    var jobId = started.GetProperty("jobId").GetString()!;
    using var poll = JsonDocument.Parse(JsonSerializer.Serialize(new { jobId }));
    using var note = JsonDocument.Parse(JsonSerializer.Serialize(new { jobId, group = "Bench" }));
    Equal(true, (await slowAdapters["killerbench_save_scan_note"].CallAsync(note.RootElement, CancellationToken.None)).IsError);
    JsonElement polled = default;
    for (var attempt = 0; attempt < 50; attempt++)
    {
        polled = JsonDocument.Parse((await slowAdapters["killerbench_job"].CallAsync(poll.RootElement, CancellationToken.None)).Text).RootElement.Clone();
        if (polled.GetProperty("status").GetString() == "completed") break;
        await Task.Delay(100);
    }
    Equal("completed", polled.GetProperty("status").GetString());
    Equal(42, JsonDocument.Parse((await slowAdapters["killerbench_save_scan_note"].CallAsync(note.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("id").GetInt32());
    // Callers that arrive together still get no more than four running jobs.
    using (var gate = new SemaphoreSlim(0))
    {
        var together = Enumerable.Range(0, 12).Select(_ => Task.Run(async () => { await gate.WaitAsync(); return await slowAdapters["killerbench_scan"].CallAsync(scopes.RootElement, CancellationToken.None); })).ToArray();
        gate.Release(12);
        var answers = await Task.WhenAll(together);
        Equal(4, answers.Count(answer => !answer.IsError));
    }
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH_SLOW", null);
    Environment.SetEnvironmentVariable("KILLERMCP_STATE_DIR", null);
    Environment.SetEnvironmentVariable("KILLERBENCH_STATE_DIR", null);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH", null);
    KillerBenchAdapter.ElevatedProcessStartForChecks = null;
    Console.WriteLine("PASS native KillerBench adapters and repair guardrails");

    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_NOTES", "1");
    var notesAdapters = await KillerNotesAdapter.CreateAsync(Environment.ProcessPath);
    var adapter = notesAdapters.FirstOrDefault(item => item.Tool.Name == "killernotes_search");
    if (adapter is null)
    {
        throw new InvalidOperationException("The KillerNotes fixture adapter was not discovered.");
    }
    Equal("killernotes_search", adapter.Tool.Name);
    Equal(16, notesAdapters.Count);
    using var valid = JsonDocument.Parse("{\"query\":\"subnet\",\"limit\":1}");
    var result = await adapter.CallAsync(valid.RootElement, CancellationToken.None);
    Equal(false, result.IsError);
    Equal("Subnet plans", JsonDocument.Parse(result.Text).RootElement[0].GetProperty("title").GetString());
    using var invalid = JsonDocument.Parse("{\"query\":\"\"}");
    Equal(true, (await adapter.CallAsync(invalid.RootElement, CancellationToken.None)).IsError);
    // Note text goes to KillerNotes in a file, never on its command line, when KillerNotes accepts one.
    var notesLog = Path.Combine(root, "notes-args.txt");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_NOTES_ARGS_LOG", notesLog);
    using var shortNote = JsonDocument.Parse(JsonSerializer.Serialize(new { title = "Short", content = "short-note-sentinel" }));
    var shortCreated = await notesAdapters.First(item => item.Tool.Name == "killernotes_create").CallAsync(shortNote.RootElement, CancellationToken.None);
    Equal(false, shortCreated.IsError);
    Equal(19, JsonDocument.Parse(shortCreated.Text).RootElement.GetProperty("characters").GetInt32());
    Equal(false, File.ReadAllText(notesLog).Contains("short-note-sentinel", StringComparison.Ordinal));
    Equal(true, File.ReadAllText(notesLog).Contains("--content-file", StringComparison.Ordinal));
    // A help request that fails once is asked again next time, so later notes still go in a file.
    // Another spelling of the same path starts with nothing remembered.
    var notesAgain = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, ".", Path.GetFileName(Environment.ProcessPath)!);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH", "1");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_HELP_FAIL_ONCE", Path.Combine(root, "help-failed-once.txt"));
    try
    {
        var benchNotes = (await KillerBenchAdapter.CreateAsync(Environment.ProcessPath, notesAgain, new KillerBenchOptions { Wait = TimeSpan.FromSeconds(20) })).ToDictionary(item => item.Tool.Name);
        using var benchScan = JsonDocument.Parse("{\"scopes\":[\"PrintingReadiness\"]}");
        var benchJob = JsonDocument.Parse((await benchNotes["killerbench_scan"].CallAsync(benchScan.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("jobId").GetString();
        using var saveRequest = JsonDocument.Parse(JsonSerializer.Serialize(new { jobId = benchJob, title = "Bench" }));
        foreach (var attempt in new[] { 1, 2 })
        {
            var scanNote = await benchNotes["killerbench_save_scan_note"].CallAsync(saveRequest.RootElement, CancellationToken.None);
            Equal("saved", scanNote.IsError ? "error: " + scanNote.Text : "saved");
        }
        Equal(true, File.ReadAllText(notesLog).Contains("--content-file", StringComparison.Ordinal));
    }
    finally
    {
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_HELP_FAIL_ONCE", null);
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_BENCH", null);
    }
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_NOTES_ARGS_LOG", null);
    using var longNote = JsonDocument.Parse(JsonSerializer.Serialize(new { title = "Long", content = new string('x', 40000) }));
    var longCreated = await notesAdapters.First(item => item.Tool.Name == "killernotes_create").CallAsync(longNote.RootElement, CancellationToken.None);
    Equal(false, longCreated.IsError);
    Equal(40000, JsonDocument.Parse(longCreated.Text).RootElement.GetProperty("characters").GetInt32());
    using var quotedNote = JsonDocument.Parse(JsonSerializer.Serialize(new { title = "Quoted", content = new string('"', 20000) }));
    var quotedCreated = await notesAdapters.First(item => item.Tool.Name == "killernotes_create").CallAsync(quotedNote.RootElement, CancellationToken.None);
    Equal(false, quotedCreated.IsError);
    Equal(20000, JsonDocument.Parse(quotedCreated.Text).RootElement.GetProperty("characters").GetInt32());
    using var flagTitle = JsonDocument.Parse(JsonSerializer.Serialize(new { title = "--content", content = new string('x', 40000) }));
    var flagTitleCreated = await notesAdapters.First(item => item.Tool.Name == "killernotes_create").CallAsync(flagTitle.RootElement, CancellationToken.None);
    Equal(false, flagTitleCreated.IsError);
    Equal(40000, JsonDocument.Parse(flagTitleCreated.Text).RootElement.GetProperty("characters").GetInt32());
    var noteTemp = Path.Combine(root, "cancelled-note-temp");
    Directory.CreateDirectory(noteTemp);
    var previousTemp = Environment.GetEnvironmentVariable("TEMP");
    var previousTmp = Environment.GetEnvironmentVariable("TMP");
    try
    {
        Environment.SetEnvironmentVariable("TEMP", noteTemp);
        Environment.SetEnvironmentVariable("TMP", noteTemp);
        Equal(Path.GetFullPath(noteTemp), Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try { await notesAdapters.First(item => item.Tool.Name == "killernotes_create").CallAsync(longNote.RootElement, cancelled.Token); }
        catch (OperationCanceledException) { }
        Equal(0, Directory.GetFileSystemEntries(noteTemp).Length);
    }
    finally
    {
        Environment.SetEnvironmentVariable("TEMP", previousTemp);
        Environment.SetEnvironmentVariable("TMP", previousTmp);
    }
    using var textId = JsonDocument.Parse("{\"id\":\"5\"}");
    Equal(true, (await notesAdapters.First(item => item.Tool.Name == "killernotes_get").CallAsync(textId.RootElement, CancellationToken.None)).IsError);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_NOTES", null);
    Console.WriteLine("PASS native KillerNotes adapter");
    if (args.Contains("--notes-only", StringComparer.Ordinal)) return;

    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF", "1");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_VERSION", "1.9.5");
    // The suite stands in for the user and approves each signature; SignConfirmReviewChecks covers a refusal.
    var pdfAdapters = await KillerPdfAdapter.CreateAsync(Environment.ProcessPath, CancellationToken.None, (_, _) => Task.FromResult(true));
    Equal(73, pdfAdapters.Count);
    var pdfByName = pdfAdapters.ToDictionary(item => item.Tool.Name);
    var sourceOne = Path.Combine(root, "source-one.pdf");
    var sourceTwo = Path.Combine(root, "source-two.pdf");
    File.WriteAllText(sourceOne, "fixture one");
    File.WriteAllText(sourceTwo, "fixture two");
    async Task<AppCallResult> Pdf(string name, object arguments)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(arguments));
        return await pdfByName[name].CallAsync(document.RootElement, CancellationToken.None);
    }
    Equal(false, (await Pdf("killerpdf_preflight", new { path = sourceOne, profile = "print" })).IsError);
    foreach (var template in new[] { "../escaped", "..\\escaped", "C:\\escaped", "sub/name", ".." })
        Equal(true, (await Pdf("killerpdf_split", new { path = sourceOne, outputFolder = Path.Combine(root, "unsafe-split"), nameTemplate = template })).IsError);
    Equal(false, (await Pdf("killerpdf_accessibility", new { path = sourceOne })).IsError);
    Equal(false, (await Pdf("killerpdf_pdfua", new { path = sourceOne })).IsError);
    var verified = await Pdf("killerpdf_verify_install", new { });
    Equal(false, verified.IsError);
    Equal(true, JsonDocument.Parse(verified.Text).RootElement.GetProperty("passed").GetBoolean());
    Equal(true, (await Pdf("killerpdf_verify_install", new { path = sourceOne })).IsError);
    Equal(false, (await Pdf("killerpdf_merge", new { inputs = new[] { sourceOne, sourceTwo }, output = Path.Combine(root, "merged.pdf") })).IsError);
    Equal(false, (await Pdf("killerpdf_extract_pages", new { path = sourceOne, pages = "1", output = Path.Combine(root, "extract.pdf") })).IsError);
    Equal(false, (await Pdf("killerpdf_split", new { path = sourceOne, outputFolder = Path.Combine(root, "split") })).IsError);
    Equal(false, (await Pdf("killerpdf_decrypt", new { path = sourceOne, output = Path.Combine(root, "decrypted.pdf"), password = "secret" })).IsError);
    // A KillerPDF that accepts passwords on standard input gets them there, never on its command line,
    // where other programs and process logs can read them. Text that happens to read like a password
    // option stays an ordinary value. A KillerPDF without the option is not started for a call that has a
    // password, and calls without one still work.
    var argumentsLog = Path.Combine(root, "pdf-arguments.json");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_ARGS_LOG", argumentsLog);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_SECRETS", "1");
    try
    {
        var secretAdapters = (await KillerPdfAdapter.CreateAsync(Environment.ProcessPath)).ToDictionary(item => item.Tool.Name);
        async Task<JsonElement> Logged(string tool, object arguments)
        {
            using var request = JsonDocument.Parse(JsonSerializer.Serialize(arguments));
            Equal(false, (await secretAdapters[tool].CallAsync(request.RootElement, CancellationToken.None)).IsError);
            return JsonDocument.Parse(File.ReadAllText(argumentsLog)).RootElement.Clone();
        }
        var decrypted = await Logged("killerpdf_decrypt", new { path = sourceOne, output = Path.Combine(root, "stdin-decrypted.pdf"), password = "s3cret é" });
        var decryptArguments = decrypted.GetProperty("args").EnumerateArray().Select(item => item.GetString()).ToArray();
        Equal(false, decryptArguments.Contains("s3cret é") || decryptArguments.Contains("--password"));
        Equal(true, decryptArguments.Contains("--secrets-stdin"));
        Equal("s3cret é", JsonDocument.Parse(decrypted.GetProperty("input").GetString()!).RootElement.GetProperty("password").GetString());
        var protectedCopy = await Logged("killerpdf_protect", new { path = sourceOne, output = Path.Combine(root, "stdin-protected.pdf"), userPassword = "open", ownerPassword = "owner" });
        var protectSecrets = JsonDocument.Parse(protectedCopy.GetProperty("input").GetString()!).RootElement;
        Equal("open", protectSecrets.GetProperty("user-password").GetString());
        Equal("owner", protectSecrets.GetProperty("owner-password").GetString());
        Equal(false, protectedCopy.GetProperty("args").EnumerateArray().Any(item => item.GetString() is "open" or "owner"));
        var redacted = await Logged("killerpdf_redact", new { path = sourceOne, output = Path.Combine(root, "stdin-redacted.pdf"), text = "--password" });
        var redactArguments = redacted.GetProperty("args").EnumerateArray().Select(item => item.GetString()).ToArray();
        Equal("--password", redactArguments[Array.IndexOf(redactArguments, "--text") + 1]);
        Equal(false, redactArguments.Contains("--secrets-stdin"));
        var kept = await Logged("killerpdf_redact", new { path = sourceOne, output = Path.Combine(root, "kept-hidden.pdf"), text = "x", keepHidden = true });
        Equal(true, kept.GetProperty("args").EnumerateArray().Any(item => item.GetString() == "--no-sanitize"));
        // Password features are offered by KillerPDF version: before 1.9 a password could only go on the command
        // line, so tools for an older KillerPDF have no password inputs, and a call that sends one anyway never
        // starts KillerPDF. The version decides even when the help text says otherwise.
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_VERSION", "1.8.91");
        var olderAdapters = (await KillerPdfAdapter.CreateAsync(Environment.ProcessPath)).ToDictionary(item => item.Tool.Name);
        File.Delete(argumentsLog);
        string[] passwordInputs = ["password", "userPassword", "ownerPassword", "pfxPassword"];
        foreach (var olderTool in olderAdapters.Values)
            Equal(false, olderTool.Tool.InputSchema["properties"]!.AsObject().Any(property => passwordInputs.Contains(property.Key)));
        foreach (var gated in new[] { "killerpdf_decrypt", "killerpdf_render_pages", "killerpdf_flatten", "killerpdf_print", "killerpdf_ocr" })
            Equal(true, olderAdapters[gated].Tool.Description.Contains("KillerPDF 1.9", StringComparison.Ordinal));
        var olderPfx = Path.Combine(root, "older-signer.pfx");
        File.WriteAllText(olderPfx, "fixture");
        foreach (var (tool, request) in new (string, object)[]
        {
            ("killerpdf_decrypt", new { path = sourceOne, output = Path.Combine(root, "older-decrypted.pdf"), password = "older-sentinel" }),
            ("killerpdf_protect", new { path = sourceOne, output = Path.Combine(root, "older-protected.pdf"), userPassword = "older-sentinel", ownerPassword = "older-sentinel" }),
            ("killerpdf_sign", new { path = sourceOne, output = Path.Combine(root, "older-signed.pdf"), pfx = olderPfx, pfxPassword = "older-sentinel" }),
        })
        {
            if (!olderAdapters.TryGetValue(tool, out var olderTool)) continue;
            using var olderRequest = JsonDocument.Parse(JsonSerializer.Serialize(request));
            Equal(true, (await olderTool.CallAsync(olderRequest.RootElement, CancellationToken.None)).IsError);
            Equal(false, File.Exists(argumentsLog));
        }
        // KillerPDF 1.9.4 has no --pdfua, redaction or EPUB export, so those stay hidden even when the help lists them.
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_VERSION", "1.9.4");
        var release194 = (await KillerPdfAdapter.CreateAsync(Environment.ProcessPath)).ToDictionary(item => item.Tool.Name);
        Equal(false, release194.ContainsKey("killerpdf_pdfua") || release194.ContainsKey("killerpdf_redact"));
        Equal(false, release194["killerpdf_export"].Tool.Description.Contains("EPUB", StringComparison.OrdinalIgnoreCase));
        Equal(true, release194.ContainsKey("killerpdf_accessibility"));
        // A version KillerMCP cannot read counts as older.
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_VERSION", "unknown");
        Equal(false, (await KillerPdfAdapter.CreateAsync(Environment.ProcessPath)).Any(item => item.Tool.Name == "killerpdf_pdfua"));
        Equal(false, (await KillerPdfAdapter.CreateAsync(Environment.ProcessPath)).First(item => item.Tool.Name == "killerpdf_decrypt").Tool.InputSchema["properties"]!.AsObject().ContainsKey("password"));
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_VERSION", "1.8.91");
        using var olderPlain = JsonDocument.Parse(JsonSerializer.Serialize(new { path = sourceOne, output = Path.Combine(root, "older-plain.pdf") }));
        Equal(false, (await olderAdapters["killerpdf_decrypt"].CallAsync(olderPlain.RootElement, CancellationToken.None)).IsError);
        // KillerPDF 1.8 has none of the split rules or flatten color options, so they are not offered or sent.
        var olderSplit = olderAdapters["killerpdf_split"].Tool.InputSchema["properties"]!.AsObject();
        Equal(false, olderSplit.ContainsKey("parts") || olderSplit.ContainsKey("every") || olderSplit.ContainsKey("nameTemplate"));
        Equal(false, olderAdapters["killerpdf_flatten"].Tool.InputSchema["properties"]!.AsObject().ContainsKey("colorMode"));
        using var olderParts = JsonDocument.Parse(JsonSerializer.Serialize(new { path = sourceOne, outputFolder = Path.Combine(root, "older-parts"), parts = 2 }));
        Equal(true, (await olderAdapters["killerpdf_split"].CallAsync(olderParts.RootElement, CancellationToken.None)).IsError);
        Equal(false, Directory.Exists(Path.Combine(root, "older-parts")));
    }
    finally
    {
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_ARGS_LOG", null);
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_SECRETS", null);
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_VERSION", null);
        // Standard input support is remembered per KillerPDF path, and the fixture stood in for an older one.
        await KillerPdfAdapter.CreateAsync(Environment.ProcessPath);
    }
    Equal(false, (await Pdf("killerpdf_render_pages", new { path = sourceOne, outputFolder = Path.Combine(root, "rendered"), pages = "1", dpi = 150, format = "png", transparent = true })).IsError);
    Equal(false, (await Pdf("killerpdf_flatten", new { path = sourceOne, output = Path.Combine(root, "flattened.pdf"), dpi = 150 })).IsError);
    Equal(false, (await Pdf("killerpdf_print", new { path = sourceOne, printer = "Fixture", pages = "1", copies = 1 })).IsError);
    Equal(false, (await Pdf("killerpdf_ocr", new { path = sourceOne, output = Path.Combine(root, "ocr.pdf"), language = "eng" })).IsError);
    Equal(false, (await Pdf("killerpdf_resave", new { path = sourceOne, output = Path.Combine(root, "resaved.pdf") })).IsError);
    Equal(false, (await Pdf("killerpdf_benchmark_render", new { path = sourceOne, outputFolder = Path.Combine(root, "benchmark"), size = 1024, pageLimit = 1 })).IsError);
    Equal(false, (await Pdf("killerpdf_rotate_pages", new { path = sourceOne, pages = "1", degrees = 90, output = Path.Combine(root, "rotated.pdf") })).IsError);
    Equal(false, (await Pdf("killerpdf_delete_pages", new { path = sourceOne, pages = "1", output = Path.Combine(root, "deleted.pdf") })).IsError);
    Equal(false, (await Pdf("killerpdf_move_pages", new { path = sourceOne, pages = "1", position = 1, output = Path.Combine(root, "moved.pdf") })).IsError);
    Equal(false, (await Pdf("killerpdf_insert_blank_page", new { path = sourceOne, position = 1, width = 612, height = 792, output = Path.Combine(root, "blank.pdf") })).IsError);
    Equal(false, (await Pdf("killerpdf_duplicate_page", new { path = sourceOne, page = 1, output = Path.Combine(root, "duplicate.pdf") })).IsError);
    Equal(false, (await Pdf("killerpdf_document_info", new { path = sourceOne })).IsError);
    Equal(false, (await Pdf("killerpdf_search_text", new { path = sourceOne, query = "fixture" })).IsError);
    // Exit 3 is a search that left unreadable pages out: the hits come back and name those pages.
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_PARTIAL_SEARCH", "1");
    var partialSearch = await Pdf("killerpdf_search_text", new { path = sourceOne, query = "fixture" });
    Equal(false, partialSearch.IsError);
    Equal(2, JsonDocument.Parse(partialSearch.Text).RootElement.GetProperty("result").GetProperty("unreadablePages")[0].GetInt32());
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_PARTIAL_SEARCH", null);
    // A long JSON answer comes back whole and parseable, not cut into invalid JSON.
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_INFO_JSON", "1");
    var longInfo = JsonDocument.Parse((await Pdf("killerpdf_document_info", new { path = sourceOne })).Text).RootElement;
    Equal(3000, longInfo.GetProperty("result").GetProperty("title").GetString()!.Length);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_INFO_JSON", null);
    // A warning KillerPDF prints while it creates a file reaches the caller.
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_WARNING", "Warning: bookmarks and form fields may be lost.");
    var warned = JsonDocument.Parse((await Pdf("killerpdf_decrypt", new { path = sourceOne, output = Path.Combine(root, "warned.pdf") })).Text).RootElement;
    Equal("Warning: bookmarks and form fields may be lost.", warned.GetProperty("messages").GetString());
    // KillerPDF names the file it wrote, which is KillerMCP's temporary copy; the message names the real output instead.
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_WARNING", "Decrypted -> {staged}");
    var named = Path.Combine(root, "named.pdf");
    var namedResult = JsonDocument.Parse((await Pdf("killerpdf_decrypt", new { path = sourceOne, output = named })).Text).RootElement;
    Equal("Decrypted -> " + named, namedResult.GetProperty("messages").GetString());
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF_WARNING", null);
    var attachmentFile = Path.Combine(root, "notes.txt");
    var officeFile = Path.Combine(root, "letter.docx");
    var dataFile = Path.Combine(root, "records.csv");
    var formData = Path.Combine(root, "values.fdf");
    var certificateFile = Path.Combine(root, "signer.pfx");
    var recipientFile = Path.Combine(root, "recipient.cer");
    var macroFile = Path.Combine(root, "macro.json");
    foreach (var fixture in new[] { attachmentFile, officeFile, dataFile, formData, certificateFile, recipientFile, macroFile }) File.WriteAllText(fixture, "fixture");
    foreach (var template in new[] { "../escaped", "..\\escaped", "C:\\escaped", "sub/name", ".." })
        Equal(true, (await Pdf("killerpdf_data_merge", new { path = sourceOne, data = dataFile, outputFolder = Path.Combine(root, "unsafe-merge"), name = template })).IsError);
    string NewPdf(string name) => Path.Combine(root, name + ".pdf");
    Equal(false, (await Pdf("killerpdf_split", new { path = sourceOne, outputFolder = Path.Combine(root, "split-parts"), parts = 2, nameTemplate = "{name}-{index}" })).IsError);
    Equal(false, (await Pdf("killerpdf_flatten", new { path = sourceOne, output = NewPdf("scanned-look"), colorMode = "grayscale", compression = "jpeg", jpegQuality = 70, scannedLook = "tilt,grain" })).IsError);
    Equal(false, (await Pdf("killerpdf_optimize", new { path = sourceOne, output = NewPdf("optimized"), strip = "metadata,comments", imageDpi = 150, jpegQuality = 80 })).IsError);
    Equal(false, (await Pdf("killerpdf_number_pages", new { path = sourceOne, output = NewPdf("numbered"), template = "Page {page} of {pages}", edge = "footer", align = "center", numberFormat = "decimal", fontSize = 10 })).IsError);
    Equal(false, (await Pdf("killerpdf_bates", new { inputs = new[] { sourceOne, sourceTwo }, outputFolder = Path.Combine(root, "bates"), start = 1, digits = 6, prefix = "KP" })).IsError);
    Equal(false, (await Pdf("killerpdf_booklet", new { path = sourceOne, output = NewPdf("booklet"), sheet = "letter", binding = "long", marks = true })).IsError);
    Equal(false, (await Pdf("killerpdf_nup", new { path = sourceOne, output = NewPdf("nup"), grid = "2x2", margin = 18 })).IsError);
    Equal(false, (await Pdf("killerpdf_auto_bookmarks", new { path = sourceOne, output = NewPdf("bookmarked"), depth = 2 })).IsError);
    Equal(false, (await Pdf("killerpdf_scan_to_text", new { path = sourceOne, output = NewPdf("scan-text"), language = "eng" })).IsError);
    Equal(false, (await Pdf("killerpdf_scan_to_text", new { path = sourceOne, output = NewPdf("scan-review"), reviewFolder = Path.Combine(root, "scan-review"), keepScanned = new[] { "1:2", "3:17" } })).IsError);
    Equal(true, (await Pdf("killerpdf_scan_to_text", new { path = sourceOne, output = NewPdf("scan-bad-keep"), keepScanned = new[] { "first" } })).IsError);
    Equal(true, (await Pdf("killerpdf_scan_to_text", new { path = sourceOne, output = NewPdf("scan-bad-review"), reviewFolder = root })).IsError);
    Equal(false, (await Pdf("killerpdf_reverse_pages", new { path = sourceOne, output = NewPdf("reversed"), pages = "1-2" })).IsError);
    // Checked text ends where the value ends and takes ASCII digits only.
    Equal(true, (await Pdf("killerpdf_reverse_pages", new { path = sourceOne, output = NewPdf("reversed-newline"), pages = "1-2\n" })).IsError);
    Equal(true, (await Pdf("killerpdf_nup", new { path = sourceOne, output = NewPdf("nup-digits"), grid = (char)0x662 + "x2" })).IsError);
    Equal(false, (await Pdf("killerpdf_fix_orientation", new { path = sourceOne, output = NewPdf("upright") })).IsError);
    Equal(false, (await Pdf("killerpdf_straighten", new { path = sourceOne, output = NewPdf("level") })).IsError);
    Equal(false, (await Pdf("killerpdf_divide_spreads", new { path = sourceOne, output = NewPdf("divided"), direction = "vertical", splitAt = 0.5 })).IsError);
    Equal(false, (await Pdf("killerpdf_rasterize_region", new { path = sourceOne, output = NewPdf("region"), page = 1, box = "72,72,300,300", dpi = 200 })).IsError);
    foreach (var report in new[] { "killerpdf_print_production", "killerpdf_signatures", "killerpdf_layers", "killerpdf_portfolio", "killerpdf_comments", "killerpdf_navigation_audit", "killerpdf_measurements", "killerpdf_separations", "killerpdf_list_attachments", "killerpdf_recognize_fields" })
        Equal(true, JsonDocument.Parse((await Pdf(report, new { path = sourceOne })).Text).RootElement.GetProperty("valid").GetBoolean());
    Equal(false, (await Pdf("killerpdf_compare_structure", new { path = sourceOne, changed = sourceTwo })).IsError);
    Equal(false, (await Pdf("killerpdf_render_separations", new { path = sourceOne, outputFolder = Path.Combine(root, "plates"), pages = "1", dpi = 72 })).IsError);
    Equal(false, (await Pdf("killerpdf_extract_attachments", new { path = sourceOne, outputFolder = Path.Combine(root, "attachments") })).IsError);
    Equal(false, (await Pdf("killerpdf_add_form_fields", new { path = sourceOne, output = NewPdf("fields") })).IsError);
    Equal(false, (await Pdf("killerpdf_set_layer", new { path = sourceOne, output = NewPdf("layer"), layer = "Notes", name = "Review", visible = false, locked = true })).IsError);
    Equal(false, (await Pdf("killerpdf_portfolio_view", new { path = sourceOne, output = NewPdf("portfolio"), view = "tile" })).IsError);
    Equal(false, (await Pdf("killerpdf_add_attachment", new { path = sourceOne, output = NewPdf("attached"), files = new[] { attachmentFile }, relationship = "supplement" })).IsError);
    Equal(false, (await Pdf("killerpdf_edit_attachment", new { path = sourceOne, output = NewPdf("edited-attachment"), name = "notes.txt", mime = "text/plain" })).IsError);
    // Word characters in checked text are ASCII, and a space of any kind ends an address.
    Equal(true, (await Pdf("killerpdf_edit_attachment", new { path = sourceOne, output = NewPdf("edited-attachment-dotted"), name = "notes.txt", mime = "text/c" + (char)0x130 })).IsError);
    Equal(true, (await Pdf("killerpdf_sign", new { path = sourceOne, output = NewPdf("signed-space"), pfx = certificateFile, pfxPassword = "pw", timestamp = true, timestampServer = "https://a" + (char)0xA0 + "b" })).IsError);
    Equal(true, (await Pdf("killerpdf_sign", new { path = sourceOne, output = NewPdf("signed-bom"), pfx = certificateFile, pfxPassword = "pw", timestamp = true, timestampServer = "https://a" + (char)0xFEFF + "b" })).IsError);
    // The timestamp request leaves this PC, so it never goes to plain http, an address, this PC or a private host.
    foreach (var server in new[] { "http://timestamp.digicert.com", "https://127.0.0.1/tsa", "https://169.254.169.254/latest", "https://localhost/tsa", "https://[::1]/tsa", "https://10.0.0.5/tsa", "https://tsa.local/", "https://intranet/tsa", "https://user@timestamp.digicert.com/" })
    {
        var refused = await Pdf("killerpdf_sign", new { path = sourceOne, output = NewPdf("signed-tsa"), pfx = certificateFile, pfxPassword = "pw", timestamp = true, timestampServer = server });
        if (!refused.IsError) throw new Exception("Accepted timestamp server " + server);
    }
    Equal(false, (await Pdf("killerpdf_repair_links", new { path = sourceOne, output = NewPdf("links"), @unsafe = true })).IsError);
    Equal(false, (await Pdf("killerpdf_table_of_contents", new { path = sourceOne, output = NewPdf("contents"), title = "Contents", depth = 2 })).IsError);
    Equal(false, (await Pdf("killerpdf_page_labels", new { path = sourceOne, output = NewPdf("labels"), ranges = "1:lower-roman,3:decimal" })).IsError);
    Equal(false, (await Pdf("killerpdf_initial_view", new { path = sourceOne, output = NewPdf("view"), page = 1, zoom = "fit-width", layout = "single", panel = "outlines", hideToolbar = true })).IsError);
    Equal(false, (await Pdf("killerpdf_redact", new { path = sourceOne, output = NewPdf("redacted"), terms = new[] { "Jane Doe", "555-0100" }, find = new[] { "email", "phone" }, rasterize = true })).IsError);
    Equal(false, (await Pdf("killerpdf_protect", new { path = sourceOne, output = NewPdf("protected"), userPassword = "open", ownerPassword = "owner", allow = new[] { "print" } })).IsError);
    Equal(false, (await Pdf("killerpdf_export", new { path = sourceOne, output = Path.Combine(root, "export.docx"), pages = "1" })).IsError);
    Equal(false, (await Pdf("killerpdf_convert_office", new { path = officeFile, output = NewPdf("converted") })).IsError);
    Equal(false, (await Pdf("killerpdf_data_merge", new { path = sourceOne, data = dataFile, outputFolder = Path.Combine(root, "merge"), flatten = true })).IsError);
    Equal(false, (await Pdf("killerpdf_replace_text", new { path = sourceOne, output = NewPdf("replaced"), find = "fixture", replace = "sample", wholeWord = true })).IsError);
    Equal(false, (await Pdf("killerpdf_export_form_data", new { path = sourceOne, output = Path.Combine(root, "values.xfdf") })).IsError);
    Equal(false, (await Pdf("killerpdf_import_form_data", new { path = sourceOne, data = formData, output = NewPdf("filled") })).IsError);
    Equal(false, (await Pdf("killerpdf_xfa_to_acroform", new { path = sourceOne, output = NewPdf("acroform") })).IsError);
    Equal(false, (await Pdf("killerpdf_flatten_forms", new { path = sourceOne, output = NewPdf("flat-forms") })).IsError);
    Equal(false, (await Pdf("killerpdf_run_macro", new { path = sourceOne, output = NewPdf("macro"), macro = "starter:privacy", terms = new[] { "secret" } })).IsError);
    Equal(false, (await Pdf("killerpdf_run_macro", new { path = sourceOne, output = NewPdf("macro-file"), macroFile })).IsError);
    // Phrase and word lists go beside the staged output and nowhere else.
    Equal(false, File.Exists(Path.Combine(Environment.CurrentDirectory, "terms.txt")) || File.Exists(Path.Combine(Environment.CurrentDirectory, "keep-scanned.txt")));
    Equal(false, (await Pdf("killerpdf_list_macros", new { })).IsError);
    Equal(false, (await Pdf("killerpdf_sign", new { path = sourceOne, output = NewPdf("signed"), pfx = certificateFile, pfxPassword = "pw", timestamp = true, appearancePage = 1, appearanceCorner = "bottom-right" })).IsError);
    Equal(false, (await Pdf("killerpdf_scan", new { output = NewPdf("scanned"), showSettings = false })).IsError);
    Equal(false, (await Pdf("killerpdf_list_scanners", new { })).IsError);
    var pictureOne = Path.Combine(root, "picture-one.png");
    var pictureTwo = Path.Combine(root, "picture-two.jpg");
    File.WriteAllText(pictureOne, "fixture");
    File.WriteAllText(pictureTwo, "fixture");
    Equal(false, (await Pdf("killerpdf_images_to_pdf", new { images = new[] { pictureOne, pictureTwo }, output = NewPdf("pictures") })).IsError);
    Equal(true, (await Pdf("killerpdf_images_to_pdf", new { images = new[] { sourceOne }, output = NewPdf("not-pictures") })).IsError);
    Equal(true, (await Pdf("killerpdf_export", new { path = sourceOne, output = NewPdf("export-as-pdf") })).IsError);
    Equal(true, (await Pdf("killerpdf_redact", new { path = sourceOne, output = NewPdf("bad-redact"), find = new[] { "passport" } })).IsError);
    Equal(true, (await Pdf("killerpdf_redact", new { path = sourceOne, output = NewPdf("both-sanitize"), text = "x", sanitize = "all", keepHidden = true })).IsError);
    Equal(false, (await Pdf("killerpdf_export", new { path = sourceOne, output = Path.Combine(root, "export.epub") })).IsError);
    Equal(true, (await Pdf("killerpdf_bates", new { inputs = new[] { Path.Combine(root, "missing.pdf") }, outputFolder = Path.Combine(root, "bad-bates") })).IsError);
    Equal(true, (await Pdf("killerpdf_compare_structure", new { path = sourceOne, changed = Path.Combine(root, "missing.pdf") })).IsError);
    Equal(true, (await Pdf("killerpdf_replace_text", new { path = sourceOne, output = NewPdf("bad-replace"), find = "--flatten", replace = "x" })).IsError);
    Equal(true, (await Pdf("killerpdf_protect", new { path = sourceOne, output = NewPdf("bad-protect"), recipients = new[] { recipientFile + ",x.cer" } })).IsError);
    Equal(true, (await Pdf("killerpdf_divide_spreads", new { path = sourceOne, output = NewPdf("bad-divide"), splitAt = 0.95 })).IsError);
    Equal(true, (await Pdf("killerpdf_convert_office", new { path = sourceOne, output = NewPdf("bad-convert") })).IsError);
    Equal(true, (await Pdf("killerpdf_extract_pages", new { path = sourceOne, pages = "bad", output = Path.Combine(root, "bad.pdf") })).IsError);
    Equal(true, (await Pdf("killerpdf_extract_pages", new { path = sourceOne, pages = "1\n", output = Path.Combine(root, "bad.pdf") })).IsError);
    Equal(true, (await Pdf("killerpdf_merge", new { inputs = new[] { sourceOne, sourceTwo }, output = Path.Combine(root, "merged.pdf") })).IsError);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF", null);
    Console.WriteLine("PASS native KillerPDF adapters");

    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN", "1");
    var scanAdapters = await KillerScanAdapter.CreateAsync(Environment.ProcessPath);
    Equal(8, scanAdapters.Count);
    var scanByName = scanAdapters.ToDictionary(item => item.Tool.Name);
    using var empty = JsonDocument.Parse("{}");
    var networkResult = await scanByName["killerscan_local_network"].CallAsync(empty.RootElement, CancellationToken.None);
    Equal("192.168.50.10", JsonDocument.Parse(networkResult.Text).RootElement.GetProperty("localIp").GetString());
    // An omitted target is the detected local network, held to the same 1,024 addresses as a given one,
    // and the result names the range that was scanned.
    var scanLog = Path.Combine(root, "scan-args.txt");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_ARGS_LOG", scanLog);
    var scanResult = await scanByName["killerscan_scan_network"].CallAsync(empty.RootElement, CancellationToken.None);
    var scanned = JsonDocument.Parse(scanResult.Text).RootElement;
    Equal(2, scanned.GetProperty("devices").GetArrayLength());
    Equal("192.168.50.0/24", scanned.GetProperty("target").GetString());
    // KillerScan skips the network and broadcast addresses below /31, so a /24 probes 254.
    Equal(254, scanned.GetProperty("addresses").GetInt32());
    Equal(true, File.ReadAllText(scanLog).StartsWith("/scan 192.168.50.0/24 ", StringComparison.Ordinal));
    File.Delete(scanLog);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_SUBNET", "10.0.0.0/22");
    Equal(1022, JsonDocument.Parse((await scanByName["killerscan_scan_network"].CallAsync(empty.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("addresses").GetInt32());
    File.Delete(scanLog);
    foreach (var wide in new[] { "10.0.0.0/21", "10.0.0.0/16" })
    {
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_SUBNET", wide);
        var refusedScan = await scanByName["killerscan_scan_network"].CallAsync(empty.RootElement, CancellationToken.None);
        Equal(true, refusedScan.IsError);
        Equal(true, refusedScan.Text.Contains(wide, StringComparison.Ordinal));
        Equal(false, File.Exists(scanLog));
    }
    using var wideTarget = JsonDocument.Parse("{\"target\":\"10.0.0.0/21\"}");
    Equal(true, (await scanByName["killerscan_scan_network"].CallAsync(wideTarget.RootElement, CancellationToken.None)).IsError);
    // Shorthand such as 192.168.1 reads as a different address, so only four dotted numbers are a target.
    foreach (var shorthand in new[] { "192.168.1/24", "192.168.1", "10/24", "0x0a.0.0.1/24", "192.168.001.0/24", "192.168.1.0/24 " })
    {
        using var shorthandTarget = JsonDocument.Parse(JsonSerializer.Serialize(new { target = shorthand }));
        Equal(true, (await scanByName["killerscan_scan_network"].CallAsync(shorthandTarget.RootElement, CancellationToken.None)).IsError);
    }
    using var pointToPoint = JsonDocument.Parse("{\"target\":\"192.168.50.4/31\"}");
    Equal(2, JsonDocument.Parse((await scanByName["killerscan_scan_network"].CallAsync(pointToPoint.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("addresses").GetInt32());
    using var givenTarget = JsonDocument.Parse("{\"target\":\"192.168.50.7\"}");
    var given = JsonDocument.Parse((await scanByName["killerscan_scan_network"].CallAsync(givenTarget.RootElement, CancellationToken.None)).Text).RootElement;
    Equal("192.168.50.7", given.GetProperty("target").GetString());
    Equal(1, given.GetProperty("addresses").GetInt32());
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_SUBNET", null);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_ARGS_LOG", null);
    // KillerScan's current help lists commands by name, and every tool is still found.
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_HELP_STYLE", "modern");
    Equal(8, (await KillerScanAdapter.CreateAsync(Environment.ProcessPath)).Count);

    // A KillerScan that does not list the options is not offered them, and asking anyway runs nothing.
    File.Delete(scanLog);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_ARGS_LOG", scanLog);
    var olderScan = (await KillerScanAdapter.CreateAsync(Environment.ProcessPath)).ToDictionary(item => item.Tool.Name);
    foreach (var name in new[] { "killerscan_scan_network", "killerscan_probe_host" })
        foreach (var option in new[] { "location", "skip", "adapter" })
            Equal(false, olderScan[name].Tool.InputSchema["properties"]!.AsObject().ContainsKey(option));
    async Task<AppCallResult> ScanTool(Dictionary<string, AppAdapter> tools, string name, object arguments)
    {
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(arguments));
        return await tools[name].CallAsync(input.RootElement, CancellationToken.None);
    }
    var tooOld = await ScanTool(olderScan, "killerscan_scan_network", new { target = "198.51.100.7", location = "Main Office" });
    Equal(true, tooOld.IsError);
    Equal(true, tooOld.Text.Contains("1.9.0", StringComparison.Ordinal));
    Equal(false, File.Exists(scanLog));

    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_HELP_STYLE", "options");
    var optionScan = (await KillerScanAdapter.CreateAsync(Environment.ProcessPath)).ToDictionary(item => item.Tool.Name);
    Equal(9, optionScan.Count);
    Equal(false, olderScan.ContainsKey("killerscan_list_locations"));
    Equal(false, olderScan["killerscan_scan_network"].Tool.Description.Contains("killerscan_list_locations", StringComparison.Ordinal));
    Equal(true, optionScan["killerscan_scan_network"].Tool.Description.Contains("killerscan_list_locations", StringComparison.Ordinal));

    // The list is how an agent finds the name to use, and asking for it changes and sends nothing.
    var listed = await ScanTool(optionScan, "killerscan_list_locations", new { });
    Equal(false, listed.IsError);
    Equal("Main Office", JsonDocument.Parse(listed.Text).RootElement[0].GetProperty("name").GetString());
    Equal(true, (await ScanTool(optionScan, "killerscan_list_locations", new { location = "Main Office" })).IsError);
    Equal(false, File.Exists(scanLog));
    var listSafety = ToolSafetyChecks.Hints(optionScan["killerscan_list_locations"]);
    Equal(true, listSafety.GetProperty("readOnlyHint").GetBoolean());
    Equal(false, listSafety.GetProperty("openWorldHint").GetBoolean());
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT", "1");
    var unreadableList = await ScanTool(optionScan, "killerscan_list_locations", new { });
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT", null);
    Equal(true, unreadableList.IsError);
    Equal(true, unreadableList.Text.Contains("unavailable", StringComparison.Ordinal));
    foreach (var name in new[] { "killerscan_scan_network", "killerscan_probe_host" })
    {
        var options = optionScan[name].Tool.InputSchema["properties"]!.AsObject();
        Equal(true, options.ContainsKey("location") && options.ContainsKey("adapter"));
        // The check names come from KillerScan's own help, line endings and all.
        Equal(13, options["skip"]!["items"]!["enum"]!.AsArray().Count);
        Equal("netbios", options["skip"]!["items"]!["enum"]!.AsArray()[12]!.GetValue<string>());
        Equal(true, optionScan[name].Tool.Description.Contains("location", StringComparison.Ordinal));
    }
    string Arguments() { var text = File.ReadAllText(scanLog); File.Delete(scanLog); return text; }

    // Every option reaches KillerScan, and the result says the run was saved and what KillerScan noted.
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_STDERR", "KillerScan: scanning 192.168.50.7 (1 addresses)...\r\nBaseline set: 2 devices are now known. None are approved yet.\r\n");
    var saved = await ScanTool(optionScan, "killerscan_scan_network", new { target = "192.168.50.7", location = "  Main Office ", skip = new[] { "mdns", "ssdp" }, adapter = "Ethernet 2" });
    Equal(false, saved.IsError);
    Equal("/scan 192.168.50.7 /json /timeout 60 /limit 101 /quick /location Main Office /adapter Ethernet 2 /skip mdns,ssdp", Arguments());
    var savedResult = JsonDocument.Parse(saved.Text).RootElement;
    Equal("Main Office", savedResult.GetProperty("location").GetString());
    Equal(true, savedResult.GetProperty("saved").GetBoolean());
    Equal(1, savedResult.GetProperty("notes").GetArrayLength());
    Equal("Baseline set: 2 devices are now known. None are approved yet.", savedResult.GetProperty("notes")[0].GetString());
    Equal(2, savedResult.GetProperty("devices").GetArrayLength());
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_STDERR", "Alert: 1 devices are new since the baseline.\r\n");
    Equal("Alert: 1 devices are new since the baseline.", JsonDocument.Parse((await ScanTool(optionScan, "killerscan_scan_network", new { location = "Main Office" })).Text).RootElement.GetProperty("notes")[0].GetString());
    File.Delete(scanLog);

    // KillerScan exits 0 when the save fails, so that has to show in the result, with the devices kept.
    foreach (var failure in new[] { "Warning: the scan could not be saved to history - disk full", "Warning: known devices could not be saved - access denied", "Warning: Location \"Main Office\" was deleted during the scan, so the run was not recorded." })
    {
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_STDERR", failure + "\r\n");
        var failedSave = await ScanTool(optionScan, "killerscan_scan_network", new { target = "192.168.50.7", location = "Main Office" });
        Equal(false, failedSave.IsError);
        var unsavedResult = JsonDocument.Parse(failedSave.Text).RootElement;
        Equal(false, unsavedResult.GetProperty("saved").GetBoolean());
        Equal(failure, unsavedResult.GetProperty("notes")[0].GetString());
        Equal(2, unsavedResult.GetProperty("devices").GetArrayLength());
        File.Delete(scanLog);
    }

    // Without a Location nothing is saved, so the result claims nothing about saving.
    var temporary = JsonDocument.Parse((await ScanTool(optionScan, "killerscan_scan_network", new { target = "192.168.50.7" })).Text).RootElement;
    Equal(false, temporary.TryGetProperty("saved", out _) || temporary.TryGetProperty("location", out _) || temporary.TryGetProperty("notes", out _));
    Equal("/scan 192.168.50.7 /json /timeout 60 /limit 101 /quick", Arguments());
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_STDERR", null);
    await ScanTool(optionScan, "killerscan_scan_network", new { target = "192.168.50.7", skip = Array.Empty<string>() });
    Equal("/scan 192.168.50.7 /json /timeout 60 /limit 101 /quick", Arguments());

    var probed = await ScanTool(optionScan, "killerscan_probe_host", new { target = "192.168.50.20", location = "site-id", skip = new[] { "snmp" }, adapter = "192.168.50.10" });
    Equal(false, probed.IsError);
    Equal("/probe 192.168.50.20 /json /timeout 60 /limit 1 /location site-id /adapter 192.168.50.10 /skip snmp", Arguments());
    Equal(JsonValueKind.Array, JsonDocument.Parse(probed.Text).RootElement.ValueKind);

    // Bad options are refused before anything is probed, by the adapter and by the host's schema check.
    foreach (var bad in new object[]
    {
        new { target = "198.51.100.7", location = "" }, new { target = "198.51.100.7", location = "   " },
        new { target = "198.51.100.7", location = "two\nlines" }, new { target = "198.51.100.7", location = new string('x', 257) },
        new { target = "198.51.100.7", location = 7 }, new { target = "198.51.100.7", adapter = "" },
        new { target = "198.51.100.7", adapter = "Ethernet\u0000 2" }, new { target = "198.51.100.7", skip = new[] { "nope" } },
        new { target = "198.51.100.7", skip = new[] { "dns", "dns" } }, new { target = "198.51.100.7", skip = "dns" },
        new { target = "198.51.100.7", skip = new[] { "dns,mdns" } },
    })
    {
        foreach (var name in new[] { "killerscan_scan_network", "killerscan_probe_host" })
            Equal(true, (await ScanTool(optionScan, name, bad)).IsError);
        Equal(false, File.Exists(scanLog));
    }
    using var unknownCheck = JsonDocument.Parse("{\"skip\":[\"nope\"]}");
    using var optionSchema = JsonDocument.Parse(optionScan["killerscan_scan_network"].Tool.InputSchema.ToJsonString());
    Equal(false, KillerMCP.Services.Mcp.ToolSchema.Validate(unknownCheck.RootElement, optionSchema.RootElement) is null);

    // A scan waits as long as it was given, from 10 to 300 seconds, and KillerScan is told the same.
    await ScanTool(optionScan, "killerscan_scan_network", new { target = "192.168.50.7", timeout = 300 });
    Equal("/scan 192.168.50.7 /json /timeout 300 /limit 101 /quick", Arguments());
    foreach (var timeout in new object[] { 9, 301, "60" })
    {
        Equal(true, (await ScanTool(optionScan, "killerscan_scan_network", new { target = "192.168.50.7", timeout })).IsError);
        Equal(false, File.Exists(scanLog));
    }

    // Help from before 1.9.6 keeps the text network and vendor answers and offers no History tools.
    Equal(false, optionScan.ContainsKey("killerscan_list_history") || optionScan.ContainsKey("killerscan_history_run"));
    Equal(false, optionScan["killerscan_local_network"].Tool.Description.Contains("link speed", StringComparison.Ordinal));
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_HELP_STYLE", "history");
    var historyScan = (await KillerScanAdapter.CreateAsync(Environment.ProcessPath)).ToDictionary(item => item.Tool.Name);
    Equal(11, historyScan.Count);
    Equal(true, historyScan["killerscan_local_network"].Tool.Description.Contains("link speed", StringComparison.Ordinal));

    // Network comes back as KillerScan's own JSON, adapter, wireless and link speed included.
    var jsonNetwork = JsonDocument.Parse((await ScanTool(historyScan, "killerscan_local_network", new { })).Text).RootElement;
    Equal("192.168.50.0/24", jsonNetwork.GetProperty("subnet").GetString());
    Equal("Intel(R) Ethernet Controller I225-V", jsonNetwork.GetProperty("adapter").GetString());
    Equal(false, jsonNetwork.GetProperty("wireless").GetBoolean());
    Equal(2500000000L, jsonNetwork.GetProperty("linkSpeed").GetInt64());
    foreach (var broken in new[] { "{\"interface\":\"Ethernet\"}", "[]", "not json", "{\"interface\":\"Ethernet\",\"localIp\":7,\"subnet\":\"x\",\"gateway\":\"x\",\"dns\":\"x\"}" })
    {
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_NETWORK_JSON", broken);
        Equal(true, (await ScanTool(historyScan, "killerscan_local_network", new { })).IsError);
    }
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_NETWORK_JSON", null);
    Equal(true, (await ScanTool(historyScan, "killerscan_local_network", new { full = true })).IsError);

    // Vendor reads known from the JSON, and an unknown maker is an answer, not an error.
    var knownVendor = JsonDocument.Parse((await ScanTool(historyScan, "killerscan_mac_vendor", new { mac = "00:00:0C:00:00:00" })).Text).RootElement;
    Equal("Cisco Systems", knownVendor.GetProperty("vendor").GetString());
    Equal(true, knownVendor.GetProperty("known").GetBoolean());
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_VENDOR_UNKNOWN", "1");
    var unknownVendor = await ScanTool(historyScan, "killerscan_mac_vendor", new { mac = "02:00:00:00:00:01" });
    Equal(false, unknownVendor.IsError);
    Equal("Unknown", JsonDocument.Parse(unknownVendor.Text).RootElement.GetProperty("vendor").GetString());
    Equal(false, JsonDocument.Parse(unknownVendor.Text).RootElement.GetProperty("known").GetBoolean());
    // An exit code that disagrees with known, or any other failure, is an error.
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT", "0");
    Equal(true, (await ScanTool(historyScan, "killerscan_mac_vendor", new { mac = "02:00:00:00:00:01" })).IsError);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_VENDOR_UNKNOWN", null);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT", "4");
    Equal(true, (await ScanTool(historyScan, "killerscan_mac_vendor", new { mac = "00:00:0C:00:00:00" })).IsError);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT", null);

    // History reads only, lists every Location or one, and takes a run by number or by its scannedAt.
    foreach (var name in new[] { "killerscan_list_history", "killerscan_history_run" })
    {
        var historySafety = ToolSafetyChecks.Hints(historyScan[name]);
        Equal(true, historySafety.GetProperty("readOnlyHint").GetBoolean());
        Equal(false, historySafety.GetProperty("openWorldHint").GetBoolean());
    }
    var historyList = await ScanTool(historyScan, "killerscan_list_history", new { });
    Equal(false, historyList.IsError);
    Equal("/history /json", Arguments());
    Equal(1, JsonDocument.Parse(historyList.Text).RootElement[0].GetProperty("number").GetInt32());
    Equal(false, (await ScanTool(historyScan, "killerscan_list_history", new { location = " Main Office " })).IsError);
    Equal("/history /location Main Office /json", Arguments());
    Equal(false, (await ScanTool(historyScan, "killerscan_history_run", new { run = "2" })).IsError);
    Equal("/history 2 /json", Arguments());
    Equal(false, (await ScanTool(historyScan, "killerscan_history_run", new { run = "2026-11-21T10:13:54.8350707-08:00", location = "a1", compare = true })).IsError);
    Equal("/history 2026-11-21T10:13:54.8350707-08:00 /location a1 /compare /json", Arguments());
    Equal(false, (await ScanTool(historyScan, "killerscan_history_run", new { run = "2026-11-21T18:13:54.8350707Z", compare = false })).IsError);
    Equal("/history 2026-11-21T18:13:54.8350707Z /json", Arguments());
    foreach (var bad in new object[]
    {
        new { run = "0" }, new { run = "-1" }, new { run = "/speedtest" }, new { run = "1 /speedtest" }, new { run = "" },
        new { run = "12345678901" }, new { run = "2026-11-21" }, new { run = "yesterday" }, new { run = "١" },
        new { run = 2 }, new { run = "2", compare = "yes" }, new { run = "2", location = "" }, new { run = "2", location = "two\nlines" },
        new { run = "2", extra = true },
    })
    {
        Equal(true, (await ScanTool(historyScan, "killerscan_history_run", bad)).IsError);
        Equal(false, File.Exists(scanLog));
    }
    Equal(true, (await ScanTool(historyScan, "killerscan_list_history", new { location = "" })).IsError);
    Equal(true, (await ScanTool(historyScan, "killerscan_list_history", new { run = "2" })).IsError);
    Equal(false, File.Exists(scanLog));
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT", "3");
    var missingRun = await ScanTool(historyScan, "killerscan_history_run", new { run = "99" });
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT", null);
    Equal(true, missingRun.IsError);
    Equal(true, missingRun.Text.Contains("no saved run", StringComparison.Ordinal));
    File.Delete(scanLog);

    // Watch takes what KillerScan takes, up to 60 samples and 60 seconds apart, inside the ten-minute budget.
    Equal(false, (await ScanTool(historyScan, "killerscan_watch_hosts", new { targets = new[] { "192.168.50.20" }, count = 60, interval = 8 })).IsError);
    Equal(false, (await ScanTool(historyScan, "killerscan_watch_hosts", new { targets = new[] { "192.168.50.20" }, count = 9, interval = 60 })).IsError);
    var overBudget = await ScanTool(historyScan, "killerscan_watch_hosts", new { targets = new[] { "192.168.50.20" }, count = 60, interval = 60 });
    Equal(true, overBudget.IsError && overBudget.Text.Contains("ten-minute", StringComparison.Ordinal));
    Equal(true, (await ScanTool(historyScan, "killerscan_watch_hosts", new { targets = new[] { "192.168.50.20" }, count = 61 })).IsError);
    Equal(true, (await ScanTool(historyScan, "killerscan_watch_hosts", new { targets = new[] { "192.168.50.20" }, interval = 61 })).IsError);
    var watchProperties = historyScan["killerscan_watch_hosts"].Tool.InputSchema["properties"]!.AsObject();
    Equal(60, watchProperties["count"]!["maximum"]!.GetValue<int>());
    Equal(60, watchProperties["interval"]!["maximum"]!.GetValue<int>());

    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_ARGS_LOG", null);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_HELP_STYLE", null);
    using var probe = JsonDocument.Parse("{\"target\":\"192.168.50.20\"}");
    Equal(false, (await scanByName["killerscan_probe_host"].CallAsync(probe.RootElement, CancellationToken.None)).IsError);
    using var vendor = JsonDocument.Parse("{\"mac\":\"00:00:0C:00:00:00\"}");
    Equal("Cisco Systems", JsonDocument.Parse((await scanByName["killerscan_mac_vendor"].CallAsync(vendor.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("vendor").GetString());
    using var target = JsonDocument.Parse("{\"target\":\"example.com\"}");
    Equal(false, (await scanByName["killerscan_ping"].CallAsync(target.RootElement, CancellationToken.None)).IsError);
    Equal(false, (await scanByName["killerscan_trace_route"].CallAsync(target.RootElement, CancellationToken.None)).IsError);
    Equal(true, (await scanByName["killerscan_diagnose_host"].CallAsync(target.RootElement, CancellationToken.None)).IsError);
    Equal(false, (await scanByName["killerscan_diagnose_host"].CallAsync(probe.RootElement, CancellationToken.None)).IsError);
    using var targets = JsonDocument.Parse("{\"targets\":[\"192.168.50.20\"]}");
    Equal(false, (await scanByName["killerscan_watch_hosts"].CallAsync(targets.RootElement, CancellationToken.None)).IsError);
    // KillerMCP has one speed test, in its network group.
    Equal(false, scanByName.Keys.Any(name => name.Contains("speed", StringComparison.Ordinal)));
    using var badTarget = JsonDocument.Parse("{\"target\":\"example.com\"}");
    Equal(true, (await scanByName["killerscan_probe_host"].CallAsync(badTarget.RootElement, CancellationToken.None)).IsError);
    // A MAC address has a fixed shape, and a vendor lookup that fails is an error even if it printed something.
    foreach (var mac in new[] { "00:00:0C:00:00:00 /speedtest", "0x0000.0C00.0000", "00:00:0C:00:00:00:00", "zz00:0C:00:00:00:00", "00:00:0C:00:00:00\n" })
    {
        using var badMac = JsonDocument.Parse(JsonSerializer.Serialize(new { mac }));
        Equal(true, (await scanByName["killerscan_mac_vendor"].CallAsync(badMac.RootElement, CancellationToken.None)).IsError);
    }
    foreach (var mac in new[] { "00-00-0C-00-00-00", "00000C000000", "0000.0C00.0000" })
    {
        using var goodMac = JsonDocument.Parse(JsonSerializer.Serialize(new { mac }));
        Equal(false, (await scanByName["killerscan_mac_vendor"].CallAsync(goodMac.RootElement, CancellationToken.None)).IsError);
    }
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT", "4");
    Equal(true, (await scanByName["killerscan_mac_vendor"].CallAsync(vendor.RootElement, CancellationToken.None)).IsError);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_EXIT", null);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN", null);
    Console.WriteLine("PASS native KillerScan adapters");

    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SHELL", "1");
    var shellAdapters = await KillerShellAdapter.CreateAsync(Environment.ProcessPath);
    Equal(10, shellAdapters.Count);
    var shellByName = shellAdapters.ToDictionary(item => item.Tool.Name);
    using var search = JsonDocument.Parse(JsonSerializer.Serialize(new { root, name = "*.txt", limit = 2 }));
    var searchResult = await shellByName["killershell_search_files"].CallAsync(search.RootElement, CancellationToken.None);
    Equal(false, searchResult.IsError);
    Equal("notes.txt", Path.GetFileName(JsonDocument.Parse(searchResult.Text).RootElement.GetProperty("results")[0].GetProperty("path").GetString()));
    using var missingSearch = JsonDocument.Parse(JsonSerializer.Serialize(new { root }));
    Equal(true, (await shellByName["killershell_search_files"].CallAsync(missingSearch.RootElement, CancellationToken.None)).IsError);
    using var shellPath = JsonDocument.Parse(JsonSerializer.Serialize(new { path = root }));
    Equal("notes.txt", JsonDocument.Parse((await shellByName["killershell_list_directory"].CallAsync(shellPath.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("entries")[0].GetProperty("name").GetString());
    Equal(false, JsonDocument.Parse((await shellByName["killershell_file_info"].CallAsync(shellPath.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("isDirectory").GetBoolean());
    Equal("fixture text", JsonDocument.Parse((await shellByName["killershell_read_text_file"].CallAsync(shellPath.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("text").GetString());
    using var emptyShell = JsonDocument.Parse("{}");
    Equal("fixture", JsonDocument.Parse((await shellByName["killershell_list_processes"].CallAsync(emptyShell.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("processes")[0].GetProperty("name").GetString());
    Equal("Fixture", JsonDocument.Parse((await shellByName["killershell_list_services"].CallAsync(emptyShell.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("services")[0].GetProperty("name").GetString());
    using var eventArgs = JsonDocument.Parse("{\"log\":\"System\",\"limit\":1}");
    Equal(1000, JsonDocument.Parse((await shellByName["killershell_read_event_log"].CallAsync(eventArgs.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("events")[0].GetProperty("id").GetInt32());
    using var registryArgs = JsonDocument.Parse("{\"path\":\"HKEY_CURRENT_USER\\\\Software\",\"limit\":1}");
    Equal("Fixture", JsonDocument.Parse((await shellByName["killershell_read_registry_key"].CallAsync(registryArgs.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("values")[0].GetProperty("name").GetString());
    Equal("C:\\", JsonDocument.Parse((await shellByName["killershell_list_drives"].CallAsync(emptyShell.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("drives")[0].GetProperty("name").GetString());
    var shellHashFile = Path.Combine(root, "hash-fixture.txt");
    File.WriteAllText(shellHashFile, "fixture hash input");
    using var shellHashPath = JsonDocument.Parse(JsonSerializer.Serialize(new { path = shellHashFile }));
    Equal(64, JsonDocument.Parse((await shellByName["killershell_hash_file"].CallAsync(shellHashPath.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("hash").GetString()!.Length);
    // detail and filter exist because the fake help names them; storage is offered only from KillerShell 1.5.1, which this fake executable is not.
    Equal(false, shellByName.ContainsKey("killershell_storage_report"));
    Equal(true, shellByName["killershell_list_processes"].Tool.InputSchema["properties"]!.AsObject().ContainsKey("detail"));
    using var detailArgs = JsonDocument.Parse("{\"limit\":5,\"detail\":true,\"filter\":\"fix\"}");
    var detailRow = JsonDocument.Parse((await shellByName["killershell_list_processes"].CallAsync(detailArgs.RootElement, CancellationToken.None)).Text).RootElement.GetProperty("processes")[0];
    Equal("fixture.exe /detail", detailRow.GetProperty("commandLine").GetString());
    Equal<string?>(null, detailRow.GetProperty("filter").GetString());
    using var badDetail = JsonDocument.Parse("{\"detail\":\"yes\"}");
    Equal(true, (await shellByName["killershell_list_services"].CallAsync(badDetail.RootElement, CancellationToken.None)).IsError);
    // Detail rows stay opt-in, and secret-looking values are masked before a row leaves the host.
    Equal(false, shellByName["killershell_list_processes"].Tool.InputSchema["properties"]!["detail"]!["default"]!.GetValue<bool>());
    Equal("app.exe --password *** --verbose", KillerShellAdapter.MaskSecrets("app.exe --password hunter2 --verbose"));
    Equal("app.exe --password=***", KillerShellAdapter.MaskSecrets("app.exe --password=hunter2"));
    Equal("svc.exe --token *** --api-key *** run", KillerShellAdapter.MaskSecrets("svc.exe --token abc123 --api-key \"k e y\" run"));
    Equal("curl -H \"Authorization: Bearer ***\" url", KillerShellAdapter.MaskSecrets("curl -H \"Authorization: Bearer abc.def\" url"));
    Equal("x.exe /c \"Server=db;User Id=sa;Password=***;Database=x\"", KillerShellAdapter.MaskSecrets("x.exe /c \"Server=db;User Id=sa;Password=p@ss w0rd;Database=x\""));
    Equal("plain.exe --verbose", KillerShellAdapter.MaskSecrets("plain.exe --verbose"));
    // KS-P mask table: each row is input then the expected masked text.
    string[][] maskTable =
    [
        ["app.exe --client-secret s3 --x", "app.exe --client-secret *** --x"],
        ["app.exe --access-token t1 --x", "app.exe --access-token *** --x"],
        ["app.exe --auth-token t1 --x", "app.exe --auth-token *** --x"],
        ["app.exe --refresh-token t1 --x", "app.exe --refresh-token *** --x"],
        ["app.exe --db-password p1 --x", "app.exe --db-password *** --x"],
        ["app.exe --db-pwd=p1 --x", "app.exe --db-pwd=*** --x"],
        ["app.exe --old-passwd p1 --x", "app.exe --old-passwd *** --x"],
        ["app.exe --service-credential c1 --x", "app.exe --service-credential *** --x"],
        ["app.exe --api_key=k1 --x", "app.exe --api_key=*** --x"],
        ["app.exe --apikey k1 --x", "app.exe --apikey *** --x"],
        ["app.exe /my-secret s1 /x", "app.exe /my-secret *** /x"],
        ["git clone https://user:pass@host/repo.git", "git clone https://user:***@host/repo.git"],
        ["git clone https://user:p@ss@host/repo.git", "git clone https://user:***@host/repo.git"],
        ["x.exe \"Server=a;AccountKey=abc==;EndpointSuffix=core\"", "x.exe \"Server=a;AccountKey=***;EndpointSuffix=core\""],
        ["Endpoint=sb://x;SharedAccessKey=k/y+z=;EntityPath=q", "Endpoint=sb://x;SharedAccessKey=***;EntityPath=q"],
        ["BlobEndpoint=b;SharedAccessSignature=sv=2020&sig=abc%3D;Other=1", "BlobEndpoint=b;SharedAccessSignature=***;Other=1"],
        ["x.exe client_secret=abc123;scope=read", "x.exe client_secret=***;scope=read"],
        ["curl -H \"Authorization: Bearer abc.def\" url", "curl -H \"Authorization: Bearer ***\" url"],
        ["curl -H \"Authorization: Digest username=\\\"u\\\", realm=\\\"r\\\", response=\\\"x\\\"\" url", "curl -H \"Authorization: Digest ***\" url"],
        ["curl -H 'Authorization: Digest username=\"u\", response=\"x\"' url", "curl -H 'Authorization: Digest ***' url"],
        ["curl -H 'Authorization: AWS4-HMAC-SHA256 Credential=AKIA/20200101/us/s3/aws4_request, SignedHeaders=host, Signature=ab' url", "curl -H 'Authorization: AWS4-HMAC-SHA256 ***' url"],
        ["curl -H \"Authorization: Mystery abc def\" url", "curl -H \"Authorization: ***\" url"],
        ["Authorization: Basic dXNlcjpwYXNz and more", "Authorization: Basic ***"],
        ["x.exe \"Server=a;Pwd={a;b};Database=x\"", "x.exe \"Server=a;Pwd=***;Database=x\""],
        ["Server=a;Pwd={a}}b;c};Database=x", "Server=a;Pwd=***;Database=x"],
        ["Server=a;Password=a'b;Database=x", "Server=a;Password=***;Database=x"],
        ["Server=a;Password='a;b';Database=x", "Server=a;Password=***;Database=x"],
        ["app.exe --password \"a\\\"b c\" --verbose", "app.exe --password *** --verbose"],
        ["app.exe --password=a'b --verbose", "app.exe --password=*** --verbose"],
        ["app.exe --password=x --port 5 --verbose", "app.exe --password=*** --port 5 --verbose"],
        ["app.exe --port 5 --verbose --pass-through", "app.exe --port 5 --verbose --pass-through"],
    ];
    foreach (var row in maskTable) Equal(row[1], KillerShellAdapter.MaskSecrets(row[0]));
    // Masked text, quotes, backslashes and a cut inside a surrogate pair all leave valid JSON rows.
    string awkwardLine = "app.exe --password \"a\\\"b c\" \\ \"q\\" + new string('x', 1019) + "\U0001F600tail";
    var awkward = JsonDocument.Parse(KillerShellAdapter.ProtectDetailRows(
        JsonSerializer.Serialize(new { processes = new[] { new { name = "a", pid = 1, commandLine = awkwardLine } } }), "processes")).RootElement;
    Equal(true, awkward.GetProperty("processes")[0].GetProperty("commandLine").GetString()!.StartsWith("app.exe --password *** ", StringComparison.Ordinal));
    foreach (var toolName in new[] { "killershell_list_processes", "killershell_list_services" })
    {
        string toolText = shellByName[toolName].Tool.Description;
        Equal(true, toolText.Contains("best effort", StringComparison.OrdinalIgnoreCase) && toolText.Contains("unusual forms", StringComparison.OrdinalIgnoreCase));
    }
    string longLine = "tool.exe " + new string('a', 3000);
    var protectedProcesses = JsonDocument.Parse(KillerShellAdapter.ProtectDetailRows(
        JsonSerializer.Serialize(new { processes = new[] { new { name = "tool", pid = 1, path = "C:\\tool.exe", commandLine = "tool.exe --token abc" }, new { name = "long", pid = 2, path = "C:\\long.exe", commandLine = longLine } }, limitReached = false }), "processes")).RootElement;
    Equal("tool.exe --token ***", protectedProcesses.GetProperty("processes")[0].GetProperty("commandLine").GetString());
    Equal("C:\\tool.exe", protectedProcesses.GetProperty("processes")[0].GetProperty("path").GetString());
    Equal(true, protectedProcesses.GetProperty("processes")[1].GetProperty("commandLine").GetString()!.Length <= 1100);
    Equal(false, protectedProcesses.GetProperty("limitReached").GetBoolean());
    var protectedServices = JsonDocument.Parse(KillerShellAdapter.ProtectDetailRows(
        JsonSerializer.Serialize(new { services = new[] { new { name = "svc", path = "\"C:\\svc.exe\" --password hunter2", startMode = "Auto" } } }), "services")).RootElement;
    Equal("\"C:\\svc.exe\" --password ***", protectedServices.GetProperty("services")[0].GetProperty("path").GetString());
    Equal("Auto", protectedServices.GetProperty("services")[0].GetProperty("startMode").GetString());
    // 100 detail rows can carry command lines of up to 32,767 characters each, so detail raises the output cap.
    Equal(262144, KillerShellAdapter.OutputLimit(false));
    Equal(true, KillerShellAdapter.OutputLimit(true) >= 100 * 33000);
    Equal(true, shellByName["killershell_list_processes"].Tool.Description.Contains("command line", StringComparison.OrdinalIgnoreCase));
    Equal(true, shellByName["killershell_list_services"].Tool.Description.Contains("command line", StringComparison.OrdinalIgnoreCase));
    string processFilterText = shellByName["killershell_list_processes"].Tool.InputSchema["properties"]!["filter"]!["description"]!.GetValue<string>();
    string serviceFilterText = shellByName["killershell_list_services"].Tool.InputSchema["properties"]!["filter"]!["description"]!.GetValue<string>();
    Equal(true, processFilterText.Contains("PID", StringComparison.Ordinal) && processFilterText.Contains("command line", StringComparison.OrdinalIgnoreCase));
    Equal(true, serviceFilterText.Contains("display name", StringComparison.OrdinalIgnoreCase) && !serviceFilterText.Contains("PID", StringComparison.Ordinal));
    // Storage asks KillerShell to stop on its own before the host gives up on the process.
    Equal("storage|C:\\data|--limit|7|--max-seconds|25", string.Join("|", KillerShellAdapter.StorageArguments("C:\\data", 7, true)));
    Equal("storage|C:\\data|--limit|7", string.Join("|", KillerShellAdapter.StorageArguments("C:\\data", 7, false)));
    Equal(TimeSpan.FromSeconds(35), KillerShellAdapter.StorageTimeout);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SHELL", null);
    Console.WriteLine("PASS native KillerShell adapter");

    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SHOT", "1");
    var shotAdapters = await KillerShotAdapter.CreateAsync(Environment.ProcessPath);
    Equal(10, shotAdapters.Count);
    var shotByName = shotAdapters.ToDictionary(item => item.Tool.Name);
    async Task<AppCallResult> Shot(string name, object arguments)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(arguments));
        return await shotByName[name].CallAsync(document.RootElement, CancellationToken.None);
    }
    string[] ShotArgs(AppCallResult call) => JsonDocument.Parse(call.Text).RootElement.GetProperty("args").EnumerateArray().Select(item => item.GetString()!).ToArray();
    Equal(1, JsonDocument.Parse((await Shot("killershot_list_monitors", new { })).Text).RootElement.GetProperty("monitors").GetArrayLength());
    Equal(true, (await Shot("killershot_list_monitors", new { limit = 1 })).IsError);
    Equal("7", JsonDocument.Parse((await Shot("killershot_list_windows", new { limit = 7 })).Text).RootElement.GetProperty("windows")[0].GetProperty("limit").GetString());
    var monitorShot = await Shot("killershot_capture_monitor", new { monitor = "2" });
    Equal(false, monitorShot.IsError);
    var monitorArgs = ShotArgs(monitorShot);
    // A capture saves only the requested file and stays out of the library unless the call asks to keep it there.
    Equal(true, monitorArgs.SequenceEqual(["capture", "--mode", "monitor", "--monitor", "2", "--no-clipboard", "--save", "--no-recent", "--json"]));
    Equal(true, (await Shot("killershot_capture_monitor", new { monitor = "0" })).IsError);
    var allArgs = ShotArgs(await Shot("killershot_capture_all", new { clipboard = true, cursor = false, delay = 2, output = root, keepInLibrary = true }));
    Equal(true, allArgs.SequenceEqual(["capture", "--mode", "all", "--out", root, "--clipboard", "--no-cursor", "--delay", "2", "--save", "--json"]));
    Equal(true, (await Shot("killershot_capture_all", new { output = "relative.png" })).IsError);
    Equal(true, ShotArgs(await Shot("killershot_capture_window", new { window = "Fixture" })).Contains("Fixture"));
    Equal(true, (await Shot("killershot_capture_window", new { })).IsError);
    Equal(true, ShotArgs(await Shot("killershot_capture_region", new { x = -10, y = 0, width = 640, height = 360 })).Contains("-10,0,640,360"));
    Equal(true, (await Shot("killershot_capture_region", new { x = 0, y = 0, width = 640 })).IsError);
    var recordArgs = ShotArgs(await Shot("killershot_record", new { mode = "monitor", monitor = "primary", seconds = 5, format = "gif" }));
    // A recording has no sound unless the call asks for it, whatever KillerShot's saved setting is.
    Equal(true, recordArgs.SequenceEqual(["record", "--mode", "monitor", "--seconds", "5", "--monitor", "primary", "--format", "gif", "--sound", "none", "--json"]));
    var micArgs = ShotArgs(await Shot("killershot_record", new { mode = "all", seconds = 5, format = "mp4", sound = "mic" }));
    Equal("mic", micArgs[Array.IndexOf(micArgs, "--sound") + 1]);
    Equal(1, micArgs.Count(item => item == "--sound"));
    Equal(true, (await Shot("killershot_record", new { mode = "region", seconds = 5 })).IsError);
    Equal(true, (await Shot("killershot_record", new { mode = "all", monitor = "1", seconds = 5 })).IsError);
    Equal(true, (await Shot("killershot_record", new { mode = "all", seconds = 301 })).IsError);
    Equal(true, (await Shot("killershot_record", new { mode = "all", seconds = 3, sound = "loud" })).IsError);
    Equal("5", JsonDocument.Parse((await Shot("killershot_recent", new { limit = 5 })).Text).RootElement.GetProperty("limit").GetString());
    var image = Path.Combine(root, "shot.png");
    File.WriteAllText(image, "fixture");
    Equal(image, JsonDocument.Parse((await Shot("killershot_open_in_editor", new { path = image })).Text).RootElement.GetProperty("opened").GetString());
    Equal(true, (await Shot("killershot_open_in_editor", new { path = Path.Combine(root, "missing.png") })).IsError);
    Equal(false, (await Shot("killershot_settings", new { })).IsError);
    // An app that exits while a process it started still holds its output must not hold the call
    // until the timeout; the result comes back shortly after the app exits.
    var orphanFile = Path.Combine(root, "orphan.pid");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SHOT_ORPHAN", orphanFile);
    var orphanStarted = System.Diagnostics.Stopwatch.StartNew();
    var orphanResult = await Shot("killershot_capture_all", new { });
    var orphanSeconds = orphanStarted.Elapsed.TotalSeconds;
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SHOT_ORPHAN", null);
    try { System.Diagnostics.Process.GetProcessById(int.Parse(File.ReadAllText(orphanFile))).Kill(); } catch (Exception orphanError) when (orphanError is ArgumentException or InvalidOperationException or FormatException or IOException) { }
    if (orphanResult.IsError || orphanSeconds > 10) throw new InvalidOperationException($"A capture whose app left a process holding its output took {orphanSeconds:0.0} s: {orphanResult.Text}");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SHOT", null);
    Console.WriteLine("PASS native KillerShot adapters");
    await KillerShotReviewChecks.RunAsync(Environment.ProcessPath!, root);
    await KillerShotEnhancedChecks.RunAsync(Environment.ProcessPath!, root);

    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_NOTES", "1");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_KILLENDAR", "1");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SHELL", "1");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN", "1");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF", "1");
    var integrationAdapters = IntegrationAdapter.Create(Environment.ProcessPath, Environment.ProcessPath, Environment.ProcessPath, Environment.ProcessPath, Environment.ProcessPath);
    Equal(13, integrationAdapters.Count);
    var integrationByName = integrationAdapters.ToDictionary(item => item.Tool.Name);
    async Task<AppCallResult> Integration(string name, object arguments)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(arguments));
        return await integrationByName[name].CallAsync(document.RootElement, CancellationToken.None);
    }
    // Scan reports follow the same scope rule as a direct scan, given a target or not.
    var reportScanLog = Path.Combine(root, "report-scan-args.txt");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_ARGS_LOG", reportScanLog);
    Equal(false, (await Integration("killerscan_save_report_note", new { limit = 5 })).IsError);
    Equal(true, File.ReadAllText(reportScanLog).StartsWith("/scan 192.168.50.0/24 ", StringComparison.Ordinal));
    Equal(false, (await Integration("killerscan_save_report_note", new { target = "192.168.50.0/24", limit = 5 })).IsError);
    Equal(true, File.ReadAllText(reportScanLog).StartsWith("/scan 192.168.50.0/24 ", StringComparison.Ordinal));
    File.Delete(reportScanLog);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_SUBNET", "10.0.0.0/16");
    Equal(true, (await Integration("killerscan_save_report_note", new { limit = 5 })).IsError);
    Equal(true, (await Integration("killerscan_export_report_pdf", new { output = Path.Combine(root, "wide-scan.pdf") })).IsError);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_SUBNET", null);
    // The HTML report is KillerScan's own export, staged privately and published to a new path only.
    File.Delete(reportScanLog);
    var htmlReport = Path.Combine(root, "scan-report.html");
    var htmlResult = await Integration("killerscan_export_report_html", new { target = "192.168.50.7", theme = "trashpolka", output = htmlReport });
    Equal(false, htmlResult.IsError);
    Equal(true, File.ReadAllText(reportScanLog).StartsWith("/scan 192.168.50.7 /timeout 60 /limit 100 /quick /export ", StringComparison.Ordinal));
    Equal(true, File.ReadAllText(reportScanLog).EndsWith("report.html /theme trashpolka /quiet", StringComparison.Ordinal));
    Equal(true, File.ReadAllText(htmlReport).Contains("KillerScan report", StringComparison.Ordinal));
    Equal("trashpolka", JsonDocument.Parse(htmlResult.Text).RootElement.GetProperty("theme").GetString());
    File.Delete(reportScanLog);
    Equal(false, (await Integration("killerscan_export_report_html", new { output = Path.Combine(root, "scan-default.htm") })).IsError);
    Equal(true, File.ReadAllText(reportScanLog).Contains("/theme dark /quiet", StringComparison.Ordinal));
    File.Delete(reportScanLog);
    foreach (var bad in new object[]
    {
        new { output = htmlReport }, new { output = Path.Combine(root, "report.pdf") }, new { output = "relative.html" },
        new { output = Path.Combine(root, "missing-folder", "report.html") }, new { theme = "neon", output = Path.Combine(root, "neon.html") },
        new { theme = "/speedtest", output = Path.Combine(root, "flag.html") }, new { limit = 0, output = Path.Combine(root, "zero.html") },
        new { target = "192.168.1/24", output = Path.Combine(root, "short.html") }, new { output = Path.Combine(root, "extra.html"), extra = 1 },
    })
    {
        Equal(true, (await Integration("killerscan_export_report_html", bad)).IsError);
        Equal(false, File.Exists(reportScanLog));
    }
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_NO_EXPORT", "1");
    Equal(true, (await Integration("killerscan_export_report_html", new { output = Path.Combine(root, "unwritten.html") })).IsError);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_NO_EXPORT", null);
    Equal(false, File.Exists(Path.Combine(root, "unwritten.html")));
    File.Delete(reportScanLog);
    var htmlSafety = ToolSafetyChecks.Hints(integrationAdapters.Single(item => item.Tool.Name == "killerscan_export_report_html"));
    Equal(false, htmlSafety.GetProperty("readOnlyHint").GetBoolean());
    Equal(false, htmlSafety.GetProperty("destructiveHint").GetBoolean());
    Equal(true, (await Integration("killerscan_save_report_note", new { target = "192.168.1/24" })).IsError);
    Equal(false, File.Exists(reportScanLog));
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_SUBNET", null);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN_ARGS_LOG", null);
    Equal(false, (await Integration("killendar_save_agenda_note", new { date = "2026-09-28", days = 7, limit = 5 })).IsError);
    Equal(false, (await Integration("killershell_save_directory_note", new { path = root, limit = 5 })).IsError);
    Equal(false, (await Integration("killerpdf_save_pages_as_notes", new { path = sourceOne, pages = "1", dpi = 150 })).IsError);
    // Cross-app tools take PDFs up to the same 512 MiB as the KillerPDF tools.
    var oversizedPdf = Path.Combine(root, "oversized.pdf");
    using (var oversizedStream = File.Create(oversizedPdf)) oversizedStream.SetLength(512L * 1024 * 1024 + 1);
    var oversizedResult = await Integration("killerpdf_save_text_as_note", new { path = oversizedPdf });
    Equal(true, oversizedResult.IsError);
    Equal(true, oversizedResult.Text.Contains("512 MiB", StringComparison.Ordinal));
    Equal(true, (await Integration("killerpdf_save_pages_as_notes", new { path = oversizedPdf, pages = "1" })).IsError);
    File.Delete(oversizedPdf);
    // Arguments of the wrong kind get the tool's own message instead of an internal error.
    Equal(true, (await Integration("killernotes_export_pdf", new { id = "1", output = Path.Combine(root, "typed.pdf") })).IsError);
    Equal(true, (await Integration("killernotes_export_notes_pdf", new { ids = new object[] { "1" }, output = Path.Combine(root, "typed-notes.pdf") })).IsError);
    Equal(true, (await Integration("killerscan_save_report_note", new { limit = "5" })).IsError);
    Equal(true, (await Integration("killerpdf_save_pages_as_notes", new { path = sourceOne, pages = "1", dpi = "150" })).IsError);
    Equal(true, (await Integration("killerpdf_save_pages_as_notes", new { path = sourceOne, pages = "1;2" })).IsError);
    // Page lists are ASCII digits only, with nothing after the last range.
    Equal(true, (await Integration("killerpdf_save_pages_as_notes", new { path = sourceOne, pages = "1-2\n" })).IsError);
    Equal(true, (await Integration("killerpdf_save_text_as_note", new { path = sourceOne, pages = ((char)0x661).ToString() })).IsError);
    // Hardened HTML holds no base or meta tag but its own, however the content nests, splits or
    // encodes them. A browser starts such a tag only at a literal less-than sign and tag name.
    var tricks = "<me<meta http-equiv=refresh content=\"0; url=file://evil/share\">ta http-equiv=\"refresh\" content=\"0; url=file://evil/nested\">"
        + "<<meta x>meta http-equiv=refresh content=\"0; url=file://evil/joined\">"
        + "<meta http-equiv=\"&#x72;efresh\" content=\"0; url=file://evil/encoded\">"
        + "<meta content=\"a>b\" http-equiv=refresh>"
        + "<svg><style><meta http-equiv=refresh content=\"0; url=file://evil/svg\"></style></svg>"
        + "<BASE\thref=file://evil/><base/href=file://evil/><p>kept</p>";
    var hardened = IntegrationAdapter.Harden(tricks);
    Equal(2, System.Text.RegularExpressions.Regex.Matches(hardened, @"<(?:meta|base)(?:[\t\n\f\r />]|\z)", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Count);
    Equal(true, hardened.Contains("<p>kept</p>", StringComparison.Ordinal));
    // Disabled tags leave no visible markup in the page, so a report's own head stays out of its PDF.
    Equal(false, IntegrationAdapter.Harden("<!doctype html><html><head><meta charset=\"utf-8\"><title>Report</title></head><body><p>x</p></body></html>").Contains("&lt;", StringComparison.Ordinal));

    // A call cancelled while its input is written still stops the app it started.
    if (OperatingSystem.IsWindows())
    {
        var pidFile = Path.Combine(root, "cancelled-input.pid");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var stopped = false;
        try { await ProcessRunner.RunAsync("powershell.exe", ["-NoProfile", "-Command", $"$PID | Set-Content -LiteralPath '{pidFile}'; Start-Sleep -Seconds 60"], TimeSpan.FromSeconds(60), 4096, cancelled.Token, "secret"); }
        catch (OperationCanceledException) { stopped = true; }
        Equal(true, stopped);
        await Task.Delay(5000);
        if (File.Exists(pidFile))
        {
            var leftover = int.Parse(File.ReadAllText(pidFile).Trim(), System.Globalization.CultureInfo.InvariantCulture);
            try
            {
                using var survivor = System.Diagnostics.Process.GetProcessById(leftover);
                survivor.Kill(true);
                throw new InvalidOperationException("A call cancelled while writing its input left its app running.");
            }
            catch (ArgumentException) { }
        }
        Console.WriteLine("PASS cancelled input stops the app");

        // A host that ends stops only the app processes started to end with it, such as asking an app for
        // its commands. A KillerBench repair running in the background keeps running, and work of that
        // kind that starts after the host began stopping is stopped too.
        string Sleeper(string pidPath) => $"$PID | Set-Content -LiteralPath '{pidPath}'; Start-Sleep -Seconds 30";
        var keptPid = Path.Combine(root, "kept.pid");
        var endedPid = Path.Combine(root, "ended.pid");
        var kept = ProcessRunner.RunAsync("powershell.exe", ["-NoProfile", "-Command", Sleeper(keptPid)], TimeSpan.FromSeconds(60), 4096);
        var ended = AppProcesses.StopWithHost(() => ProcessRunner.RunAsync("powershell.exe", ["-NoProfile", "-Command", Sleeper(endedPid)], TimeSpan.FromSeconds(60), 4096));
        for (var wait = 0; wait < 60 && !(File.Exists(keptPid) && File.Exists(endedPid)); wait++) await Task.Delay(250);
        Equal(true, File.Exists(keptPid) && File.Exists(endedPid));
        AppProcesses.StopAll();
        Equal(true, await Task.WhenAny(ended, Task.Delay(10000)) == ended);
        await Task.Delay(1000);
        Equal(false, kept.IsCompleted);
        using (var keptProcess = System.Diagnostics.Process.GetProcessById(int.Parse(File.ReadAllText(keptPid).Trim(), System.Globalization.CultureInfo.InvariantCulture))) keptProcess.Kill(true);
        await kept;
        var late = AppProcesses.StopWithHost(async () => { try { return (await ProcessRunner.RunAsync("powershell.exe", ["-NoProfile", "-Command", "Start-Sleep -Seconds 30"], TimeSpan.FromSeconds(60), 4096)).ExitCode; } catch (InvalidOperationException) { return -1; } });
        Equal(true, await Task.WhenAny(late, Task.Delay(10000)) == late);
        Console.WriteLine("PASS a closing host stops only its own app processes");
    }
    // When a later page cannot be saved, the result still names the notes already created.
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_NOTES_IMPORT_FAIL", "page-2");
    var partialPages = await Integration("killerpdf_save_pages_as_notes", new { path = sourceOne, pages = "1-2" });
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_NOTES_IMPORT_FAIL", null);
    Equal(true, partialPages.IsError);
    Equal(true, partialPages.Text.Contains("\"created\"", StringComparison.Ordinal) && partialPages.Text.Contains("43", StringComparison.Ordinal));
    Equal(42, JsonDocument.Parse((await Integration("killerpdf_save_text_as_note", new { path = sourceOne, pages = "1", title = "Fixture text" })).Text).RootElement.GetProperty("id").GetInt32());
    Equal(true, (await Integration("killerpdf_save_text_as_note", new { path = sourceOne, pages = "first" })).IsError);
    Equal(42, JsonDocument.Parse((await Integration("killerpdf_save_report_as_note", new { path = sourceOne, report = "signatures" })).Text).RootElement.GetProperty("id").GetInt32());
    Equal(true, (await Integration("killerpdf_save_report_as_note", new { path = sourceOne, report = "everything" })).IsError);
    Equal(true, (await Integration("killernotes_export_notes_pdf", new { ids = Array.Empty<int>(), output = Path.Combine(root, "notes.pdf") })).IsError);
    Equal(true, (await Integration("killer_create_pdf", new { content = "report", output = "relative.pdf" })).IsError);

    // A note or report turned into a PDF must not make Edge contact anything: not a server named by
    // address, not a page a refresh or base element points at, not a frame.
    var edgeInstalled = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }
        .Any(folder => File.Exists(Path.Combine(Environment.GetFolderPath(folder), "Microsoft", "Edge", "Application", "msedge.exe")));
    if (OperatingSystem.IsWindows() && edgeInstalled)
    {
        var trap = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        trap.Start();
        var trapPort = ((System.Net.IPEndPoint)trap.LocalEndpoint).Port;
        var contacts = 0;
        var trapLoop = Task.Run(async () =>
        {
            while (true)
            {
                try { using var trapClient = await trap.AcceptTcpClientAsync(); Interlocked.Increment(ref contacts); }
                catch (Exception trapError) when (trapError is ObjectDisposedException or System.Net.Sockets.SocketException) { return; }
            }
        });
        var trapUrl = $"http://127.0.0.1:{trapPort}";
        var hostile = $"<!doctype html><html><head><base href=\"{trapUrl}/base/\"><META HTTP-EQUIV=\"Refresh\" CONTENT=\"0; url={trapUrl}/refresh\"></head>"
            + $"<body><h1>Fixture note</h1><img src=\"{trapUrl}/image.png\"><img src=\"relative.png\"><iframe src=\"{trapUrl}/frame\"></iframe>"
            + $"<link rel=\"stylesheet\" href=\"{trapUrl}/style.css\"><script>new Image().src='{trapUrl}/script'</script></body></html>";
        var hostileNote = Path.Combine(root, "hostile-note.html");
        File.WriteAllText(hostileNote, hostile);
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_NOTES_HTML", hostileNote);
        var notePdf = Path.Combine(root, "hostile-note.pdf");
        var noteResult = await Integration("killernotes_export_pdf", new { id = 1, output = notePdf });
        var reportPdf = Path.Combine(root, "hostile-report.pdf");
        var reportResult = await Integration("killer_create_pdf", new { content = hostile, output = reportPdf });
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_NOTES_HTML", null);
        await Task.Delay(1000);
        trap.Stop();
        await trapLoop;
        if (contacts != 0) throw new InvalidOperationException($"Rendering a PDF contacted a server {contacts} time(s).");
        if (noteResult.IsError || !File.Exists(notePdf)) throw new InvalidOperationException("The note PDF was not created: " + noteResult.Text);
        if (reportResult.IsError || !File.Exists(reportPdf)) throw new InvalidOperationException("The report PDF was not created: " + reportResult.Text);
        Console.WriteLine("PASS PDF rendering stays offline");
    }
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_NOTES", null);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_KILLENDAR", null);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SHELL", null);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN", null);
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF", null);
    Console.WriteLine("PASS cross-app integration adapters");

    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF", "1");
    try { await PdfReviewChecks.RunAsync(Environment.ProcessPath!, root); }
    finally { Environment.SetEnvironmentVariable("KILLERMCP_FAKE_PDF", null); }
}
finally
{
    if (Directory.Exists(root))
    {
        Directory.Delete(root, true);
    }
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"Expected {expected}, received {actual}.");
    }
}

static void Throws<T>(Action action) where T : Exception
{
    try
    {
        action();
    }
    catch (T)
    {
        return;
    }

    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}
