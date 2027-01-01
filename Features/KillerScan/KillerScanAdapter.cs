using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static KillerMCP.AdapterHelpers;

namespace KillerMCP;

public static partial class KillerScanAdapter
{
    private static readonly IReadOnlySet<int> CompletedNetworkResults = new HashSet<int> { 0, 3 };
    public static async Task<IReadOnlyList<AppAdapter>> CreateAsync(string? path, HttpClient? speedTestClient = null, CancellationToken cancellationToken = default)
    {
        if (!IsFile(path)) return [];
        var help = await Run(path!, ["/help"], 8, 65536, cancellationToken).ConfigureAwait(false);
        if (help.ExitCode != 0) return [];
        var adapters = new List<AppAdapter>();
        var options = ScanOptions.From(help.StandardOutput);
        // KillerScan 1.9.6 and later answer network and vendor in JSON, and their help shows it in its examples.
        // Earlier versions print text only, which is read the old way.
        bool jsonNetwork = help.StandardOutput.Contains("killerscan network /json", StringComparison.Ordinal);
        bool jsonVendor = help.StandardOutput.Contains("killerscan vendor 00:11:22:33:44:55 /json", StringComparison.Ordinal);
        // KillerScan 1.8.2 and later list commands by name in their help and still accept the slash forms
        // this adapter sends; earlier versions list the slash forms.
        Add(help, ["/network", "killerscan network "], adapters, Tool(ToolSafety.ReadOnly, "killerscan_local_network", "Use KillerScan to identify the active local IPv4 network, interface, gateway, and DNS server without scanning hosts." + (jsonNetwork ? " Also names the adapter, whether it is wireless and its link speed in bits per second." : ""), EmptySchema()), (input, token) => jsonNetwork ? JsonNetwork(path!, input, token) : Network(path!, input, token));
        Add(help, ["killerscan locations "], adapters, Tool(ToolSafety.ReadOnly, "killerscan_list_locations", "List KillerScan's saved Locations as JSON, with the id and name that location takes, each one's customer, and its last scan targets and adapter. Reads only and sends no network traffic. An older install lists none until KillerScan moves its data into Locations, which opening KillerScan or scanning with location does.", EmptySchema()), (input, token) => JsonCommand(path!, input, [], ["/locations", "/json"], 15, _ => null, token));
        Add(help, ["/scan [targets]", "killerscan scan [targets]"], adapters, Tool(ToolSafety.AdditiveOpenWorld, "killerscan_scan_network", "Scan the active local IPv4 network, an IPv4 host, or a CIDR of at most 1,024 addresses with KillerScan and return the scanned range, its address count and the discovered devices as JSON. Omit target for requests such as \"killerscan my network\"; a local network larger than 1,024 addresses needs a target inside it. Runs quick discovery by default; set full for fingerprinting and port checks. Scanning sends network probes." + options.ScanText, ScanSchema(options)), (input, token) => Scan(path!, options, input, token));
        Add(help, ["/probe <IPv4>", "killerscan probe <IPv4>"], adapters, Tool(ToolSafety.AdditiveOpenWorld, "killerscan_probe_host", "Deep probe one IPv4 host with KillerScan, including ports 1 through 1024, and return its device details as JSON. Probing sends network traffic to the selected host." + options.ProbeText, ProbeSchema(options)), (input, token) => Probe(path!, options, input, token));
        Add(help, ["/vendor <MAC>", "killerscan vendor <MAC>"], adapters, Tool(ToolSafety.ReadOnly, "killerscan_mac_vendor", "Look up the manufacturer of a MAC address in KillerScan's bundled offline OUI database.", VendorSchema()), (input, token) => Vendor(path!, input, jsonVendor, token));
        Add(help, ["killerscan history [run]"], adapters, Tool(ToolSafety.ReadOnly, "killerscan_list_history", "List the scans saved in KillerScan's History as JSON, newest first, from every Location or from one given by name or ID. Lists the newest 50 unless limit says otherwise. Each run has a number, which shifts when a new scan is saved, and a scannedAt, which does not. KillerScan 2.1.0 or later lists saved speed tests too, with the kind speedtest, after all scans. They are newest first as well, and limit counts them separately. An entry with the kind warning says what KillerScan could not read. Reads only and sends no network traffic.", HistoryListSchema()), (input, token) => HistoryList(path!, input, token));
        Add(help, ["killerscan history [run]"], adapters, Tool(ToolSafety.ReadOnly, "killerscan_history_run", "Return one saved KillerScan run's devices as JSON, or the figures of a saved speed test, or with compare, what was added, removed or changed since its baseline, the last complete run like it. run is the scannedAt from killerscan_list_history, or its number as text. Reads only and sends no network traffic.", HistoryRunSchema()), (input, token) => HistoryRun(path!, input, token));
        Add(help, ["/ping <target>", "killerscan ping <target>"], adapters, Tool(ToolSafety.AdditiveOpenWorld, "killerscan_ping", "Send a bounded set of ICMP checks to one IPv4 address or hostname with KillerScan and return latency and packet loss as JSON. Public hosts are contacted directly from this PC.", TargetIntegerSchema("count", 1, 20, 4)), (input, token) => Ping(path!, input, token));
        Add(help, ["/trace <target>", "killerscan trace <target>"], adapters, Tool(ToolSafety.AdditiveOpenWorld, "killerscan_trace_route", "Trace the network path to one IPv4 address or hostname with KillerScan and return up to 64 hops as JSON. Public hosts are contacted directly from this PC.", TargetIntegerSchema("maxHops", 1, 64, 30)), (input, token) => Trace(path!, input, token));
        Add(help, ["/diagnose <target>", "killerscan diagnose <target>"], adapters, Tool(ToolSafety.AdditiveOpenWorld, "killerscan_diagnose_host", "Check DNS, ping, route selection, and selected TCP ports for this PC or one private, link-local or CGNAT IPv4 address or hostname with KillerScan. Public hosts are refused.", DiagnoseSchema()), (input, token) => Diagnose(path!, input, token));
        Add(help, ["/watch <targets>", "killerscan watch <targets>"], adapters, Tool(ToolSafety.AdditiveOpenWorld, "killerscan_watch_hosts", "Sample availability and latency for 1 to 16 IPv4 addresses with KillerScan. Public addresses are contacted directly from this PC. Sends repeated ICMP checks for the requested bounded interval. The deadline includes every target and sample, up to ten minutes; versions advertising /max-seconds return collected samples with stoppedEarly if their deadline expires.", WatchSchema()), (input, token) => Watch(path!, input, help.StandardOutput.Contains("/max-seconds <n>", StringComparison.Ordinal), token));
        // KillerMCP has a speed test of its own. A KillerScan that can keep its result adds the options for that.
        Add(help, ["speedtest --record"], adapters, SpeedTestTool(), (input, token) => TestSpeed(path!, speedTestClient, input, token));
        return adapters;
    }

