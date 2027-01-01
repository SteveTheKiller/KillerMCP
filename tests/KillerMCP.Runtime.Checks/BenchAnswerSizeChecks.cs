using KillerMCP;
using System.Text.Json;

/// <summary>A KillerBench answer stays small enough for an agent unless the call asks for everything, whichever version is installed.</summary>
internal static class BenchAnswerSizeChecks
{
    private const int Bound = 128 * 1024;

    /// <summary>Stands in for commands with long answers. With KILLERMCP_BENCH_FULL set it is a KillerBench that shortens them itself.</summary>
    public static bool Serve(string[] args)
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_BENCH_LONG") != "1") return false;
        bool shortens = Environment.GetEnvironmentVariable("KILLERMCP_BENCH_FULL") == "1", full = args.Contains("--full");
        // KillerBench 2.0.0 refuses an option it doesn't know.
        if (full && !shortens) { Environment.ExitCode = 2; Console.Error.Write("Unknown option --full"); return true; }
        static object Result(string name, string state, string output) => new { name, state, detail = "Fixture detail", repair = (string?)null, evidence = new { exitCode = 0, output, error = "", truncated = false }, effectiveState = state };
        if (args[0] == "investigate-batch")
        {
            foreach (var path in args.Skip(1).Where(path => path != "--full"))
                Console.WriteLine(shortens && !full ? JsonSerializer.Serialize(new { path, leftOut = new { note = "This is the short answer. Add --full to the same command to get everything." } }) : JsonSerializer.Serialize(new { path }));
            return true;
        }
        object? answer = args[0] switch
        {
            // The same list in every result, as in KillerBench 2.0.0.
            "device-check" => Enumerable.Range(1, 108).Select(item => Result("Device " + item, item == 107 ? "Attention" : "Clear", new string('d', 20_800))).ToArray(),
            "servicing-logs" => new[] { Result("CBS log", "Attention", new string('a', 1_000_000)), Result("DISM log", "Clear", new string('b', 1_000_000)), Result("Setup log", "Clear", new string('c', 1_000_000)) },
            "recipes" => Enumerable.Range(1, 189).Select(item => new { id = "recipe-" + item, title = "Fixture recipe", nativeCapability = new { label = "Fixture", scenarios = Enumerable.Range(1, 30).Select(scenario => new { id = scenario, text = new string('s', 150) }) } }).ToArray(),
            "installed-apps" => new { applications = Enumerable.Range(1, 4000).Select(item => new { name = "Application " + item, publisher = "Fixture", version = "1.0." + item }) },
            // Nothing here that a rule knows: one deep, wide tree of texts.
            "profiles" => new { tree = Enumerable.Range(1, 300).ToDictionary(item => "branch" + item, _ => Enumerable.Range(1, 40).ToDictionary(leaf => "leaf" + leaf, _ => new string('t', 90))) },
            "time-plan" => new { state = "Clear", evidence = new { exitCode = 0, output = "short", error = "", truncated = false } },
            // As long as a servicing log can get.
            "duplicate-files" => new { files = new string('f', 5 * 1024 * 1024) },
            _ => null,
        };
        if (answer is null) return false;
        if (shortens && !full && args[0] is "device-check" or "servicing-logs")
        {
            const string Note = "This is the short answer. Left out: raw evidence. Add --full to the same command to get everything.";
            Console.Write(args[0] == "device-check"
                ? JsonSerializer.Serialize(new object[] { Result("Device 1", "Clear", ""), new { name = "Short answer", state = "Information", detail = Note, effectiveState = "Information", leftOut = new { note = Note } } })
                : JsonSerializer.Serialize(new { state = "Clear", journalPath = "fixture", leftOut = new { note = "This is the short answer. Add --full to the same command to get everything, or read the saved run with workflow-journal FILE --full." } }));
            return true;
        }
        Console.Write(JsonSerializer.Serialize(answer));
        return true;
    }

    public static async Task RunAsync(string scratch, string log)
    {
        Environment.SetEnvironmentVariable("KILLERMCP_BENCH_LONG", "1");
        try
        {
            foreach (var shortens in new[] { false, true })
            {
                Environment.SetEnvironmentVariable("KILLERMCP_BENCH_FULL", shortens ? "1" : null);
                var tools = (await KillerBenchAdapter.CreateAsync(Environment.ProcessPath, null)).ToDictionary(item => item.Tool.Name);
                async Task<(string Text, JsonElement Result)> Call(string tool, object input)
                {
                    using var arguments = JsonDocument.Parse(JsonSerializer.Serialize(input));
                    var answer = await tools[tool].CallAsync(arguments.RootElement, CancellationToken.None);
                    if (answer.IsError) throw new InvalidOperationException($"{tool} {JsonSerializer.Serialize(input)} failed: {answer.Text[..Math.Min(500, answer.Text.Length)]}");
                    var root = JsonDocument.Parse(answer.Text).RootElement;
                    // A poll of the finished job says the same.
                    using var poll = JsonDocument.Parse(JsonSerializer.Serialize(new { jobId = root.GetProperty("jobId").GetString() }));
                    Require((await tools["killerbench_job"].CallAsync(poll.RootElement, CancellationToken.None)).Text == answer.Text, tool + " and killerbench_job must answer alike");
                    return (answer.Text, root.GetProperty("result").Clone());
                }

                foreach (var tool in new[] { "killerbench_check", "killerbench_scan", "killerbench_evidence", "killerbench_review", "killerbench_catalog", "killerbench_knowledge", "killerbench_repair_preview" })
                {
                    var field = tools[tool].Tool.InputSchema["properties"]!["fullEvidence"];
                    Require(field?["type"]?.GetValue<string>() == "boolean" && field["default"]?.GetValue<bool>() == false, tool + " must take fullEvidence, off by default");
                    Require(tools[tool].Tool.Description.Contains("leftOut", StringComparison.Ordinal), tool + " must say where a short answer names what is missing");
                }

                var calls = new (string Tool, object Short, object Full, string Command)[]
                {
                    ("killerbench_review", new { operation = "device", category = "input" }, new { operation = "device", category = "input", fullEvidence = true }, "device-check"),
                    ("killerbench_check", new { check = "servicing_logs" }, new { check = "servicing_logs", fullEvidence = true }, "servicing-logs"),
                    ("killerbench_check", new { check = "recipes" }, new { check = "recipes", fullEvidence = true }, "recipes"),
                    ("killerbench_catalog", new { operation = "recipes" }, new { operation = "recipes", fullEvidence = true }, "recipes"),
                    ("killerbench_review", new { operation = "applications" }, new { operation = "applications", fullEvidence = true }, "installed-apps"),
                    ("killerbench_review", new { operation = "profiles" }, new { operation = "profiles", fullEvidence = true }, "profiles"),
                    ("killerbench_review", new { operation = "duplicates", root = scratch }, new { operation = "duplicates", root = scratch, fullEvidence = true }, "duplicate-files"),
                };
                foreach (var (tool, asked, askedFull, command) in calls)
                {
                    var (text, result) = await Call(tool, asked);
                    Require(text.Length <= Bound, $"{command} answered with {text.Length} characters, more than {Bound}");
                    Require(!LastCall(log).Contains("--full"), command + " must not ask for everything by itself");
                    bool own = shortens && command is "device-check" or "servicing-logs";
                    if (!own)
                    {
                        var note = result.GetProperty("leftOut").GetProperty("note").GetString()!;
                        Require(note.Contains("fullEvidence", StringComparison.Ordinal) && note.Contains("Left out", StringComparison.Ordinal) && note.Contains("the call that started this job", StringComparison.Ordinal), command + " must say what is missing and how to get it: " + note);
                    }
                    Require(!text.Contains("--full", StringComparison.Ordinal), command + " must name the parameter and not KillerBench's option: " + text[..Math.Min(600, text.Length)]);
                    if (own) Require(text.Contains("the call that started this job with fullEvidence", StringComparison.Ordinal), command + " must say how an agent gets everything");

                    var (whole, wholeResult) = await Call(tool, askedFull);
                    Require(whole.Length > Bound && !wholeResult.TryGetProperty("leftOut", out _) && !wholeResult.TryGetProperty("truncated", out _), command + " must be whole when the call asks for it");
                    Require(LastCall(log).Contains("--full") == shortens, command + " must pass --full only to a KillerBench that knows it");
                }

                // What a list needs to be understood stays: every device, the one that needs a look, and how much is gone.
                if (!shortens)
                {
                    var devices = (await Call("killerbench_review", new { operation = "device", category = "input" })).Result;
                    Require(devices.GetProperty("data").GetArrayLength() == 108, "Every device stays in the list");
                    Require(devices.GetProperty("data")[0].GetProperty("evidence").GetProperty("outputCharactersLeftOut").GetInt32() == 20_800, "A result says how much evidence it lost");
                    Require(devices.GetProperty("leftOut").GetProperty("evidenceCharacters").GetInt32() == 108 * 20_800, "The answer says how much evidence is missing");
                    var recipes = (await Call("killerbench_check", new { check = "recipes" })).Result.GetProperty("data");
                    Require(recipes.GetArrayLength() == 189 && recipes[188].GetProperty("id").GetString() == "recipe-189", "Every recipe stays in the list");
                    var applications = (await Call("killerbench_review", new { operation = "applications" })).Result.GetProperty("data");
                    int kept = applications.GetProperty("applications").GetArrayLength();
                    Require(kept > 100 && kept + applications.GetProperty("applicationsLeftOut").GetInt32() == 4000, "A cut list says how many entries are missing: " + kept);
                }

                // A batch has one answer for each file, and KillerBench shortens each on its own.
                string first = Path.Combine(scratch, "evidence.json");
                var batch = (await Call("killerbench_evidence", new { operation = "batch", paths = new[] { first, first } })).Result;
                Require(batch.GetProperty("records").GetArrayLength() == 2 && !batch.TryGetProperty("text", out _), "A batch is not in the answer twice");
                Require(!batch.GetRawText().Contains("--full", StringComparison.Ordinal) && batch.GetRawText().Contains("fullEvidence", StringComparison.Ordinal) == shortens, "A record names the parameter: " + batch.GetRawText());

                // A small answer is not touched.
                var plan = (await Call("killerbench_review", new { operation = "time_plan" })).Result;
                Require(plan.GetProperty("data").GetProperty("evidence").GetProperty("output").GetString() == "short" && !plan.TryGetProperty("leftOut", out _), "A small answer stays as it is");
                // Only true and false are switches.
                using var wrong = JsonDocument.Parse("{\"check\":\"recipes\",\"fullEvidence\":\"yes\"}");
                Require((await tools["killerbench_check"].CallAsync(wrong.RootElement, CancellationToken.None)).IsError, "fullEvidence takes true or false");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("KILLERMCP_BENCH_LONG", null);
            Environment.SetEnvironmentVariable("KILLERMCP_BENCH_FULL", null);
        }
        Console.WriteLine("PASS: KillerBench answers stay within 128 KB unless fullEvidence is true, with KillerBench 2.0.0 and 2.1.0.");
    }

    private static string[] LastCall(string log) => JsonSerializer.Deserialize<string[]>(File.ReadAllLines(log)[^1])!;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
