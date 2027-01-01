using KillerMCP;
using System.Text.Json;

internal static class BenchReadOnlyChecks
{
    private static readonly string[] Commands = ["workflows", "workflow-options", "recipes", "pack", "validation-plan", "validation-coverage", "msi-code", "investigate", "investigate-batch", "workflow-journal", "task-journal", "open", "knowledge-info", "knowledge", "knowledge-search", "knowledge-log", "knowledge-compare", "knowledge-active", "mac-vendor", "pci-vendor", "usb-vendor", "uefi-vendor", "bluetooth-company", "driver-reference", "duplicate-files", "large-files", "installed-apps", "installed-apps-compare", "browser-extensions", "profiles", "task-plan", "task-definition", "service-check", "msi-product", "time-plan", "task-inventory", "gateway-check", "update-service-events", "winsock-readiness", "third-party-updates"];

    public static bool Serve(string[] args)
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_BENCH_READONLY_FIXTURE") != "1") return false;
        if (args.SequenceEqual(["help"])) { Console.Write("full-scan"); return true; }
        if (args.SequenceEqual(["capabilities"]))
        {
            string? mode = Environment.GetEnvironmentVariable("KILLERMCP_BENCH_CAPABILITIES");
            if (mode == "legacy") { Environment.ExitCode = 2; return true; }
            if (mode == "malformed") { Console.Write("{\"schemaVersion\":1,\"version\":\"fixture\",\"commands\":[null]}"); return true; }
            Console.Write(JsonSerializer.Serialize(new { fullAnswerSwitch = Environment.GetEnvironmentVariable("KILLERMCP_BENCH_FULL") == "1" ? "--full" : null, schemaVersion = 1, version = Version.TryParse(mode, out _) ? mode : "fixture", commands = mode == "limited" ? new[] { "workflows" } : [.. Commands, "device-check"] }));
            return true;
        }
        if (Environment.GetEnvironmentVariable("KILLERMCP_BENCH_CALL_LOG") is { } log) File.AppendAllText(log, JsonSerializer.Serialize(args) + "\n");
        if (BenchAnswerSizeChecks.Serve(args)) return true;
        if (args.Contains("truncated-fixture")) { Console.Write(new string('X', 16 * 1024 * 1024 + 1000)); return true; }
        if (args.Contains("attention-fixture")) { Environment.ExitCode = 3; Console.Write("{\"state\":\"Attention\"}"); return true; }
        if (args.Contains("unclear-fixture")) { Environment.ExitCode = 3; Console.Write("{\"state\":\"Unknown\"}"); return true; }
        if (args[^1] is "FF:FF:FF:00:11:22" or "FFFF" or "65535") { Environment.ExitCode = 3; Console.Write("{\"match\":null,\"note\":\"No matching vendor\"}"); return true; }
        if (args.Contains("refused.example")) { Environment.ExitCode = 2; Console.Error.Write("Invalid host"); return true; }
        if (args.Contains("partial-fixture")) { Environment.ExitCode = 3; Console.Write("{\"partial\":true,\"state\":\"Unknown\"}"); return true; }
        if (args[0] == "investigate-batch") { foreach (var path in args.Skip(1)) Console.WriteLine(JsonSerializer.Serialize(new { path, error = "Fixture incomplete evidence" })); Environment.ExitCode = 3; return true; }
        Console.Write(JsonSerializer.Serialize(new { forwarded = args }));
        return true;
    }

    public static async Task RunAsync()
    {
        string scratch = Environment.GetEnvironmentVariable("KILLERMCP_BENCH_CHECK_ROOT") ?? throw new InvalidOperationException("Set KILLERMCP_BENCH_CHECK_ROOT to a fresh owned scratch folder.");
        if (Directory.Exists(scratch)) throw new InvalidOperationException("Check folder already exists.");
        Directory.CreateDirectory(scratch);
        string log = Path.Combine(scratch, "calls.jsonl");
        string file = Path.Combine(scratch, "evidence.json");
        File.WriteAllText(file, "{}");
        File.WriteAllText(log, "");
        Environment.SetEnvironmentVariable("KILLERMCP_BENCH_READONLY_FIXTURE", "1");
        Environment.SetEnvironmentVariable("KILLERMCP_BENCH_CALL_LOG", log);
        Environment.SetEnvironmentVariable("KILLERMCP_BENCH_CAPABILITIES", null);
        var tools = (await KillerBenchAdapter.CreateAsync(Environment.ProcessPath, null)).ToDictionary(item => item.Tool.Name);
        if (!tools.ContainsKey("killerbench_catalog")) throw new InvalidOperationException("Missing read-only catalog tool.");
        int assertions = 0;
        void Require(bool condition) { assertions++; if (!condition) throw new InvalidOperationException("Read-only check failed: " + assertions); }
        // Recover archives finished repair journal records: it writes, and removes nothing.
        var recover = ToolSafetyChecks.Hints(tools["killerbench_repair_recover"]);
        Require(!recover.GetProperty("readOnlyHint").GetBoolean() && !recover.GetProperty("destructiveHint").GetBoolean());
        async Task<JsonElement> Call(string tool, object input, bool rejected = false)
        {
            using var document = JsonDocument.Parse(JsonSerializer.Serialize(input));
            int before = File.ReadAllLines(log).Length;
            var response = await tools[tool].CallAsync(document.RootElement, CancellationToken.None);
            Require(response.IsError == rejected);
            if (rejected) { Require(File.ReadAllLines(log).Length == before); return default; }
            var root = JsonDocument.Parse(response.Text).RootElement.Clone();
            if (root.TryGetProperty("result", out var result)) return result.Clone();
            return root;
        }
        var served = new HashSet<string>(StringComparer.Ordinal);
        async Task Forward(string tool, object input, params string[] expected)
        {
            using var arguments = JsonDocument.Parse(JsonSerializer.Serialize(input));
            using var schema = JsonDocument.Parse(tools[tool].Tool.InputSchema.ToJsonString());
            var schemaError = KillerMCP.Services.Mcp.ToolSchema.Validate(arguments.RootElement, schema.RootElement);
            if (schemaError is not null) throw new InvalidOperationException("Published schema rejected " + JsonSerializer.Serialize(input) + ": " + schemaError);
            Require(schemaError is null);
            var result = await Call(tool, input);
            Require(result.GetProperty("data").GetProperty("forwarded").EnumerateArray().Select(value => value.GetString()).SequenceEqual(expected));
            // An agent's call passes the server's own checks first, and a call that works here has to pass them, too.
            // They depend on which arguments there are, so one call with the same ones is enough.
            if (!served.Add(tool + string.Join(' ', arguments.RootElement.EnumerateObject().Select(item => item.Name == "operation" ? item.Value.GetString() : item.Name)))) return;
            KillerMCP.Services.Mcp.ToolRegistry.SetAdapters(tools.Values);
            try
            {
                var answer = JsonSerializer.SerializeToElement(await KillerMCP.Services.Mcp.ToolRegistry.CallAsync(JsonSerializer.SerializeToElement(new { name = tool, arguments = input }), new JsonSerializerOptions()));
                if (answer.GetProperty("isError").GetBoolean()) throw new InvalidOperationException($"The server refused {tool} {JsonSerializer.Serialize(input)}: {answer}");
            }
            finally { KillerMCP.Services.Mcp.ToolRegistry.SetAdapters([]); }
        }
        // Some model services refuse every tool in a request when one schema has oneOf, anyOf or allOf at its top level.
        foreach (var (name, tool) in tools)
            foreach (var keyword in new[] { "oneOf", "anyOf", "allOf" })
                if (tool.Tool.InputSchema.ContainsKey(keyword)) throw new InvalidOperationException($"{name} has {keyword} at the top level of its schema.");
        // So the description says which fields each operation takes, with a question mark on the optional ones.
        foreach (var (name, fields) in new[]
        {
            ("killerbench_knowledge", "bluetooth(pack, identity)"), ("killerbench_evidence", "task_journal(path, completion?)"),
            ("killerbench_review", "large_files(root, minBytes?, maxFiles?, limit?)"), ("killerbench_catalog", "workflows()"),
        })
            if (!tools[name].Tool.Description.Contains(fields, StringComparison.Ordinal)) throw new InvalidOperationException($"{name} does not describe {fields}.");
        await Call("killerbench_knowledge", new { operation = "bluetooth", pack = file, identity = "76" }, true);
        await Call("killerbench_knowledge", new { operation = "bluetooth", pack = file, identity = 65536 }, true);
        await Call("killerbench_knowledge", new { operation = "driver", pack = file, identity = 76, architecture = "x64", platform = "client", build = 26100 }, true);
        await Call("killerbench_knowledge", new { operation = "uefi", pack = file, registry = "PNP", identity = new string('A', 17) }, true);
        await Call("killerbench_knowledge", new { operation = "mac", pack = file, identity = "AA:BB:CC:00:11:22", build = 26100 }, true);
        await Call("killerbench_knowledge", new { operation = "mac", pack = file }, true);
        await Forward("killerbench_catalog", new { operation = "workflows" }, "workflows");
        await Forward("killerbench_catalog", new { operation = "workflow_options", workflow = "storage" }, "workflow-options", "storage");
        await Forward("killerbench_catalog", new { operation = "packs" }, "pack", "list");
        await Forward("killerbench_catalog", new { operation = "pack_validate", path = file }, "pack", "validate", file);
        await Forward("killerbench_catalog", new { operation = "validation_plan", recipe = "windows.component-store" }, "validation-plan", "--recipe", "windows.component-store");
        await Forward("killerbench_evidence", new { operation = "investigate", path = file }, "investigate", file, "--json");
        await Forward("killerbench_evidence", new { operation = "workflow_journal", path = file }, "workflow-journal", file);
        await Forward("killerbench_evidence", new { operation = "task_journal", path = file, completion = file }, "task-journal", file, "--completion", file);
        await Forward("killerbench_evidence", new { operation = "capture", path = file }, "open", file, "--json");
        await Forward("killerbench_knowledge", new { operation = "info", pack = file }, "knowledge-info", file);
        await Forward("killerbench_knowledge", new { operation = "lookup", pack = file, context = "fixture", query = "001" }, "knowledge", file, "fixture", "001");
        await Forward("killerbench_knowledge", new { operation = "log", pack = file, context = "fixture", path = file }, "knowledge-log", file, "fixture", file);
        await Forward("killerbench_knowledge", new { operation = "search", pack = file, context = "fixture", query = "synthetic" }, "knowledge-search", file, "fixture", "synthetic");
        await Forward("killerbench_knowledge", new { operation = "compare", before = file, after = file }, "knowledge-compare", file, file);
        await Forward("killerbench_knowledge", new { operation = "driver", pack = file, identity = "PCI\\VEN_1234", architecture = "x64", platform = "client", build = 26100 }, "driver-reference", file, "PCI\\VEN_1234", "x64", "client", "26100");
        await Forward("killerbench_knowledge", new { operation = "mac", pack = file, identity = "AA:BB:CC:00:11:22" }, "mac-vendor", file, "AA:BB:CC:00:11:22");
        await Forward("killerbench_knowledge", new { operation = "pci", pack = file, identity = "PCI\\VEN_1234" }, "pci-vendor", file, "PCI\\VEN_1234");
        await Forward("killerbench_knowledge", new { operation = "usb", pack = file, identity = "USB\\VID_1234" }, "usb-vendor", file, "USB\\VID_1234");
        await Forward("killerbench_knowledge", new { operation = "bluetooth", pack = file, identity = 76 }, "bluetooth-company", file, "76");
        await Forward("killerbench_knowledge", new { operation = "uefi", pack = file, registry = "PNP", identity = "ABC" }, "uefi-vendor", file, "PNP", "ABC");
        await Forward("killerbench_review", new { operation = "duplicates", root = scratch, maxFiles = 12, minBytes = 1 }, "duplicate-files", scratch, "--min-bytes", "1", "--max-files", "12");
        await Forward("killerbench_review", new { operation = "large_files", root = scratch, limit = 4 }, "large-files", scratch, "--limit", "4");
        await Forward("killerbench_review", new { operation = "applications" }, "installed-apps");
        await Forward("killerbench_review", new { operation = "applications_compare", before = file, after = file }, "installed-apps-compare", file, file);
        await Forward("killerbench_review", new { operation = "browser_extensions" }, "browser-extensions");
        await Forward("killerbench_review", new { operation = "device", category = "problems" }, "device-check", "problems");
        await Call("killerbench_review", new { operation = "device", category = "invalid" }, true);
        await Forward("killerbench_review", new { operation = "profiles", days = 90, dependencies = true }, "profiles", "--days", "90", "--dependencies");
        await Forward("killerbench_review", new { operation = "profiles", dependencies = false }, "profiles");
        await Forward("killerbench_review", new { operation = "task_plan", path = file }, "task-plan", file);
        await Forward("killerbench_review", new { operation = "task_definition", folder = "\\Fixture", name = "Example" }, "task-definition", "\\Fixture", "Example");
        await Forward("killerbench_review", new { operation = "services", names = new[] { "Spooler", "wuauserv" } }, "service-check", "Spooler", "wuauserv");
        await Forward("killerbench_review", new { operation = "msi_product", productCode = "{00000000-0000-0000-0000-000000000001}" }, "msi-product", "{00000000-0000-0000-0000-000000000001}");
        await Forward("killerbench_review", new { operation = "time_plan" }, "time-plan");
        await Forward("killerbench_check", new { check = "task_inventory" }, "task-inventory");
        foreach (var command in new[] { "gateway-check", "update-service-events", "winsock-readiness" })
            await Forward("killerbench_check", new { check = command.Replace('-', '_') }, command);
        await Forward("killerbench_check", new { check = "volume_capacity", drive = "c:" }, "volume-capacity", "C:");
        await Forward("killerbench_check", new { check = "storage", drive = "c:" }, "storage-check", "C:");

        // Exit code 3 also stands for a check that worked and found something.
        foreach (var (query, meaning) in new[] { ("attention-fixture", "finished, and something needs attention"), ("unclear-fixture", "finished without a clear result"), ("partial-fixture", "finished without a clear result") })
        {
            var found = await Call("killerbench_knowledge", new { operation = "search", pack = file, context = "fixture", query });
            if (found.GetProperty("meaning").GetString() != meaning) throw new InvalidOperationException($"{query} must mean \"{meaning}\": {found.GetRawText()}");
        }

        // A refusal names the option that doesn't belong and the ones that do.
        async Task Refusal(string tool, object input, string expected)
        {
            var refused = await tools[tool].CallAsync(JsonSerializer.SerializeToElement(input), CancellationToken.None);
            if (!refused.IsError || refused.Text != expected) throw new InvalidOperationException($"{tool} must say \"{expected}\", not: {refused.Text}");
        }
        await Refusal("killerbench_review", new { operation = "applications", limit = 20 }, "applications doesn't take limit. It takes no other options.");
        await Refusal("killerbench_review", new { operation = "duplicates", root = scratch, minBytes = 1024, limit = 20 }, "duplicates doesn't take limit. It takes root, minBytes and maxFiles.");
        await Refusal("killerbench_check", new { check = "vitals", host = "unused.example", port = 1 }, "vitals doesn't take host or port. It takes no other options.");
        await Refusal("killerbench_check", new { check = "task_inventory", drive = "C:" }, "task_inventory doesn't take drive. It takes no other options.");
        var noPack = await tools["killerbench_knowledge"].CallAsync(JsonSerializer.SerializeToElement(new { operation = "pci", identity = "8086:15B8" }), CancellationToken.None);
        if (!noPack.IsError || !noPack.Text.Contains("knowledge pack file", StringComparison.Ordinal) || !noPack.Text.Contains("2.0.1", StringComparison.Ordinal))
            throw new InvalidOperationException("A lookup without a pack must say where the data comes from: " + noPack.Text);

        // A check that KillerBench refused has nothing to save.
        var saving = (await KillerBenchAdapter.CreateAsync(Environment.ProcessPath, Environment.ProcessPath)).ToDictionary(item => item.Tool.Name);
        var failed = await saving["killerbench_check"].CallAsync(JsonSerializer.SerializeToElement(new { check = "dns", host = "refused.example" }), CancellationToken.None);
        var unsaved = await saving["killerbench_save_scan_note"].CallAsync(JsonSerializer.SerializeToElement(new { jobId = JsonDocument.Parse(failed.Text).RootElement.GetProperty("jobId").GetString() }), CancellationToken.None);
        if (!unsaved.IsError || !unsaved.Text.Contains("Invalid host", StringComparison.Ordinal) || File.ReadAllText(log).Contains("\"create\"", StringComparison.Ordinal))
            throw new InvalidOperationException("A refused check must not become a note: " + unsaved.Text);

        // A command without its own help line is not offered, and neither is one this KillerBench lacks.
        await Call("killerbench_check", new { check = "third_party_updates" }, true);
        await Call("killerbench_check", new { check = "uac_policy" }, true);
        await Forward("killerbench_code_lookup", new { kind = "msi", code = "1603" }, "msi-code", "1603");

        await Call("killerbench_review", new { operation = "profiles", execute = true }, true);
        await Call("killerbench_review", new { operation = "profiles", backupTo = scratch }, true);
        await Call("killerbench_review", new { operation = "profiles", days = 0 }, true);
        await Call("killerbench_review", new { operation = "profiles", dependencies = "true" }, true);
        await Call("killerbench_review", new { operation = "large_files", root = scratch, maxFiles = 10001 }, true);
        // KillerBench path fields reach the settings folders through the KillerBench CLI, so they get the same read guard.
        var guarded = scratch + "-guard";
        using (KillerBenchSettings.UseTestFolders(Path.Combine(guarded, "state"), Path.Combine(guarded, "bench")))
        {
            Directory.CreateDirectory(KillerBenchSettings.Folder);
            var settingsFile = Path.Combine(KillerBenchSettings.Folder, "pack.json");
            File.WriteAllText(settingsFile, "{}");
            await Call("killerbench_knowledge", new { operation = "info", pack = settingsFile }, true);
            await Call("killerbench_evidence", new { operation = "task_journal", path = file, completion = settingsFile }, true);
            await Call("killerbench_review", new { operation = "large_files", root = guarded }, true);
            await Call("killerbench_review", new { operation = "large_files", root = KillerBenchSettings.Folder }, true);

            // KillerBench keeps its journals beside its settings. The evidence tool reads those and nothing else there.
            string Bench(params string[] parts)
            {
                var path = Path.Combine([KillerBenchSettings.BenchFolder, .. parts]);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (!File.Exists(path)) File.WriteAllText(path, "{}");
                return path;
            }
            string workflow = Bench("Workflows", "workflow-0123456789abcdef0123456789abcdef.json"), triage = Bench("Triage", "triage-20261228-120000-01234567.jsonl");
            await Forward("killerbench_evidence", new { operation = "workflow_journal", path = workflow }, "workflow-journal", workflow);
            await Forward("killerbench_evidence", new { operation = "investigate", path = triage }, "investigate", triage, "--json");
            await Call("killerbench_evidence", new { operation = "batch", paths = new[] { workflow, triage } });
            string[] closed =
            [
                Bench("agent-repairs.json"), Bench("agent-repair-lock.json"), Bench("appearance.json"), Bench("Workflows", "orca-cache-reset.lock"), Bench("Workflows", "other.json"),
                Bench("Workflows", "sub", "workflow-1.json"), Bench("Triage", "agent-repairs.json"), Bench("Profiles", "profile-plan-1.json"), Bench("workflow-1.json"),
                Path.Combine(KillerBenchSettings.BenchFolder, "Workflows", "..", "agent-repairs.json"), settingsFile,
            ];
            foreach (var path in closed)
            {
                await Call("killerbench_evidence", new { operation = "workflow_journal", path }, true);
                await Call("killerbench_evidence", new { operation = "batch", paths = new[] { workflow, path } }, true);
            }
            await Call("killerbench_evidence", new { operation = "task_journal", path = workflow }, true);
            await Call("killerbench_evidence", new { operation = "task_journal", path = triage }, true);
            // KillerBench names a task's records after a hash of the task, and those are all that task_journal opens there.
            const string attempt = "0123456789abcdef0123456789abcdef";
            var pending = new string('A', 60) + "0123.pending.json";
            string task = Bench("TaskRegistration", pending), verified = Bench("TaskRegistration", pending + ".verified.json");
            string[] tasks =
            [
                task, verified, .. new[] { "not-dispatched", "prepared", "recovered", "recovered-prepared" }.Select(state => Bench("TaskRegistration", $"{pending}.{attempt}.{state}.json")),
            ];
            string[] noTasks =
            [
                Bench("TaskRegistration", "agent-repairs.json"), Bench("TaskRegistration", "x" + pending), Bench("TaskRegistration", "0123.pending.json"), Bench("TaskRegistration", pending + ".tmp"),
                Bench("TaskRegistration", $"{pending}.{attempt}.other.json"), Bench("TaskRegistration", "sub", pending), Bench("Workflows", pending), Bench(pending),
                Path.Combine(KillerBenchSettings.BenchFolder, "TaskRegistration", "..", "agent-repairs.json"),
            ];
            foreach (var path in tasks)
            {
                await Forward("killerbench_evidence", new { operation = "task_journal", path }, "task-journal", path);
                await Forward("killerbench_evidence", new { operation = "task_journal", path = task, completion = path }, "task-journal", task, "--completion", path);
                foreach (var operation in new[] { "investigate", "workflow_journal", "capture" }) await Call("killerbench_evidence", new { operation, path }, true);
                await Call("killerbench_evidence", new { operation = "batch", paths = new[] { workflow, path } }, true);
            }
            foreach (var path in noTasks.Concat(closed))
            {
                await Call("killerbench_evidence", new { operation = "task_journal", path }, true);
                await Call("killerbench_evidence", new { operation = "task_journal", path = task, completion = path }, true);
            }
            await Call("killerbench_knowledge", new { operation = "log", pack = file, context = "fixture", path = workflow }, true);
            await Call("killerbench_review", new { operation = "task_plan", path = workflow }, true);
            // An agent's call passes the server's own path check first.
            KillerMCP.Services.Mcp.ToolRegistry.SetAdapters(tools.Values);
            try
            {
                async Task<bool> Refused(string name, object arguments) => JsonSerializer.SerializeToElement(await KillerMCP.Services.Mcp.ToolRegistry.CallAsync(
                    JsonSerializer.SerializeToElement(new { name, arguments }), new JsonSerializerOptions())).GetProperty("isError").GetBoolean();
                Require(!await Refused("killerbench_evidence", new { operation = "workflow_journal", path = workflow }));
                Require(!await Refused("killerbench_evidence", new { operation = "investigate", path = triage }));
                foreach (var path in closed) Require(await Refused("killerbench_evidence", new { operation = "investigate", path }));
                Require(!await Refused("killerbench_evidence", new { operation = "task_journal", path = task, completion = verified }));
                Require(await Refused("killerbench_evidence", new { operation = "task_journal", path = workflow }));
                Require(await Refused("killerbench_evidence", new { operation = "investigate", path = task }));
                Require(await Refused("killerbench_review", new { operation = "task_plan", path = task }));
                foreach (var path in noTasks) Require(await Refused("killerbench_evidence", new { operation = "task_journal", path }));
                Require(await Refused("killerbench_knowledge", new { operation = "log", pack = file, context = "fixture", path = workflow }));
                Require(await Refused("encode_file_base64_local", new { path = workflow }));
            }
            finally { KillerMCP.Services.Mcp.ToolRegistry.SetAdapters([]); }
            Require(AgentPaths.ReadRefusal(workflow) is not null && AgentPaths.WriteRefusal(workflow) is not null && AgentPaths.IsProtectedLocation(triage));
            Require(AgentPaths.ReadRefusal(task) is not null && AgentPaths.WriteRefusal(task) is not null && AgentPaths.IsProtectedLocation(task));
        }
        Directory.Delete(guarded, true);
        await Call("killerbench_review", new { operation = "task_plan", path = file, inspectExecutable = true }, true);
        await Call("killerbench_review", new { operation = "services", names = new[] { "--execute" } }, true);
        await Call("killerbench_review", new { operation = "msi_product", productCode = "foo;calc" }, true);
        await Call("killerbench_check", new { check = "task_inventory", drive = "C:" }, true);
        await Call("killerbench_check", new { check = "vitals", host = "unused.example" }, true);
        await Call("killerbench_catalog", new { operation = "workflows", workflow = "unused" }, true);
        await Call("killerbench_catalog", new { operation = "pack_export", path = file }, true);
        await Call("killerbench_knowledge", new { operation = "activate", pack = file }, true);
        await Call("killerbench_knowledge", new { operation = "search", pack = file, context = "fixture", query = "--execute" }, true);
        await Call("killerbench_knowledge", new { operation = "driver", pack = file, identity = "PCI\\VEN_1234", architecture = "invalid", platform = "client", build = 1 }, true);
        await Call("killerbench_evidence", new { operation = "batch", paths = Array.Empty<string>() }, true);
        await Call("killerbench_evidence", new { operation = "batch", paths = Enumerable.Repeat(file, 13).ToArray() }, true);
        await Call("killerbench_evidence", new { operation = "investigate", path = "relative.json" }, true);
        await Call("killerbench_evidence", new { operation = "investigate", path = @"\\.\PhysicalDrive0" }, true);
        await Call("killerbench_evidence", new { operation = "investigate", path = @"\\203.0.113.9\share\private.log" }, true);
        int duplicateBefore = File.ReadAllLines(log).Length;
        using (var duplicate = JsonDocument.Parse("{\"operation\":\"workflows\",\"operation\":\"packs\"}"))
            Require((await tools["killerbench_catalog"].CallAsync(duplicate.RootElement, CancellationToken.None)).IsError);
        Require(File.ReadAllLines(log).Length == duplicateBefore);
        var batch = await Call("killerbench_evidence", new { operation = "batch", paths = new[] { file, file } });
        Require(batch.GetProperty("exitCode").GetInt32() == 3 && batch.GetProperty("records").GetArrayLength() == 2);
        var partial = await Call("killerbench_knowledge", new { operation = "search", pack = file, context = "fixture", query = "partial-fixture" });
        Require(partial.GetProperty("exitCode").GetInt32() == 3 && partial.GetProperty("data").GetProperty("partial").GetBoolean());
        var truncated = await Call("killerbench_knowledge", new { operation = "search", pack = file, context = "fixture", query = "truncated-fixture" });
        Require(truncated.GetProperty("truncated").GetBoolean() && !truncated.TryGetProperty("data", out _));
        // Asking for everything wouldn't bring back what was never read.
        Require(truncated.GetProperty("leftOut").GetProperty("note").GetString() is { } unread && unread.Contains("16 MB", StringComparison.Ordinal) && !unread.Contains("fullEvidence", StringComparison.Ordinal));

        string record = Path.Combine(scratch, "record.json");
        File.WriteAllText(record, "{\"artifacts\":[{\"name\":\"evidence.json\"}]}");
        await Forward("killerbench_catalog", new { operation = "validation_coverage", paths = new[] { record } }, "validation-coverage", record);
        File.WriteAllText(record, "{\"artifactDirectory\":\"..\\\\outside\",\"artifacts\":[{\"name\":\"private\"}]}");
        await Call("killerbench_catalog", new { operation = "validation_coverage", paths = new[] { record } }, true);
        File.WriteAllText(Path.Combine(scratch, "active.json"), "{\"FileName\":\"pack-example.kbkp\"}");
        await Forward("killerbench_knowledge", new { operation = "active_status", root = scratch, publicKey = file, packId = "example", minimumRevision = 1 }, "knowledge-active", scratch, file, "example", "1");
        File.WriteAllText(Path.Combine(scratch, "active.json"), "{\"FileName\":\"\\\\\\\\203.0.113.9\\\\private\"}");
        await Call("killerbench_knowledge", new { operation = "active_status", root = scratch, publicKey = file, packId = "example", minimumRevision = 1 }, true);
        File.WriteAllText(Path.Combine(scratch, "active.json"), new string('X', 16385));
        await Call("killerbench_knowledge", new { operation = "active_status", root = scratch, publicKey = file, packId = "example", minimumRevision = 1 }, true);
        File.WriteAllText(record, new string('X', 1048577));
        await Call("killerbench_catalog", new { operation = "validation_coverage", paths = new[] { record } }, true);

        // From 2.0.1 the lists of makers come with KillerBench, so only the lookups in a pack of one's own need the pack.
        foreach (var version in new[] { "2.0.0.0", "2.0.1.0", "2.1.0.0" })
        {
            Environment.SetEnvironmentVariable("KILLERMCP_BENCH_CAPABILITIES", version);
            tools = (await KillerBenchAdapter.CreateAsync(Environment.ProcessPath, null)).ToDictionary(item => item.Tool.Name);
            var description = tools["killerbench_knowledge"].Tool.Description;
            foreach (var (input, expected) in new (object, string[])[]
            {
                (new { operation = "mac", identity = "AA:BB:CC:00:11:22" }, ["mac-vendor", "AA:BB:CC:00:11:22"]),
                (new { operation = "pci", identity = "PCI\\VEN_1234" }, ["pci-vendor", "PCI\\VEN_1234"]),
                (new { operation = "usb", identity = "USB\\VID_1234" }, ["usb-vendor", "USB\\VID_1234"]),
                (new { operation = "bluetooth", identity = 76 }, ["bluetooth-company", "76"]),
                (new { operation = "uefi", registry = "PNP", identity = "ABC" }, ["uefi-vendor", "PNP", "ABC"]),
                (new { operation = "info" }, ["knowledge-info"]),
            })
            {
                var name = JsonSerializer.SerializeToElement(input).GetProperty("operation").GetString()!;
                if (version == "2.0.0.0")
                {
                    await Refusal("killerbench_knowledge", input, "pack is missing. KillerBench 2.0.0 has no hardware database of its own. Install KillerBench 2.1.0 or later, or give the path of a knowledge pack file.");
                    if (!description.Contains(name + "(pack", StringComparison.Ordinal) || description.Contains("pack?", StringComparison.Ordinal)) throw new InvalidOperationException("2.0.0 needs a pack for " + name + ": " + description);
                    continue;
                }
                await Forward("killerbench_knowledge", input, expected);
                if (!description.Contains(name + "(pack?", StringComparison.Ordinal)) throw new InvalidOperationException(version + " needs no pack for " + name + ": " + description);
            }
            // A pack that is given is used in every version.
            await Forward("killerbench_knowledge", new { operation = "mac", pack = file, identity = "AA:BB:CC:00:11:22" }, "mac-vendor", file, "AA:BB:CC:00:11:22");
            foreach (var (name, input) in new (string, object)[]
            {
                ("lookup", new { operation = "lookup", context = "fixture", query = "001" }), ("search", new { operation = "search", context = "fixture", query = "synthetic" }), ("log", new { operation = "log", context = "fixture", path = file }),
                ("driver", new { operation = "driver", identity = "PCI\\VEN_1234", architecture = "x64", platform = "client", build = 26100 }),
            })
                await Refusal("killerbench_knowledge", input, $"pack is missing. {name} needs the path of a knowledge pack file in every version of KillerBench.");
            await Call("killerbench_knowledge", new { operation = "uefi", identity = "ABC" }, true);
        }
        // For a lookup, exit code 3 means that the list doesn't have the number.
        foreach (var input in new object[] { new { operation = "mac", identity = "FF:FF:FF:00:11:22" }, new { operation = "pci", identity = "FFFF" }, new { operation = "usb", pack = file, identity = "FFFF" }, new { operation = "bluetooth", identity = 65535 }, new { operation = "uefi", registry = "ACPI", identity = "FFFF" } })
        {
            var missing = await Call("killerbench_knowledge", input);
            if (missing.GetProperty("meaning").GetString() != "finished, and the list doesn't have it") throw new InvalidOperationException("A number the list doesn't have is not a fault: " + missing.GetRawText());
        }

        foreach (var mode in new[] { "legacy", "malformed", "limited" })
        {
            Environment.SetEnvironmentVariable("KILLERMCP_BENCH_CAPABILITIES", mode);
            tools = (await KillerBenchAdapter.CreateAsync(Environment.ProcessPath, null)).ToDictionary(item => item.Tool.Name);
            Require(tools.ContainsKey("killerbench_repair_preview"));
            Require(tools.ContainsKey("killerbench_catalog") == (mode == "limited"));
            Require(!tools.ContainsKey("killerbench_evidence"));
            await Call("killerbench_code_lookup", new { kind = "msi", code = "1603" }, true);
            if (mode == "limited") await Call("killerbench_catalog", new { operation = "packs" }, true);
        }
        Environment.SetEnvironmentVariable("KILLERMCP_BENCH_CAPABILITIES", null);
        await BenchAnswerSizeChecks.RunAsync(scratch, log);
        Environment.SetEnvironmentVariable("KILLERMCP_BENCH_READONLY_FIXTURE", null);
        Environment.SetEnvironmentVariable("KILLERMCP_BENCH_CALL_LOG", null);
        Console.WriteLine($"PASS: {assertions} read-only KillerBench checks, exact forwarding, mutation refusal, bounds, capability compatibility, nested references, partial and truncated evidence.");
    }

    public static async Task RunRealAsync()
    {
        string cli = Environment.GetEnvironmentVariable("KILLERMCP_BENCH_REAL_CLI") ?? throw new InvalidOperationException("Missing CLI path.");
        string root = Environment.GetEnvironmentVariable("KILLERMCP_BENCH_CHECK_ROOT") ?? throw new InvalidOperationException("Missing owned root.");
        if (Directory.Exists(root)) throw new InvalidOperationException("Fresh root already exists.");
        Directory.CreateDirectory(root);
        string xml = Path.Combine(root, "events.xml");
        File.WriteAllText(xml, "<Events><Event xmlns=\"http://schemas.microsoft.com/win/2004/08/events/event\"><System><Provider Name=\"Microsoft-Windows-PrintService\"/><EventID>372</EventID><EventRecordID>1</EventRecordID><Level>2</Level><TimeCreated SystemTime=\"2026-09-12T12:00:00Z\"/></System></Event></Events>");
        string pack = Path.Combine(root, "pack.json");
        File.WriteAllText(pack, JsonSerializer.Serialize(new { SchemaVersion = 1, Id = "fixture", Revision = 1, PublishedOn = "2026-09-13", License = "Synthetic", Entries = new[] { new { Context = "fixture", Code = "001", Title = "Synthetic symptom", Explanation = "Test reference", SourceUrl = "https://example.com/reference", VerifiedOn = "2026-09-13", AppliesTo = "Fixture product" } } }));
        var tools = (await KillerBenchAdapter.CreateAsync(cli, null)).ToDictionary(item => item.Tool.Name);
        int count = 0;
        async Task<JsonElement> Read(string name, object arguments)
        {
            using var input = JsonDocument.Parse(JsonSerializer.Serialize(arguments));
            var response = await tools[name].CallAsync(input.RootElement, CancellationToken.None);
            if (response.IsError) throw new InvalidOperationException(response.Text);
            using var parsed = JsonDocument.Parse(response.Text);
            var value = parsed.RootElement;
            if (value.TryGetProperty("result", out var result)) value = result;
            if (value.GetProperty("exitCode").GetInt32() is not (0 or 3)) throw new InvalidOperationException(response.Text);
            count++;
            return value.Clone();
        }
        await Read("killerbench_catalog", new { operation = "workflows" });
        await Read("killerbench_catalog", new { operation = "workflow_options", workflow = "storage" });
        await Read("killerbench_catalog", new { operation = "validation_plan" });
        await Read("killerbench_code_lookup", new { kind = "msi", code = "1603" });
        var evidence = await Read("killerbench_evidence", new { operation = "investigate", path = xml });
        if (evidence.GetProperty("data").GetProperty("findings").GetArrayLength() != 1) throw new InvalidOperationException("XML finding missing.");
        var batch = await Read("killerbench_evidence", new { operation = "batch", paths = new[] { xml, xml } });
        if (batch.GetProperty("records").GetArrayLength() != 2) throw new InvalidOperationException("Batch order/count missing.");
        await Read("killerbench_knowledge", new { operation = "info", pack });
        var search = await Read("killerbench_knowledge", new { operation = "search", pack, context = "fixture", query = "synthetic" });
        if (search.GetProperty("data").GetProperty("totalMatches").GetInt32() != 1) throw new InvalidOperationException("Knowledge search missing.");
        await Read("killerbench_knowledge", new { operation = "compare", before = pack, after = pack });
        Console.WriteLine($"PASS: {count} real CLI adapter reads, catalog discovery, MSI lookup, XML investigation/batch and knowledge info/search/compare. No native diagnostics or repairs.");
    }
}
