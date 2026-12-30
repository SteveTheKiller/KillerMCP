using System.Text.Json;
using System.Text.Json.Nodes;
using KillerMCP;
using KillerMCP.Features.Tools;
using KillerMCP.Models;
using KillerMCP.Services.Mcp;

// Progressive tool discovery checks (vertical slices: catalog grouping, dynamic loading, fallback runners).
internal static class ProgressiveDiscoveryChecks
{
    public static async Task RunAsync()
    {
        WrongInputChecks.RunBlockedLog();
        ToolSafetyChecks.Run();
        ToolArgumentChecks.Run();
        WrongInputChecks.Run();
        CatalogAndGroupingChecks();
        SearchRankingChecks();
        await DynamicDiscoveryChecksAsync();
        await RunnerChecksAsync();
        Console.WriteLine("PASS: progressive tool discovery checks.");
    }

    private static readonly string[] CoreTools =
    [
        "killermcp_list_groups", "killermcp_find_tools", "killermcp_describe_tool", "killermcp_load_tools",
        "killermcp_run_readonly", "killermcp_run_tool", "killermcp_update_status", "killermcp_list_ai_apps", "killermcp_connect_ai_app",
    ];

    // Drives the real KillerMCP.exe over stdio, isolated from installed apps and the network.
    private static async Task DynamicDiscoveryChecksAsync()
    {
        var failures = new List<string>();

        // A network check is refused for the traffic it sends, not for files it never touches.
        object[] probes = [new { name = "killerscan_ping", annotations = ToolSafety.AdditiveOpenWorld.Annotations }];
        var probe = ToolSession.RunnerTarget("killermcp_run_readonly", JsonSerializer.SerializeToElement(new { name = "killerscan_ping" }), probes, out _);
        if (probe is null || !probe.Contains("sends traffic over the network", StringComparison.Ordinal) || probe.Contains("files", StringComparison.Ordinal))
            failures.Add("A refused network check must say that it sends traffic: " + probe);

        // A tool no group claims, such as a test fixture adapter, is left out of discovery instead of failing it.
        var fixtureCatalog = new object[] { new { name = "review_slow", description = "Fixture" }, new { name = "parse_url", description = "Parse a URL" } };
        try
        {
            var listing = new ToolSession(false).Call("killermcp_list_groups", JsonDocument.Parse("{}").RootElement, fixtureCatalog, out _);
            if (!JsonSerializer.Serialize(listing).Contains("\"web\"", StringComparison.Ordinal)) failures.Add("Groups beside an unmapped tool must still list.");
        }
        catch (Exception exception) { failures.Add("An unmapped tool broke killermcp_list_groups: " + exception.Message); }

        await using (var host = HostProcess.Start())
        {
            var init =await host.RequestAsync("initialize", new { protocolVersion = "2025-11-25", capabilities = new { }, clientInfo = new { name = "checks", version = "1" } });
            if (!init.GetProperty("result").GetProperty("capabilities").GetProperty("tools").GetProperty("listChanged").GetBoolean())
                failures.Add("Progressive mode must advertise tools.listChanged = true.");
            var instructions = init.GetProperty("result").GetProperty("instructions").GetString()!;
            foreach (var expected in new[] { "killermcp_list_groups", "killermcp_load_tools", "photography", "network" })
                if (!instructions.Contains(expected, StringComparison.Ordinal)) failures.Add("Progressive instructions must name " + expected);
            host.Notify("notifications/initialized", new { });
            var names = ToolNames(await host.RequestAsync("tools/list", new { }));
            if (!names.Order(StringComparer.Ordinal).SequenceEqual(CoreTools.Order(StringComparer.Ordinal), StringComparer.Ordinal))
                failures.Add("Default tools/list must be the core tools, got: " + string.Join(", ", names));

            // An agent whose client never shows a loaded tool can still see what the tool takes.
            var described = await host.RequestAsync("tools/call", new { name = "killermcp_describe_tool", arguments = new { name = "calculate_reciprocity" } });
            var description = JsonDocument.Parse(described.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!).RootElement;
            if (description.GetProperty("name").GetString() != "calculate_reciprocity"
                || !description.GetProperty("inputSchema").GetProperty("properties").GetProperty("meteredSeconds").TryGetProperty("description", out _)
                || !description.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean()
                || description.GetProperty("runWith").GetString() != "killermcp_run_readonly")
                failures.Add("killermcp_describe_tool must give the whole definition: " + description.GetRawText());
            var writes = await host.RequestAsync("tools/call", new { name = "killermcp_describe_tool", arguments = new { name = "write_text_file_local" } });
            if (!writes.GetRawText().Contains("killermcp_run_tool", StringComparison.Ordinal)) failures.Add("A tool that writes must name killermcp_run_tool.");
            var undescribed = await host.RequestAsync("tools/call", new { name = "killermcp_describe_tool", arguments = new { name = "no_such_tool" } });
            if (!undescribed.GetProperty("result").TryGetProperty("isError", out var undescribedError) || !undescribedError.GetBoolean()) failures.Add("Describing an unknown tool must be an error result.");

            var load = await host.RequestAsync("tools/call", new { name = "killermcp_load_tools", arguments = new { groups = new[] { "photography" } } });
            if (load.GetProperty("result").TryGetProperty("isError", out var loadError) && loadError.GetBoolean())
                failures.Add("Loading photography failed: " + load.GetRawText());
            var afterLoad = ToolNames(await host.RequestAsync("tools/list", new { }));
            foreach (var expected in new[] { "calculate_depth_of_field", "calculate_reciprocity", "list_film_stocks" })
                if (!afterLoad.Contains(expected, StringComparer.Ordinal)) failures.Add("Loaded photography list is missing " + expected);
            if (afterLoad.Contains("encode_base64", StringComparer.Ordinal)) failures.Add("Loading photography also listed conversion tools.");
            if (host.Notifications.Count(note => note.GetProperty("method").GetString() == "notifications/tools/list_changed") != 1)
                failures.Add("Loading a group must send exactly one notifications/tools/list_changed.");

            // Loading what is already loaded changes nothing, so no second notice.
            await host.RequestAsync("tools/call", new { name = "killermcp_load_tools", arguments = new { groups = new[] { "photography" } } });
            await host.RequestAsync("ping", new { });
            if (host.Notifications.Count != 1) failures.Add("Reloading the same group must not notify again.");

            await host.RequestAsync("tools/call", new { name = "killermcp_load_tools", arguments = new { groups = new[] { "photography" }, unload = true } });
            var afterUnload = ToolNames(await host.RequestAsync("tools/list", new { }));
            if (afterUnload.Contains("calculate_depth_of_field", StringComparer.Ordinal)) failures.Add("Unloading photography left its tools listed.");
            if (host.Notifications.Count != 2) failures.Add("Unloading must notify once.");

            var bad = await host.RequestAsync("tools/call", new { name = "killermcp_load_tools", arguments = new { groups = new[] { "no_such_group" } } });
            if (!bad.GetProperty("result").GetProperty("isError").GetBoolean()) failures.Add("An unknown group must be an error result.");

            // A direct call on a tool that was never loaded still runs.
            var direct = await host.RequestAsync("tools/call", new { name = "encode_base64", arguments = new { text = "ready" } });
            if (!direct.GetRawText().Contains("cmVhZHk=", StringComparison.Ordinal)) failures.Add("A direct call on an unloaded tool must still run.");
        }
        await using (var host = HostProcess.Start())
        {
            // Before notifications/initialized, and on 2026-07-28 standalone requests, nothing is sent unasked.
            await host.RequestAsync("initialize", new { protocolVersion = "2025-11-25", capabilities = new { }, clientInfo = new { name = "checks", version = "1" } });
            await host.RequestAsync("tools/call", new { name = "killermcp_load_tools", arguments = new { groups = new[] { "text" } } });
            await host.RequestAsync("ping", new { });
            if (host.Notifications.Count != 0) failures.Add("A load before notifications/initialized must not notify.");
            host.Notify("notifications/initialized", new { });
            var meta = new Dictionary<string, object>
            {
                ["io.modelcontextprotocol/protocolVersion"] = "2026-07-28",
                ["io.modelcontextprotocol/clientCapabilities"] = new { },
            };
            var standalone = await host.RequestAsync("tools/call", new Dictionary<string, object> { ["name"] = "killermcp_load_tools", ["arguments"] = new { groups = new[] { "crypto" } }, ["_meta"] = meta });
            await host.RequestAsync("ping", new { });
            if (host.Notifications.Count != 0) failures.Add("A standalone 2026-07-28 load must not notify.");
            if (standalone.GetProperty("result").GetProperty("resultType").GetString() != "complete") failures.Add("A standalone load must get a complete result.");
            var standaloneList = await host.RequestAsync("tools/list", new Dictionary<string, object> { ["_meta"] = meta });
            if (standaloneList.GetProperty("result").GetProperty("ttlMs").GetInt32() != 0) failures.Add("A progressive tools/list must have ttlMs 0.");
            if (!ToolNames(standaloneList).Contains("hash_text_private", StringComparer.Ordinal)) failures.Add("A standalone list must show tools loaded in this process.");
            if (!standalone.GetRawText().Contains("killermcp_run_tool", StringComparison.Ordinal)) failures.Add("The load answer must say how to run a tool the client does not show.");

            // A 2026-07-28 client asks for notices with subscriptions/listen, and each one names that request.
            var discovered = await host.RequestAsync("server/discover", new Dictionary<string, object> { ["_meta"] = meta });
            if (!discovered.GetProperty("result").GetProperty("capabilities").GetProperty("tools").GetProperty("listChanged").GetBoolean())
                failures.Add("Discovery must promise list notices in progressive mode.");
            host.Send("listen-1", "subscriptions/listen", new Dictionary<string, object> { ["_meta"] = meta, ["notifications"] = new { toolsListChanged = true, promptsListChanged = true } });
            host.Send("listen-2", "subscriptions/listen", new Dictionary<string, object> { ["_meta"] = meta, ["notifications"] = new { promptsListChanged = true } });
            await host.RequestAsync("tools/call", new Dictionary<string, object> { ["name"] = "killermcp_load_tools", ["arguments"] = new { groups = new[] { "photography" } }, ["_meta"] = meta });
            var heard = host.Notifications.Select(note => note.GetProperty("method").GetString() + " " + note.GetProperty("params").GetRawText()).ToArray();
            if (!heard.SequenceEqual(
            [
                """notifications/subscriptions/acknowledged {"_meta":{"io.modelcontextprotocol/subscriptionId":"listen-1"},"notifications":{"toolsListChanged":true}}""",
                """notifications/subscriptions/acknowledged {"_meta":{"io.modelcontextprotocol/subscriptionId":"listen-2"},"notifications":{}}""",
                """notifications/tools/list_changed {"_meta":{"io.modelcontextprotocol/subscriptionId":"listen-1"}}""",
            ])) failures.Add("A listening client must be acknowledged and then told of the load, got: " + string.Join(" | ", heard));
            host.Notifications.Clear();
            host.Notify("notifications/cancelled", new { requestId = "listen-1" });
            await host.RequestAsync("tools/call", new Dictionary<string, object> { ["name"] = "killermcp_load_tools", ["arguments"] = new { groups = new[] { "photography" }, unload = true }, ["_meta"] = meta });
            if (host.Notifications.Count != 0) failures.Add("A client that stopped listening must not be told anything.");
            var malformed = await host.RequestAsync("subscriptions/listen", new Dictionary<string, object> { ["_meta"] = meta });
            if (!malformed.TryGetProperty("error", out var malformedError) || malformedError.GetProperty("code").GetInt32() != -32602) failures.Add("Listening without a filter must be refused.");

            var groups = await host.RequestAsync("tools/call", new { name = "killermcp_list_groups", arguments = new { } });
            var groupText = groups.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;
            foreach (var id in new[] { "\"windows\"", "\"photography\"", "\"images_and_videos\"" })
                if (!groupText.Contains(id, StringComparison.Ordinal)) failures.Add("killermcp_list_groups is missing " + id);
            if (groupText.Contains("\"killerpdf\"", StringComparison.Ordinal)) failures.Add("killermcp_list_groups listed an app that is not installed.");

            var found = await host.RequestAsync("tools/call", new { name = "killermcp_find_tools", arguments = new { query = "subnet" } });
            if (!found.GetRawText().Contains("calculate_ipv4_subnet", StringComparison.Ordinal)) failures.Add("killermcp_find_tools did not find calculate_ipv4_subnet for subnet.");
            var tabbed = await host.RequestAsync("tools/call", new { name = "killermcp_find_tools", arguments = new { query = "ipv4\tsubnet" } });
            if (!tabbed.GetRawText().Contains("calculate_ipv4_subnet", StringComparison.Ordinal)) failures.Add("killermcp_find_tools must split on any whitespace.");
            var blank = await host.RequestAsync("tools/call", new { name = "killermcp_find_tools", arguments = new { query = "   " } });
            if (!blank.GetProperty("result").TryGetProperty("isError", out var blankError) || !blankError.GetBoolean()) failures.Add("A blank search must be an error result.");
            var core = await host.RequestAsync("tools/call", new { name = "killermcp_load_tools", arguments = new { tools = new[] { "killermcp_update_status" } } });
            if (core.GetProperty("result").TryGetProperty("isError", out var coreError) && coreError.GetBoolean()) failures.Add("Loading a core tool must succeed as already listed: " + core.GetRawText());
            var unloadUnknown = await host.RequestAsync("tools/call", new { name = "killermcp_load_tools", arguments = new { tools = new[] { "no_such_tool" }, unload = true } });
            if (unloadUnknown.GetProperty("result").TryGetProperty("isError", out var unloadError) && unloadError.GetBoolean()) failures.Add("Unloading a name that is not loaded must be a no-op.");
            var scoped = await host.RequestAsync("tools/call", new { name = "killermcp_find_tools", arguments = new { query = "subnet", group = "photography" } });
            if (scoped.GetRawText().Contains("calculate_ipv4_subnet", StringComparison.Ordinal)) failures.Add("killermcp_find_tools ignored its group.");

            var all = await host.RequestAsync("tools/call", new { name = "killermcp_load_tools", arguments = new { groups = new[] { "windows", "network", "conversion", "web", "text", "crypto", "development", "photography", "images_and_videos" } } });
            if (!all.GetRawText().Contains("warning", StringComparison.Ordinal)) failures.Add("Loading past 90 listed tools must warn.");
            if (all.GetProperty("result").TryGetProperty("isError", out var allError) && allError.GetBoolean()) failures.Add("Loading past 90 must warn, not refuse.");
            var replaced = await host.RequestAsync("tools/call", new { name = "killermcp_load_tools", arguments = new { tools = new[] { "parse_url" }, replace = true } });
            if (replaced.GetRawText().Contains("warning", StringComparison.Ordinal)) failures.Add("replace: true must leave only the named tools.");
            var afterReplace = ToolNames(await host.RequestAsync("tools/list", new { }));
            if (afterReplace.Length != CoreTools.Length + 1 || !afterReplace.Contains("parse_url", StringComparer.Ordinal)) failures.Add("After replace the list must be the core tools and parse_url, got " + afterReplace.Length);
        }

        foreach (var (label, environment, arguments) in new (string, Dictionary<string, string>?, string[])[]
        {
            ("KILLERMCP_ALL_TOOLS=1", new() { ["KILLERMCP_ALL_TOOLS"] = "1" }, []),
            ("--all-tools", null, ["--all-tools"]),
        })
        {
            await using var host = HostProcess.Start(environment, arguments);
            var init = await host.RequestAsync("initialize", new { protocolVersion = "2025-11-25", capabilities = new { }, clientInfo = new { name = "checks", version = "1" } });
            if (init.GetProperty("result").GetProperty("capabilities").GetProperty("tools").GetProperty("listChanged").GetBoolean())
                failures.Add(label + " must advertise tools.listChanged = false.");
            var names = ToolNames(await host.RequestAsync("tools/list", new { }));
            foreach (var expected in new[] { "encode_base64", "calculate_depth_of_field", "lookup_windows_error", "killermcp_update_status" })
                if (!names.Contains(expected, StringComparer.Ordinal)) failures.Add($"{label} list is missing {expected}.");
            if (names.Length != names.Distinct(StringComparer.Ordinal).Count()) failures.Add(label + " list repeats a tool.");
            // Everything is already listed, so a load changes nothing and never sends the notice this mode does not promise.
            host.Notify("notifications/initialized", new { });
            var noop = await host.RequestAsync("tools/call", new { name = "killermcp_load_tools", arguments = new { groups = new[] { "windows", "network", "conversion", "web", "text", "crypto", "development", "photography", "images_and_videos" } } });
            await host.RequestAsync("ping", new { });
            if (host.Notifications.Count != 0) failures.Add(label + " must not send list_changed.");
            if (noop.GetRawText().Contains("warning", StringComparison.Ordinal)) failures.Add(label + " load must not warn about a list it does not change.");
        }
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
    }