    private static async Task<AppCallResult> Network(string path, JsonElement input, CancellationToken token)
    {
        if (input.ValueKind != JsonValueKind.Object || input.EnumerateObject().Any()) return Error("This tool takes no arguments");
        var response = await Run(path, ["/network"], 15, 8192, token).ConfigureAwait(false);
        if (response.ExitCode != 0) return ProcessError("KillerScan", response);
        var labels = new Dictionary<string, string> { ["INTERFACE"] = "interface", ["LOCAL IP"] = "localIp", ["SUBNET"] = "subnet", ["GATEWAY"] = "gateway", ["DNS"] = "dns" };
        var result = new JsonObject();
        foreach (var line in response.StandardOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var match = NetworkLine().Match(line);
            if (match.Success) result[labels[match.Groups[1].Value]] = match.Groups[2].Value;
        }
        return result.Count == labels.Count ? Ok(result.ToJsonString()) : Error("KillerScan returned an incomplete network response");
    }

    // The JSON answer keeps every field even when one is empty, such as an adapter Windows gave no label.
    private static async Task<AppCallResult> JsonNetwork(string path, JsonElement input, CancellationToken token)
    {
        if (input.ValueKind != JsonValueKind.Object || input.EnumerateObject().Any()) return Error("This tool takes no arguments");
        var response = await Run(path, ["/network", "/json"], 15, 8192, token).ConfigureAwait(false);
        if (response.ExitCode != 0) return ProcessError("KillerScan", response);
        try
        {
            using var document = JsonDocument.Parse(response.StandardOutput);
            var root = document.RootElement;
            bool Text(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String;
            return !response.OutputExceeded && root.ValueKind == JsonValueKind.Object && new[] { "interface", "localIp", "subnet", "gateway", "dns" }.All(Text)
                ? Ok(root.GetRawText()) : Error("KillerScan returned an incomplete network response");
        }
        catch (JsonException) { return Error("KillerScan returned an incomplete network response"); }
    }

    private static async Task<AppCallResult> HistoryList(string path, JsonElement input, CancellationToken token)
    {
        if (!ObjectWith(input, "location", "limit")) return Error("This tool takes only location and limit");
        if (!OptionalInteger(input, "limit", 1, 500, 50, out var limit)) return Error("Limit must be between 1 and 500");
        var args = new List<string> { "/history" };
        if (HistoryLocation(input, args) is { } refused) return Error(refused);
        args.Add("/json");
        var response = await Run(path, args, 30, 1048576, token).ConfigureAwait(false);
        var answer = JsonAnswer(response, first: limit);
        // KillerScan lists the scans and exits 0 when it can't read the speed tests, and says so only on stderr.
        const string warning = "Warning: ";
        var warnings = response.StandardError.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Where(line => line.StartsWith(warning, StringComparison.Ordinal)).ToArray();
        if (answer.IsError || warnings.Length == 0 || JsonNode.Parse(answer.Text) is not JsonArray list) return answer;
        foreach (var line in warnings) list.Add(new JsonObject { ["kind"] = "warning", ["message"] = line[warning.Length..] });
        return Ok(list.ToJsonString(Readable));
    }

    private static Task<AppCallResult> HistoryRun(string path, JsonElement input, CancellationToken token)
    {
        if (!ObjectWith(input, "run", "location", "compare") || !RequiredString(input, "run", 1024, out var run) || !HistoryKey(run!))
            return Task.FromResult(Error("Run must be a scannedAt from killerscan_list_history, such as 2026-11-21T10:13:54.8350707-08:00, or a run number from 1"));
        if (!OptionalBoolean(input, "compare", out var compare)) return Task.FromResult(Error("Compare must be true or false"));
        var args = new List<string> { "/history", run! };
        if (HistoryLocation(input, args) is { } refused) return Task.FromResult(Error(refused));
        if (compare) args.Add("/compare");
        args.Add("/json");
        return JsonCommand(path, input, ["run", "location", "compare"], args, 30, _ => null, token);
    }

    // A run is a number or a round-trip timestamp, so nothing passed on can read as a KillerScan option.
    private static bool HistoryKey(string run) =>
        run.Length <= 10 && run.All(char.IsAsciiDigit) && int.TryParse(run, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) && number >= 1
        || run.Length <= 40 && DateTimeOffset.TryParseExact(run, "o", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out _);

    private static string? HistoryLocation(JsonElement input, List<string> args)
    {
        if (!input.TryGetProperty("location", out var element)) return null;
        var value = element.ValueKind == JsonValueKind.String ? element.GetString()!.Trim() : string.Empty;
        if (value.Length is 0 or > MaximumOptionLength || value.Any(char.IsControl)) return $"The location must be a name of 1 to {MaximumOptionLength} characters on one line";
        args.AddRange(["/location", value]);
        return null;
    }

    private static async Task<AppCallResult> Scan(string path, ScanOptions options, JsonElement input, CancellationToken token)
    {
        if (!ObjectWith(input, "target", "full", "limit", "timeout", "location", "skip", "adapter")) return Error("Expected scan arguments");
        string? target = null;
        if (input.TryGetProperty("target", out var targetValue))
        {
            if (targetValue.ValueKind != JsonValueKind.String) return Error("Target must be an IPv4 host or CIDR with at most 1024 addresses");
            target = targetValue.GetString();
        }
        if (!OptionalBoolean(input, "full", out var full)) return Error("Full must be true or false");
        if (!OptionalInteger(input, "limit", 1, 100, 100, out var limit)) return Error("Limit must be between 1 and 100");
        if (!OptionalInteger(input, "timeout", MinimumScanSeconds, MaximumScanSeconds, 60, out var timeout)) return Error("Timeout must be between 10 and 300 seconds");
        var selected = new List<string>();
        if (OptionArguments(input, options, selected, out var location) is { } refused) return Error(refused);
        var (scope, problem) = await ResolveScopeAsync(path, target, token, location).ConfigureAwait(false);
        if (scope is null) return Error(problem!);
        // One more device than asked for shows whether the limit cut the list.
        var response = await RunScanAsync(path, [.. ScanArguments(scope, full, limit + 1, timeout), .. selected], timeout, token).ConfigureAwait(false);
        var devices = ScannedDevices(response, limit + 1);
        if (devices.IsError) return devices;
        var rows = JsonNode.Parse(devices.Text)!.AsArray();
        var limitReached = rows.Count > limit;
        if (limitReached) rows.RemoveAt(limit);
        var result = new JsonObject { ["target"] = scope.Target, ["addresses"] = scope.Addresses, ["devices"] = rows, ["limitReached"] = limitReached, ["timedOut"] = RanOutOfTime(response) };
        if (TimeoutNote(response) is { } stopped) result["scanNote"] = stopped;
        if (location is not null)
        {
            // KillerScan exits 0 when a finished scan cannot be saved, and says so only on stderr.
            var notes = response.StandardError.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Where(line => LocationNote().IsMatch(line)).ToArray();
            result["location"] = location;
            // It records only whole scans, so one that ran out of time is not in the Location's history.
            result["saved"] = !RanOutOfTime(response) && !notes.Any(note => note.StartsWith("Warning:", StringComparison.Ordinal));
            result["notes"] = new JsonArray(notes.Select(note => JsonValue.Create(note)).ToArray<JsonNode?>());
        }
        return Ok(result.ToJsonString());
    }

    /// <summary>
    /// What the installed KillerScan's help offers scans and probes. Versions before 1.9.0 offer none of this,
    /// and the check names are read from the help so they cannot fall behind KillerScan.
    /// </summary>
    private sealed record ScanOptions(bool Location, bool Adapter, string[] Checks, bool Listed)
    {
        public static ScanOptions From(string help) => new(help.Contains("/location <name|id>", StringComparison.Ordinal), help.Contains("/adapter <name|ip>", StringComparison.Ordinal),
            SkipChecks().Match(help) is { Success: true } line ? line.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : [],
            help.Contains("killerscan locations ", StringComparison.Ordinal));

        public string ScanText => (Location ? " With location, the scan uses that saved KillerScan Location's device names and types and records the run and its devices there, and the result reports whether that saved plus any baseline or new-device notes. The Location must already exist in KillerScan and is given by its name or ID" + (Listed ? ", which killerscan_list_locations lists" : "") + ". Without location nothing is saved." : "") + SharedText + TargetText;
        public string ProbeText => (Location ? " With location, the probe uses that saved KillerScan Location's device names and types and does not record a run." : "") + SharedText + TargetText;
        private const string TargetText = " Targets must be private, link-local or CGNAT addresses. A public target is accepted only when it lies within the selected saved Location's last targets, verified from KillerScan.";
        private string SharedText => (Checks.Length > 0 ? " skip lists checks to turn off." : "") + (Adapter ? " adapter sends every probe from one connected adapter, given by its system name or address, so the target must be on that adapter's network or routed through it." : "");
    }

    // KillerScan reads the word after /location or /adapter as its value, so a name that looks like a flag stays a name.
    private static string? OptionArguments(JsonElement input, ScanOptions options, List<string> arguments, out string? location)
    {
        location = null;
        foreach (var (name, flag, offered) in new[] { ("location", "/location", options.Location), ("adapter", "/adapter", options.Adapter) })
        {
            if (!input.TryGetProperty(name, out var element)) continue;
            if (!offered) return $"The {name} option needs KillerScan 1.9.0 or later";
            var value = element.ValueKind == JsonValueKind.String ? element.GetString()!.Trim() : string.Empty;
            if (value.Length is 0 or > MaximumOptionLength || value.Any(char.IsControl)) return $"The {name} must be a name of 1 to {MaximumOptionLength} characters on one line";
            arguments.AddRange([flag, value]);
            if (name == "location") location = value;
        }
        if (!input.TryGetProperty("skip", out var skip)) return null;
        if (options.Checks.Length == 0) return "The skip option needs KillerScan 1.9.0 or later";
        var checks = skip.ValueKind == JsonValueKind.Array ? skip.EnumerateArray().Select(check => check.ValueKind == JsonValueKind.String ? check.GetString()! : string.Empty).ToArray() : [string.Empty];
        if (checks.Distinct(StringComparer.Ordinal).Count() != checks.Length || checks.Any(check => !options.Checks.Contains(check, StringComparer.Ordinal))) return "Skip must list different checks from: " + string.Join(", ", options.Checks);
        if (checks.Length > 0) arguments.AddRange(["/skip", string.Join(',', checks)]);
        return null;
    }

    private const int MaximumOptionLength = 256;

    /// <summary>The range a scan will cover and how many addresses that is.</summary>
    public sealed record ScanScope(string Target, long Addresses);

    /// <summary>KillerMCP never asks KillerScan to probe more addresses than this in one scan.</summary>
    public const long MaximumScanAddresses = 1024;

    /// <summary>
    /// Settles what a scan covers before anything is probed. A given target is an IPv4 host or CIDR. With no
    /// target, KillerScan reports the active local network, and that range is passed on explicitly so KillerScan
    /// never picks a larger one itself. Either way a range above <see cref="MaximumScanAddresses"/> is refused.
    /// Direct scans and scan reports both use this.
    /// </summary>
    public static async Task<(ScanScope? Scope, string? Error)> ResolveScopeAsync(string path, string? target, CancellationToken token, string? location = null)
    {
        if (target is not null)
        {
            if (!Scope(target, out var given)) return (null, "Target must be an IPv4 host or CIDR written as four dotted numbers, such as 192.168.1.0/24, covering at most 1024 addresses");
            return await AllowedScope(path, given!, location, token).ConfigureAwait(false) ? (given, null) : (null, ScanTargetRefusal);
        }
        var response = await Run(path, ["/network"], 15, 8192, token).ConfigureAwait(false);
        var subnet = response.ExitCode != 0 ? null : response.StandardOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => NetworkLine().Match(line)).Where(match => match.Success && match.Groups[1].Value == "SUBNET").Select(match => match.Groups[2].Value.Trim()).FirstOrDefault();
        if (subnet is null) return (null, "KillerScan did not report an active local network. Give a target to scan.");
        if (!Scope(subnet, out var local))
            return (null, $"The local network {subnet} is larger than the 1,024 addresses KillerMCP scans at once. Give a target inside it, such as one /24.");
        return await AllowedScope(path, local!, location, token).ConfigureAwait(false) ? (local, null) : (null, ScanTargetRefusal);
    }