    // The runners reach any installed tool by name through the same checks a direct call gets.
    private static async Task RunnerChecksAsync()
    {
        var failures = new List<string>();
        await using var host = HostProcess.Start();
        await host.RequestAsync("initialize", new { protocolVersion = "2025-11-25", capabilities = new { }, clientInfo = new { name = "checks", version = "1" } });
        host.Notify("notifications/initialized", new { });
        async Task<(bool error, string text)> Run(string runner, object arguments)
        {
            var reply = await host.RequestAsync("tools/call", new { name = runner, arguments });
            if (reply.TryGetProperty("error", out var protocolError)) return (true, protocolError.GetRawText());
            var result = reply.GetProperty("result");
            return (result.TryGetProperty("isError", out var flag) && flag.GetBoolean(), result.GetProperty("content")[0].GetProperty("text").GetString()!);
        }

        var readOnly = await Run("killermcp_run_readonly", new { name = "encode_base64", arguments = new { text = "ready" } });
        if (readOnly.error || !readOnly.text.Contains("cmVhZHk=", StringComparison.Ordinal)) failures.Add("killermcp_run_readonly must run encode_base64: " + readOnly.text);
        var general = await Run("killermcp_run_tool", new { name = "calculate_percentage", arguments = new { mode = "percent_of", x = 50, y = 10 } });
        if (general.error) failures.Add("killermcp_run_tool must run a read-only tool too: " + general.text);

        var target = Path.Combine(host.Root, "written.txt");
        var refused = await Run("killermcp_run_readonly", new { name = "write_text_file_local", arguments = new { path = target, text = "no" } });
        if (!refused.error || !refused.text.Contains("killermcp_run_readonly will not run it", StringComparison.Ordinal))
            failures.Add("killermcp_run_readonly must refuse a tool that writes because it writes: " + refused.text);
        if (File.Exists(target))
        {
            File.Delete(target);
            failures.Add("killermcp_run_readonly let write_text_file_local write a file.");
        }

        foreach (var runner in new[] { "killermcp_run_readonly", "killermcp_run_tool" })
            foreach (var inner in new[] { "killermcp_run_tool", "killermcp_run_readonly", "killermcp_load_tools" })
            {
                var nested = await Run(runner, new { name = inner, arguments = new { name = "encode_base64", arguments = new { text = "x" } } });
                if (!nested.error || !nested.text.Contains("call " + inner + " directly", StringComparison.Ordinal))
                    failures.Add($"{runner} must refuse to run {inner}: {nested.text}");
            }

        var unknown = await Run("killermcp_run_tool", new { name = "no_such_tool", arguments = new { } });
        if (!unknown.error) failures.Add("A runner must refuse an unknown tool.");
        var badArguments = await Run("killermcp_run_readonly", new { name = "encode_base64", arguments = new { text = 5 } });
        if (!badArguments.error || !badArguments.text.Contains("Invalid arguments", StringComparison.Ordinal)) failures.Add("A runner must apply the inner tool's schema: " + badArguments.text);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var guarded = await Run("killermcp_run_readonly", new { name = "encode_file_base64_local", arguments = new { path = Path.Combine(home, ".aws", "credentials") } });
        if (!guarded.error) failures.Add("A runner must apply the path guards.");

        var log = File.ReadAllText(Path.Combine(host.Root, "calls.jsonl"));
        if (!log.Contains("\"encode_base64\"", StringComparison.Ordinal)) failures.Add("The call log must name the inner tool.");
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
    }

    private static string[] ToolNames(JsonElement reply) => reply.GetProperty("result").GetProperty("tools").EnumerateArray()
        .Select(tool => tool.GetProperty("name").GetString()!).ToArray();

    private sealed class HostProcess : IAsyncDisposable
    {
        private readonly System.Diagnostics.Process process;
        private readonly string root;
        private int nextId;
        public string Root => root;
        public readonly List<JsonElement> Notifications = [];

        private HostProcess(System.Diagnostics.Process process, string root) { this.process = process; this.root = root; }

        public static HostProcess Start(IDictionary<string, string>? environment = null, params string[] arguments)
        {
            var root = Path.Combine(Path.GetTempPath(), "killermcp-discovery-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var exe = Path.Combine(AppContext.BaseDirectory, "KillerMCP.exe");
            var info = new System.Diagnostics.ProcessStartInfo(exe)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
            };
            foreach (var argument in arguments) info.ArgumentList.Add(argument);
            info.Environment.Remove("KILLERMCP_ALL_TOOLS");
            info.Environment["KILLERMCP_UPDATE_API"] = "http://127.0.0.1:9/latest";
            info.Environment["KILLERMCP_UPDATE_CACHE"] = Path.Combine(root, "update.json");
            info.Environment["KILLERMCP_STATE_DIR"] = Path.Combine(root, "state");
            info.Environment["KILLERMCP_TOOL_CALL_LOG"] = Path.Combine(root, "calls.jsonl");
            foreach (var app in new[] { "KILLERPDF", "KILLERNOTES", "KILLERSHELL", "KILLERSCAN", "KILLERSHOT", "KILLENDAR", "KILLERBENCH" })
                info.Environment[app + "_CLI"] = Path.Combine(root, "missing.exe");
            if (environment is not null) foreach (var (key, value) in environment) info.Environment[key] = value;
            var process = System.Diagnostics.Process.Start(info)!;
            process.ErrorDataReceived += (_, _) => { };
            process.BeginErrorReadLine();
            return new HostProcess(process, root);
        }