    private const string ScanTargetRefusal = "Scanning and probing require private, link-local or CGNAT addresses, or a target contained in the selected saved KillerScan Location's last targets.";

    private static async Task<bool> AllowedScope(string path, ScanScope scope, string? location, CancellationToken token)
    {
        if (!AddressRange(scope.Target, out var start, out var end)) return false;
        bool Private(uint address) => address >> 24 == 10 || address >> 20 == 0xac1 || address >> 16 == 0xc0a8
            || address >> 16 == 0xa9fe || address >> 22 == 0x191;
        if (Private(start) && Private(end)) return true;
        if (string.IsNullOrWhiteSpace(location)) return false;
        var response = await Run(path, ["/locations", "/json"], 15, 1048576, token).ConfigureAwait(false);
        if (response.ExitCode != 0 || response.OutputExceeded) return false;
        try
        {
            using var document = JsonDocument.Parse(response.StandardOutput);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return false;
            var rows = document.RootElement.EnumerateArray().Where(row => row.ValueKind == JsonValueKind.Object).ToArray();
            bool Matches(JsonElement row, string field) => row.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String && value.GetString()!.Equals(location.Trim(), StringComparison.OrdinalIgnoreCase);
            var selected = rows.Where(row => Matches(row, "id")).ToArray();
            if (selected.Length == 0) selected = rows.Where(row => Matches(row, "name")).ToArray();
            if (selected.Length != 1 || !selected[0].TryGetProperty("lastTargets", out var targets) || targets.ValueKind != JsonValueKind.String) return false;
            var intervals = new List<(uint Start, uint End)>();
            foreach (var value in targets.GetString()!.Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (!AddressRange(value, out var first, out var last)) return false;
                intervals.Add((first, last));
            }
            ulong cursor = start;
            foreach (var interval in intervals.OrderBy(value => value.Start))
            {
                if (interval.End < cursor) continue;
                if (interval.Start > cursor) return false;
                cursor = (ulong)interval.End + 1;
                if (cursor > end) return true;
            }
        }
        catch (JsonException) { }
        return false;
    }