        public void Notify(string method, object parameters) => Write(new { jsonrpc = "2.0", method, @params = parameters });

        /// <summary>Sends a request that stays open instead of getting a reply.</summary>
        public void Send(string id, string method, object parameters) => Write(new { jsonrpc = "2.0", id, method, @params = parameters });

        public async Task<JsonElement> RequestAsync(string method, object parameters)
        {
            var id = ++nextId;
            Write(new { jsonrpc = "2.0", id, method, @params = parameters });
            while (true)
            {
                var line = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30))
                    ?? throw new InvalidOperationException("KillerMCP closed stdout during " + method);
                var message = JsonDocument.Parse(line).RootElement.Clone();
                if (message.TryGetProperty("id", out var replyId) && replyId.ValueKind == JsonValueKind.Number && replyId.GetInt32() == id) return message;
                if (message.TryGetProperty("method", out _)) Notifications.Add(message);
            }
        }

        private void Write(object message)
        {
            process.StandardInput.WriteLine(JsonSerializer.Serialize(message));
            process.StandardInput.Flush();
        }

        public async ValueTask DisposeAsync()
        {
            try { process.StandardInput.Close(); } catch (IOException) { }
            if (!process.WaitForExit(10_000)) process.Kill(true);
            await Task.CompletedTask;
            process.Dispose();
            try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    // Requests worded the way people word them must put the right tool in the first three results.
    // The app tools are a snapshot of what the installed apps list; the built-in tools are the live ones.
    private static void SearchRankingChecks()
    {
        var failures = new List<string>();
        var apps = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "app-tools.json"))).RootElement.EnumerateArray()
            .Select(tool => (object)new { name = tool.GetProperty("name").GetString()!, description = tool.GetProperty("description").GetString()! });
        // These two name what they check only among the values they take.
        static object Bench(string name, string description, string argument, params string[] values) => new
        {
            name,
            description,
            inputSchema = JsonSerializer.SerializeToElement(new { type = "object", properties = new Dictionary<string, object> { [argument] = new { type = "string", @enum = values } } }),
        };
        object[] bench =
        [
            Bench("killerbench_check", "Run one read-only KillerBench check on this PC and return its JSON evidence. Nothing is changed.", "check",
                "vitals", "restart", "printers", "print_jobs", "dns", "volume_capacity", "storage", "crash_review", "update_history", "update_search", "defender", "firewall", "services",
                "update_events", "windows_update_task", "storage_events", "service_events", "crash_dumps", "file_history", "dhcp_leases", "smb_shares", "startup_apps", "disk_quotas"),
            Bench("killerbench_review", "Read-only KillerBench review. No repair, export or activation.", "operation",
                "duplicates", "large_files", "applications", "applications_compare", "browser_extensions", "device", "profiles", "services", "msi_product", "time_plan"),
        ];
        object[] catalog = [.. BuiltInTools.Definitions, .. apps, .. bench];
        foreach (var (query, right) in new (string, string[])[]
        {
            ("windows update failed", ["killerbench_check"]),
            ("windows update failed", ["lookup_windows_error"]),
            ("find large duplicate files", ["killerbench_review"]),
            ("printer stuck", ["killerbench_check"]),
            ("why did my pc crash", ["killerbench_check"]),
            ("merge these PDFs", ["killerpdf_merge"]),
            ("what's on my LAN", ["killerscan_scan_network"]),
            ("take a screenshot of my second monitor", ["killershot_capture_monitor"]),
            ("make this PDF smaller", ["killerpdf_optimize"]),
            ("what is using up my disk space", ["killershell_storage_report"]),
            ("what meetings do I have tomorrow", ["killendar_agenda"]),
            ("password protect a PDF", ["killerpdf_protect"]),
            ("find my note about the router", ["killernotes_search"]),
            ("what does error 0x80070005 mean", ["lookup_windows_error"]),
            ("is my internet slow", ["test_internet_speed"]),
            ("what is my public IP address", ["lookup_ip_address"]),
            ("turn a Word document into a PDF", ["killerpdf_convert_office"]),
            ("who makes the device with this MAC address", ["lookup_mac_vendor", "killerscan_mac_vendor"]),
            ("splitting a pdf", ["killerpdf_split"]),
            ("cropping a pdf", ["killerpdf_crop"]),
        })
        {
            var found = Find(query, 3, catalog);
            if (!found.Any(name => right.Contains(name, StringComparer.Ordinal)))
                failures.Add($"\"{query}\" must find {string.Join(" or ", right)} in the first three, got: {string.Join(", ", found)}");
        }
        // Words that only look alike must not bring in each other's tools.
        foreach (var (query, right, wrong) in new[]
        {
            ("note", (name: "killernotes_get", description: "Read one note by ID."), (name: "killershell_read_event_log", description: "Read recent log entries. Does not clear or change logs.")),
            ("settings", (name: "killershot_settings", description: "Read KillerShot's capture, recording and shortcut settings without changing them."), (name: "killerpdf_set_metadata", description: "Set the title of a local PDF.")),
        })
        {
            var found = Find(query, 3, [new { right.name, right.description }, new { wrong.name, wrong.description }]);
            if (!found.SequenceEqual([right.name])) failures.Add($"\"{query}\" must find only {right.name}, got: {string.Join(", ", found)}");
        }
        static string[] Find(string query, int limit, object[] tools)
        {
            var reply = new ToolSession(false).Call("killermcp_find_tools", JsonSerializer.SerializeToElement(new { query, limit }), tools, out _);
            return [.. JsonSerializer.SerializeToElement(reply).GetProperty("tools").EnumerateArray().Select(tool => tool.GetProperty("name").GetString()!)];
        }
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
    }

    private static void CatalogAndGroupingChecks()
    {
        var failures = new List<string>();
        var expectedBuiltInGroups = new[]
        {
            "windows", "network", "conversion", "web", "text",
            "crypto", "development", "photography", "images_and_videos",
        };

        // Every built-in tool must belong to either the core discovery set or one of the 9 killertools.net categories.
        var builtInNames = BuiltInTools.Definitions
            .Select(tool => (string)tool.GetType().GetProperty("name")!.GetValue(tool)!)
            .ToArray();
        foreach (var name in builtInNames)
        {
            if (ToolGroups.IsCore(name)) continue;
            var groups = ToolGroups.GroupsFor(name);
            if (groups.Count == 0) failures.Add("Built-in tool has no group: " + name);
            foreach (var group in groups)
                if (!expectedBuiltInGroups.Contains(group, StringComparer.Ordinal))
                    failures.Add($"Built-in tool {name} mapped to unexpected group {group}.");
        }

        // open_browser_companion_local must be included when either web or images_and_videos is loaded.
        var companionGroups = ToolGroups.GroupsFor("open_browser_companion_local");
        if (!companionGroups.Contains("web", StringComparer.Ordinal) || !companionGroups.Contains("images_and_videos", StringComparer.Ordinal))
            failures.Add("open_browser_companion_local must belong to both web and images_and_videos.");

        // With no adapters installed, only the 9 killertools.net categories appear (no uninstalled app groups).
        static string[] Listed(IEnumerable<string> names)
        {
            object[] catalog = [.. names.Select(name => (object)new { name, description = "" })];
            var reply = new ToolSession(false).Call("killermcp_list_groups", JsonSerializer.SerializeToElement(new { }), catalog, out _);
            return [.. JsonSerializer.SerializeToElement(reply).GetProperty("groups").EnumerateArray().Select(group => group.GetProperty("id").GetString()!)];
        }
        var emptyIds = Listed(builtInNames);
        if (!expectedBuiltInGroups.SequenceEqual(emptyIds, StringComparer.Ordinal))
            failures.Add("Expected exact 9 killertools.net categories without apps, got: " + string.Join(", ", emptyIds));

        // With adapters installed, their app groups and workflows appear; uninstalled apps stay hidden.
        var sampleAdapters = new[]
        {
            "killerpdf_merge", "killernotes_search", "killer_create_pdf", "killernotes_export_pdf", "killerbench_save_scan_note",
        };
        var withAppIds = Listed(builtInNames.Concat(sampleAdapters));
        foreach (var present in new[] { "killerpdf", "killernotes", "workflows" })
            if (!withAppIds.Contains(present, StringComparer.Ordinal)) failures.Add("Missing installed group: " + present);
        foreach (var absent in new[] { "killerscan", "killershell", "killendar", "killerbench", "killershot" })
            if (withAppIds.Contains(absent, StringComparer.Ordinal)) failures.Add("Uninstalled app group leaked: " + absent);

        // Workflow tools map to workflows, not their source app group.
        foreach (var workflow in new[] { "killer_create_pdf", "killernotes_export_pdf", "killerbench_save_scan_note", "killerpdf_save_text_as_note" })
            if (!ToolGroups.GroupsFor(workflow).SequenceEqual(["workflows"], StringComparer.Ordinal))
                failures.Add("Workflow tool mapped outside workflows: " + workflow);

        // Every discovery and runner core tool has exact ToolSafety annotations.
        AssertSafety("killermcp_list_groups", readOnly: true, destructive: false, openWorld: false, failures);
        AssertSafety("killermcp_find_tools", readOnly: true, destructive: false, openWorld: false, failures);
        AssertSafety("killermcp_describe_tool", readOnly: true, destructive: false, openWorld: false, failures);
        AssertSafety("killermcp_load_tools", readOnly: true, destructive: false, openWorld: false, failures);
        AssertSafety("killermcp_run_readonly", readOnly: true, destructive: false, openWorld: true, failures);
        AssertSafety("killermcp_run_tool", readOnly: false, destructive: true, openWorld: true, failures);
        AssertSafety("killermcp_update_status", readOnly: true, destructive: false, openWorld: true, failures);
        AssertSafety("killermcp_list_ai_apps", readOnly: true, destructive: false, openWorld: false, failures);
        AssertSafety("killermcp_connect_ai_app", readOnly: false, destructive: true, openWorld: false, failures);

        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
    }

    private static void AssertSafety(string name, bool readOnly, bool destructive, bool openWorld, List<string> failures)
    {
        var safety = ToolSafetyChecks.Hints(name);
        if (safety.GetProperty("readOnlyHint").GetBoolean() != readOnly
            || safety.GetProperty("destructiveHint").GetBoolean() != destructive
            || safety.GetProperty("openWorldHint").GetBoolean() != openWorld)
            failures.Add($"Unexpected annotations for {name}: {safety.GetRawText()}");
    }
}