    private static bool AddressRange(string text, out uint first, out uint last)
    {
        first = last = 0;
        uint Number(string value) { var b = IPAddress.Parse(value).GetAddressBytes(); return (uint)b[0] << 24 | (uint)b[1] << 16 | (uint)b[2] << 8 | b[3]; }
        var range = text.Split('-');
        if (range.Length == 2 && IsIpv4(range[0]) && byte.TryParse(range[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var finalOctet))
            range[1] = range[0][..(range[0].LastIndexOf('.') + 1)] + finalOctet;
        if (range.Length == 2 && IsIpv4(range[0]) && IsIpv4(range[1])) { first = Number(range[0]); last = Number(range[1]); return first <= last; }
        var parts = text.Split('/');
        if (parts.Length > 2 || !IsIpv4(parts[0])) return false;
        first = last = Number(parts[0]);
        if (parts.Length == 1) return true;
        if (!int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var prefix) || prefix > 32) return false;
        var mask = prefix == 0 ? 0u : uint.MaxValue << (32 - prefix);
        first &= mask; last = first | ~mask;
        return true;
    }

    public const int MinimumScanSeconds = 10, MaximumScanSeconds = 300;

    // KillerScan ends a scan itself when its time is up. The process gets this much longer, so what
    // KillerScan hands over at the end still arrives.
    private const int ScanGraceSeconds = 30;

    /// <summary>How long a scan report may take when the call does not say. An empty /22 needs about 80 seconds.</summary>
    public static int ReportSeconds(ScanScope scope) => scope.Addresses switch { <= 256 => 60, <= 512 => 120, _ => 180 };

    /// <summary>Runs a scan that KillerScan was told to end after the given seconds.</summary>
    internal static Task<ProcessResult> RunScanAsync(string path, IEnumerable<string> arguments, int seconds, CancellationToken token) => Run(path, arguments, seconds + ScanGraceSeconds, 1048576, token);

    /// <summary>KillerScan says on its error output that the time was up, whatever else it still answers.</summary>
    internal static bool RanOutOfTime(ProcessResult response) => TimeoutNote(response) is not null;

    /// <summary>
    /// What KillerScan says about a scan that ran out of time, or null for a finished one. Since 2.0.2 it names the
    /// devices it had no time to check, whose missing ports and names would otherwise read as a result.
    /// </summary>
    internal static string? TimeoutNote(ProcessResult response) => response.StandardError.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
        .FirstOrDefault(line => line.Contains("Operation timed out after", StringComparison.Ordinal)) is { } line ? Limit(line.Trim()) : null;

    /// <summary>
    /// The devices of a scan. A scan that ran out of time but still lists what it found is used, and
    /// <see cref="RanOutOfTime"/> tells the caller to say that devices may be missing.
    /// </summary>
    internal static AppCallResult ScannedDevices(ProcessResult response, int maximum)
    {
        if (!RanOutOfTime(response)) return DeviceArray(response, maximum, "scan");
        var devices = DeviceArray(response with { ExitCode = 0 }, maximum, "scan");
        return devices.IsError ? OutOfTime(response) : devices;
    }

    internal static AppCallResult OutOfTime(ProcessResult response) => Error(FailureText("KillerScan", response) + " Give a longer timeout, up to 300 seconds, or a smaller range.");

    public static List<string> ScanArguments(ScanScope scope, bool full, int limit, int timeout = 60)
    {
        var args = new List<string> { "/scan", scope.Target, "/json", "/timeout", timeout.ToString(System.Globalization.CultureInfo.InvariantCulture), "/limit", limit.ToString() };
        if (!full) args.Add("/quick");
        return args;
    }

    private static bool Scope(string value, out ScanScope? scope)
    {
        scope = null;
        var parts = value.Split('/');
        if (value.Length > 43 || parts.Length > 2 || !IsIpv4(parts[0])) return false;
        if (parts.Length == 1) { scope = new ScanScope(parts[0], 1); return true; }
        if (!int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var prefix) || prefix > 32) return false;
        // KillerScan probes every address of a /31 or /32 but skips the network and broadcast addresses of anything larger.
        var addresses = prefix >= 31 ? 1L << (32 - prefix) : (1L << (32 - prefix)) - 2;
        if (addresses > MaximumScanAddresses) return false;
        var bytes = IPAddress.Parse(parts[0]).GetAddressBytes();
        var number = (uint)(bytes[0] << 24 | bytes[1] << 16 | bytes[2] << 8 | bytes[3]) & (prefix == 0 ? 0u : uint.MaxValue << (32 - prefix));
        scope = new ScanScope($"{number >> 24}.{(number >> 16) & 255}.{(number >> 8) & 255}.{number & 255}/{prefix}", addresses);
        return true;
    }

    private static async Task<AppCallResult> Probe(string path, ScanOptions options, JsonElement input, CancellationToken token)
    {
        if (!ObjectWith(input, "target", "timeout", "location", "skip", "adapter") || !RequiredString(input, "target", 1024, out var target) || !IsIpv4(target!)) return Error("Target must be one IPv4 address");
        if (!OptionalInteger(input, "timeout", 5, 300, 60, out var timeout)) return Error("Timeout must be between 5 and 300 seconds");
        var arguments = new List<string> { "/probe", target!, "/json", "/timeout", timeout.ToString(), "/limit", "1" };
        if (OptionArguments(input, options, arguments, out var location) is { } refused) return Error(refused);
        if (!await AllowedScope(path, new ScanScope(target!, 1), location, token).ConfigureAwait(false)) return Error(ScanTargetRefusal);
        return await JsonArray(path, arguments, timeout + 10, 1, "probe", token).ConfigureAwait(false);
    }

    private static async Task<AppCallResult> Vendor(string path, JsonElement input, bool json, CancellationToken token)
    {
        if (!ObjectWith(input, "mac") || !RequiredString(input, "mac", 1024, out var mac) || !MacAddress().IsMatch(mac!)) return Error("MAC address must be six hexadecimal pairs, such as 00:11:22:33:44:55, 00-11-22-33-44-55, 001122334455 or 0011.2233.4455");
        ProcessResult response;
        try { response = await Run(path, json ? ["/vendor", mac!, "/json"] : ["/vendor", mac!], 15, 8192, token).ConfigureAwait(false); }
        catch (Exception exception) when (exception is TimeoutException or InvalidOperationException) { return Error("KillerScan could not look up the vendor: " + exception.Message); }
        if (json)
        {
            // Exit 3 is an unknown maker. KillerScan 2.1.0 says when that is because the address is made up.
            if (response.OutputExceeded || response.ExitCode is not (0 or 3)) return ProcessError("KillerScan", response);
            try
            {
                using var document = JsonDocument.Parse(response.StandardOutput);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("known", out var known) || known.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
                    || !root.TryGetProperty("vendor", out var name) || name.ValueKind != JsonValueKind.String || known.GetBoolean() != (response.ExitCode == 0))
                    return Error("KillerScan returned an invalid vendor response");
                return Ok(JsonSerializer.Serialize(new { mac, vendor = string.IsNullOrWhiteSpace(name.GetString()) ? "Unknown" : name.GetString(), known = known.GetBoolean() }));
            }
            catch (JsonException) { return Error("KillerScan returned an invalid vendor response"); }
        }
        var value = response.StandardOutput.Trim();
        if (response.OutputExceeded || response.ExitCode != 0 && !(response.ExitCode == 3 && value.Equals("Unknown", StringComparison.OrdinalIgnoreCase))) return ProcessError("KillerScan", response);
        return Ok(JsonSerializer.Serialize(new { mac, vendor = value.Length == 0 ? "Unknown" : value }));
    }

    private static Task<AppCallResult> Ping(string path, JsonElement input, CancellationToken token) => TargetCommand(path, input, "count", 1, 20, 4, "/ping", "/count", 120, "Count must be between 1 and 20", token);
    private static Task<AppCallResult> Trace(string path, JsonElement input, CancellationToken token) => TargetCommand(path, input, "maxHops", 1, 64, 30, "/trace", "/max-hops", 180, "Max hops must be between 1 and 64", token);

    private static Task<AppCallResult> TargetCommand(string path, JsonElement input, string property, int minimum, int maximum, int defaultValue, string command, string flag, int timeout, string rangeError, CancellationToken token)
    {
        if (!ObjectWith(input, "target", property) || !RequiredString(input, "target", 1024, out var target) || !ValidTarget(target!)) return Task.FromResult(Error("Target must be one IPv4 address or hostname"));
        if (!OptionalInteger(input, property, minimum, maximum, defaultValue, out var value)) return Task.FromResult(Error(rangeError));
        return JsonCommand(path, input, ["target", property], [command, target!, flag, value.ToString(), "/json"], timeout, _ => null, token, CompletedNetworkResults);
    }

    private const string DiagnoseTargetRefusal = "Diagnose checks TCP ports, so it only accepts this PC and private, link-local or CGNAT addresses, or a hostname that resolves only to them. Use ping or trace route for public hosts.";

    private static async Task<AppCallResult> Diagnose(string path, JsonElement input, CancellationToken token)
    {
        if (!ObjectWith(input, "target", "ports") || !RequiredString(input, "target", 1024, out var target) || !ValidTarget(target!)) return Error("Target must be one IPv4 address or hostname");
        var args = new List<string> { "/diagnose", target! };
        if (input.TryGetProperty("ports", out var ports))
        {
            if (ports.ValueKind != JsonValueKind.Array || ports.GetArrayLength() > 32 || ports.EnumerateArray().Any(port => port.ValueKind != JsonValueKind.Number || !port.TryGetInt32(out var number) || number is < 1 or > 65535)) return Error("Ports must contain up to 32 port numbers from 1 to 65535");
            if (ports.GetArrayLength() > 0) args.AddRange(["/ports", string.Join(',', ports.EnumerateArray().Select(port => port.GetInt32()))]);
        }
        // KillerScan resolves the name again itself, so a name whose answer changes between the two lookups
        // could still reach another address; the check stops every ordinary public target.
        if (!await AgentPaths.ResolvesOnlyLocalAsync(target!, token).ConfigureAwait(false)) return Error(DiagnoseTargetRefusal);
        args.Add("/json");
        return await JsonCommand(path, input, ["target", "ports"], args, 120, _ => null, token, CompletedNetworkResults).ConfigureAwait(false);
    }

    private static Task<AppCallResult> Watch(string path, JsonElement input, bool timeLimit, CancellationToken token)
    {
        if (!ObjectWith(input, "targets", "count", "interval") || !input.TryGetProperty("targets", out var targets) || targets.ValueKind != JsonValueKind.Array || targets.GetArrayLength() is < 1 or > 16 || targets.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String || !IsIpv4(item.GetString()!))) return Task.FromResult(Error("Targets must contain 1 to 16 IPv4 addresses"));
        // The same limits KillerScan's own watch has had since 1.8.0.
        if (!OptionalInteger(input, "count", 1, 60, 4, out var count)) return Task.FromResult(Error("Count must be between 1 and 60"));
        if (!OptionalInteger(input, "interval", 1, 60, 1, out var interval)) return Task.FromResult(Error("Interval must be between 1 and 60 seconds"));
        var args = new List<string> { "/watch" };
        args.AddRange(targets.EnumerateArray().Select(item => item.GetString()!));
        args.AddRange(["/count", count.ToString(), "/interval", interval.ToString(), "/json"]);
        // KillerScan pings each target sequentially with a 1.2-second timeout, then waits
        // between sample rounds. The host grace includes startup and the final JSON flush.
        var workSeconds = (int)Math.Ceiling(targets.GetArrayLength() * count * 1.2 + (count - 1) * interval);
        if (workSeconds + 15 > 600) return Task.FromResult(Error("This watch would exceed the ten-minute limit; reduce targets, count or interval."));
        if (timeLimit) args.AddRange(["/max-seconds", (workSeconds + 5).ToString()]);
        return JsonCommand(path, input, ["targets", "count", "interval"], args, workSeconds + 15, _ => null, token, CompletedNetworkResults);
    }

    private static async Task<AppCallResult> JsonArray(string path, IEnumerable<string> args, int timeout, int maximum, string label, CancellationToken token)
    {
        return DeviceArray(await Run(path, args, timeout, 1048576, token).ConfigureAwait(false), maximum, label);
    }

    private static AppCallResult DeviceArray(ProcessResult response, int maximum, string label)
    {
        if (response.ExitCode != 0) return ProcessError("KillerScan", response);
        try
        {
            using var document = JsonDocument.Parse(response.StandardOutput);
            return !response.OutputExceeded && document.RootElement.ValueKind == JsonValueKind.Array && document.RootElement.GetArrayLength() <= maximum
                ? Ok(OneSpelling(document.RootElement))
                : Error($"KillerScan returned an invalid {label} response");
        }
        catch (JsonException) { return Error($"KillerScan returned an invalid {label} response"); }
    }

    private static async Task<AppCallResult> JsonCommand(string path, JsonElement input, string[] allowed, IEnumerable<string> args, int timeout, Func<JsonElement, string?> validate, CancellationToken token, IReadOnlySet<int>? successCodes = null)
    {
        if (!ObjectWith(input, allowed)) return Error("Invalid arguments");
        var problem = validate(input);
        if (problem is not null) return Error(problem);
        return JsonAnswer(await Run(path, args, timeout, 1048576, token).ConfigureAwait(false), successCodes);
    }

    private static AppCallResult JsonAnswer(ProcessResult response, IReadOnlySet<int>? successCodes = null, int first = int.MaxValue)
    {
        if (!(successCodes?.Contains(response.ExitCode) ?? response.ExitCode == 0)) return ProcessError("KillerScan", response);
        try
        {
            using var document = JsonDocument.Parse(response.StandardOutput);
            return response.OutputExceeded ? Error("KillerScan returned invalid JSON") : Ok(OneSpelling(document.RootElement, first));
        }
        catch (JsonException) { return Error("KillerScan returned invalid JSON"); }
    }

    private static readonly JsonSerializerOptions Readable = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// KillerScan writes ipAddress as IpAddress inside devices, replies, hops and samples, and has to keep doing that for
    /// the scripts that read it. Here every name starts with a small letter. A list can be cut to the first entries of each
    /// kind, because History has all scans before the speed tests.
    /// </summary>
    private static string OneSpelling(JsonElement answer, int first = int.MaxValue)
    {
        static JsonNode? Renamed(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.Object => new JsonObject(value.EnumerateObject().Select(item => KeyValuePair.Create(JsonNamingPolicy.CamelCase.ConvertName(item.Name), Renamed(item.Value)))),
            JsonValueKind.Array => new JsonArray([.. value.EnumerateArray().Select(Renamed)]),
            JsonValueKind.Null => null,
            _ => JsonValue.Create(value.Clone()),
        };
        var listed = new Dictionary<string, int>(StringComparer.Ordinal);
        bool Wanted(JsonElement entry)
        {
            var kind = entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("kind", out var named) && named.ValueKind == JsonValueKind.String ? named.GetString()! : string.Empty;
            return (listed[kind] = listed.GetValueOrDefault(kind) + 1) <= first;
        }
        var node = answer.ValueKind == JsonValueKind.Array ? new JsonArray([.. answer.EnumerateArray().Where(Wanted).Select(Renamed)]) : Renamed(answer);
        return node?.ToJsonString(Readable) ?? "null";
    }

    private static Task<ProcessResult> Run(string path, IEnumerable<string> args, int seconds, int maximum, CancellationToken token) => ProcessRunner.RunAsync(path, args, TimeSpan.FromSeconds(seconds), maximum, token);
    private static void Add(ProcessResult help, string[] markers, List<AppAdapter> adapters, RuntimeTool tool, Func<JsonElement, CancellationToken, Task<AppCallResult>> call) { if (markers.Any(marker => help.StandardOutput.Contains(marker, StringComparison.Ordinal))) adapters.Add(new AppAdapter(tool, call)); }
    private static RuntimeTool Tool(ToolSafety safety, string name, string description, JsonObject schema) => new(safety, name, description, schema);
    [System.Text.RegularExpressions.GeneratedRegex(@"^(?:[0-9A-Fa-f]{2}([:-]?)(?:[0-9A-Fa-f]{2}\1){4}[0-9A-Fa-f]{2}|[0-9A-Fa-f]{4}\.[0-9A-Fa-f]{4}\.[0-9A-Fa-f]{4})\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex MacAddress();
    // Four dotted decimal numbers only. IPAddress.TryParse also reads shorthand such as 192.168.1 as 192.168.0.1,
    // which would quietly target an address nobody typed; KillerScan refuses it for the same reason.
    private static bool IsIpv4(string value) => DottedQuad().IsMatch(value) && IPAddress.TryParse(value, out var address) && address.AddressFamily == AddressFamily.InterNetwork;
    private static bool ValidTarget(string value) => value.Length is > 0 and <= 253 && (IsIpv4(value) || Hostname().IsMatch(value));

    private static JsonObject ScanSchema(ScanOptions options) => Schema(WithOptions(new JsonObject { ["target"] = new JsonObject { ["type"] = "string" }, ["full"] = new JsonObject { ["type"] = "boolean", ["default"] = false }, ["limit"] = Integer(1, 100, 100), ["timeout"] = Integer(MinimumScanSeconds, MaximumScanSeconds, 60) }, options));
    private static JsonObject HistoryListSchema() => Schema(new JsonObject { ["location"] = OptionName(), ["limit"] = Integer(1, 500, 50) });
    private static JsonObject HistoryRunSchema() => Schema(new JsonObject { ["run"] = new JsonObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 40 }, ["location"] = OptionName(), ["compare"] = new JsonObject { ["type"] = "boolean", ["default"] = false } }, "run");
    private static JsonObject ProbeSchema(ScanOptions options) => Schema(WithOptions(new JsonObject { ["target"] = new JsonObject { ["type"] = "string" }, ["timeout"] = Integer(5, 300, 60) }, options), "target");
    private static JsonObject WithOptions(JsonObject properties, ScanOptions options)
    {
        if (options.Location) properties["location"] = OptionName();
        if (options.Checks.Length > 0) properties["skip"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(options.Checks.Select(check => JsonValue.Create(check)).ToArray<JsonNode?>()) }, ["uniqueItems"] = true, ["maxItems"] = options.Checks.Length };
        if (options.Adapter) properties["adapter"] = OptionName();
        return properties;
    }
    private static JsonObject OptionName() => new() { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = MaximumOptionLength };
    private static JsonObject VendorSchema() => Schema(new JsonObject { ["mac"] = new JsonObject { ["type"] = "string" } }, "mac");
    private static JsonObject TargetIntegerSchema(string property, int min, int max, int defaultValue) => Schema(new JsonObject { ["target"] = new JsonObject { ["type"] = "string" }, [property] = Integer(min, max, defaultValue) }, "target");
    private static JsonObject DiagnoseSchema() => Schema(new JsonObject { ["target"] = new JsonObject { ["type"] = "string" }, ["ports"] = new JsonObject { ["type"] = "array", ["items"] = Integer(1, 65535), ["maxItems"] = 32 } }, "target");
    private static JsonObject WatchSchema() => Schema(new JsonObject { ["targets"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["minItems"] = 1, ["maxItems"] = 16 }, ["count"] = Integer(1, 60, 4), ["interval"] = Integer(1, 60, 1) }, "targets");

    [GeneratedRegex("^(INTERFACE|LOCAL IP|SUBNET|GATEWAY|DNS)\\s{2,}(.+)$", RegexOptions.CultureInvariant)] private static partial Regex NetworkLine();
    [GeneratedRegex("^\\s*/skip <check,\\.\\.\\.>[^:\\r\\n]*:[ \\t]*([a-z0-9, -]+?)[ \\t]*\\r?$", RegexOptions.CultureInvariant | RegexOptions.Multiline)] private static partial Regex SkipChecks();
    [GeneratedRegex("^(?:Warning:|Baseline set:|Alert:) ", RegexOptions.CultureInvariant)] private static partial Regex LocationNote();
    [GeneratedRegex("^(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9]?[0-9])(?:\\.(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9]?[0-9])){3}\\z", RegexOptions.CultureInvariant)] private static partial Regex DottedQuad();
    [GeneratedRegex("^(?=.{1,253}\\z)(?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\\.)*[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\\z", RegexOptions.CultureInvariant)] private static partial Regex Hostname();
}
