using System.Diagnostics;
using System.Text.Json.Nodes;
using KillerMCP.Configuration;

/// <summary>Which AI apps KillerMCP is connected to, connecting one of them, and the choices it remembers.</summary>
internal static class ConnectionChecks
{
    public static void Run(string scratch)
    {
        // Antigravity can write its own entry for KillerMCP without args. That is the same connection, not a different one.
        EntryWithoutArguments(Folder(scratch, "no-arguments"));
        EmptyOrMissingSettings(Folder(scratch, "empty"));
        AntigravityMoves(Folder(scratch, "moves"));
        States(Folder(scratch, "states"));
        CodexIsAsked(Folder(scratch, "codex"));
        ChoicesAreRemembered(Folder(scratch, "choices"));
        ChoicesAtTheSameMoment(Folder(scratch, "same-moment"));
        OffersNeedTheAppItself(Folder(scratch, "offers"));
        OneQuestionADay(Folder(scratch, "questions"));
        TestRunsKeepNoChoices(Folder(scratch, "redirected"));
        Commands(Folder(scratch, "commands"));
        if (OperatingSystem.IsWindows()) foreach (var name in new[] { "J\u00FCrgen", "\u0141ukasz" }) LettersOutsideAscii(Folder(scratch, "letters"), name);
    }

    private static void EntryWithoutArguments(string root)
    {
        var executable = Host(root);
        var settings = Path.Combine(root, "mcp_config.json");
        File.WriteAllText(settings, new JsonObject { ["mcpServers"] = new JsonObject { ["killermcp"] = new JsonObject { ["command"] = executable } } }.ToJsonString());
        var before = File.ReadAllText(settings);
        Equal("Antigravity already has the correct KillerMCP connection.", ClientRegistration.RegisterJsonClient(settings, "Antigravity", executable));
        Equal(before, File.ReadAllText(settings));
        Equal(true, ClientRegistration.RemoveJsonClient(settings, "Antigravity", executable));
        // An empty env, which Claude Code writes, changes nothing either. One with a variable in it does.
        Equal(true, ClientRegistration.Matches(new JsonObject { ["command"] = executable, ["env"] = new JsonObject() }, executable));
        Equal(false, ClientRegistration.Matches(new JsonObject { ["command"] = executable, ["env"] = new JsonObject { ["A"] = "b" } }, executable));
        Equal(false, ClientRegistration.Matches(new JsonObject { ["command"] = executable, ["args"] = "text" }, executable));
    }

    private static void EmptyOrMissingSettings(string root)
    {
        var (executable, home, environment) = Computer(root);
        var settings = Path.Combine(home, ".gemini", "config", "mcp_config.json");
        Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
        File.WriteAllText(settings, "");
        Equal("notConnected", State(executable, environment, "Antigravity"));
        ClientConfiguration.Connect(executable, "Antigravity", environment);
        Equal(executable, Command(settings));
        File.Delete(settings);
        ClientConfiguration.Connect(executable, "Antigravity", environment);
        Equal(executable, Command(settings));
        Equal("connected", State(executable, environment, "Antigravity"));
    }

    // Antigravity's move to its new settings folder is not the user's no, so an update brings the entry along. After a no it stays out.
    private static void AntigravityMoves(string root)
    {
        var (executable, home, environment) = Computer(root);
        var old = Install(home, Path.Combine(".gemini", "antigravity"), "mcp_config.json");
        File.WriteAllText(old, "{}");
        ClientConfiguration.Connect(executable, "Antigravity", environment);
        Equal(executable, Command(old));
        var current = Install(home, Path.Combine(".gemini", "config"), "mcp_config.json");
        Equal(false, ClientConfiguration.Status(executable, environment).Single(app => app.Name == "Antigravity").Offer);
        ClientConfiguration.UpdateAll(executable, environment);
        Equal(executable, Command(current));
        ClientConfiguration.Disconnect(executable, "Antigravity", environment);
        Equal(false, HasEntry(old) || HasEntry(current));
        ClientConfiguration.UpdateAll(executable, environment);
        Equal(false, HasEntry(old) || HasEntry(current));
    }

    private static void States(string root)
    {
        var (executable, home, environment) = Computer(root);
        Equal("Claude Code,Claude Desktop,Codex,Cursor,GitHub Copilot,Gemini CLI,Antigravity,Windsurf", string.Join(",", ClientConfiguration.Status(executable, environment).Select(app => app.Name)));
        Equal(true, ClientConfiguration.Status(executable, environment).All(app => app.State == "notInstalled" && !app.Offer));
        var cursor = Install(home, ".cursor", "mcp.json");
        Equal("notConnected", State(executable, environment, "Cursor"));

        Equal("KillerMCP was added to Cursor. Restart Cursor to use it.", ClientConfiguration.Connect(executable, "cursor", environment));
        Equal("connected", State(executable, environment, "Cursor"));
        Equal("Cursor already has the correct KillerMCP connection.", ClientConfiguration.Connect(executable, "Cursor", environment));
        Equal("KillerMCP was removed from Cursor. Restart Cursor to finish.", ClientConfiguration.Disconnect(executable, "Cursor", environment));
        Equal("notConnected", State(executable, environment, "Cursor"));
        Equal("Cursor has no KillerMCP connection.", ClientConfiguration.Disconnect(executable, "Cursor", environment));

        // An app that has something else under KillerMCP's name, or settings nobody can read, says why and is left alone.
        foreach (var text in new[] { "{\"mcpServers\":{\"killermcp\":{\"command\":\"other\",\"args\":[]}}}", "{ not json" })
        {
            File.WriteAllText(cursor, text);
            var app = ClientConfiguration.Status(executable, environment).Single(item => item.Name == "Cursor");
            Equal("needsAttention", app.State);
            Equal(true, app.Note!.Contains("Cursor", StringComparison.Ordinal));
            Throws<InvalidOperationException, InvalidDataException>(() => ClientConfiguration.Connect(executable, "Cursor", environment));
            Equal(text, File.ReadAllText(cursor));
        }

        // Only the supported apps can be named, and only one that is on this computer can be connected.
        Throws<ArgumentException, ArgumentException>(() => ClientConfiguration.Connect(executable, cursor, environment));
        Throws<InvalidOperationException, InvalidOperationException>(() => ClientConfiguration.Connect(executable, "Windsurf", environment));
        Equal(false, Directory.Exists(Path.Combine(home, ".codeium")));
    }

    // Codex changes its own settings, so it is asked instead of read.
    private static void CodexIsAsked(string root)
    {
        var (executable, _, environment) = Computer(root);
        var state = Path.Combine(root, "codex.json");
        var previous = Environment.GetEnvironmentVariable("KILLERMCP_FAKE_CODEX_STATE");
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_STATE", state);
        try
        {
            environment["CODEX_CLI_PATH"] = Environment.ProcessPath;
            Equal("notConnected", State(executable, environment, "Codex"));
            Equal("KillerMCP was added to Codex. Restart Codex to use it.", ClientConfiguration.Connect(executable, "Codex", environment));
            Equal("connected", State(executable, environment, "Codex"));
            Equal("KillerMCP was removed from Codex. Restart Codex to finish.", ClientConfiguration.Disconnect(executable, "Codex", environment));
            Equal(false, File.Exists(state));
            // Setup never brings back what the user disconnected, in Codex as in the others.
            Equal(true, ClientConfiguration.RegisterAll(executable, environment).Any(message => message.StartsWith("Codex was left alone", StringComparison.Ordinal)));
            Equal(false, File.Exists(state));
        }
        finally { Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_STATE", previous); }
    }

    private static void ChoicesAreRemembered(string root)
    {
        var (executable, home, environment) = Computer(root);
        var cursor = Install(home, ".cursor", "mcp.json");
        var windsurf = Install(home, Path.Combine(".codeium", "windsurf"), "mcp_config.json");
        bool Offered(string name) => ClientConfiguration.Status(executable, environment).Single(app => app.Name == name).Offer;

        Equal(true, Offered("Cursor"));
        ClientConfiguration.Decline("Cursor", environment);
        Equal(false, Offered("Cursor"));
        Equal(true, Offered("Windsurf"));

        // Setup and every update connect what they find, but not an app the user said no to.
        ClientConfiguration.RegisterAll(executable, environment);
        Equal(false, HasEntry(cursor));
        Equal(executable, Command(windsurf));

        // Taking the entry out by hand counts as a no, too.
        File.WriteAllText(windsurf, "{}");
        Equal(false, Offered("Windsurf"));
        ClientConfiguration.RegisterAll(executable, environment);
        Equal(false, HasEntry(windsurf));

        // The same when setup runs before anything looked at the app again.
        ClientConfiguration.Connect(executable, "Windsurf", environment);
        File.WriteAllText(windsurf, "{}");
        ClientConfiguration.RegisterAll(executable, environment);
        Equal(false, HasEntry(windsurf));

        // The user's own click always works.
        ClientConfiguration.Connect(executable, "Cursor", environment);
        Equal(executable, Command(cursor));

        // An app that was uninstalled and comes back is new again.
        ClientConfiguration.Disconnect(executable, "Cursor", environment);
        Directory.Delete(Path.GetDirectoryName(cursor)!, true);
        Equal("notInstalled", State(executable, environment, "Cursor"));
        Install(home, ".cursor", "mcp.json");
        Equal(true, Offered("Cursor"));

        // Choices nobody can read mean no offers, so a lost no never turns into a question at every start.
        var choices = Path.Combine(home, ".killermcp", "ai-apps.json");
        var saved = File.ReadAllText(choices);
        File.WriteAllText(choices, "{ not json");
        Equal(false, Offered("Cursor"));
        File.WriteAllText(choices, saved);
        Equal(true, Offered("Cursor"));

        // Neither do choices nobody can save.
        using (new FileStream(choices + ".lock", FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose))
            Equal(false, Offered("Cursor"));

        // Uninstalling KillerMCP takes its own notes along.
        ClientConfiguration.RemoveAll(executable, environment);
        Equal(false, Directory.Exists(Path.GetDirectoryName(choices)));
    }

    private static void ChoicesAtTheSameMoment(string root)
    {
        var (executable, home, environment) = Computer(root);
        foreach (var folder in new[] { ".cursor", ".copilot", Path.Combine(".codeium", "windsurf") }) Folder(home, folder);
        string[] names = ["Cursor", "GitHub Copilot", "Windsurf"];
        Parallel.ForEach(names, name => ClientConfiguration.Decline(name, environment));
        Equal(false, ClientConfiguration.Status(executable, environment).Any(app => app.Offer));
    }

    private static void OffersNeedTheAppItself(string root)
    {
        // Antigravity keeps its files in Gemini CLI's folder, and VS Code can run without Copilot.
        var (executable, home, environment) = Computer(root);
        Directory.CreateDirectory(Path.Combine(home, ".gemini", "config"));
        var programs = Folder(root, "programs");
        File.WriteAllText(Path.Combine(programs, OperatingSystem.IsWindows() ? "code.exe" : "code"), "fixture");
        environment["PATH"] = programs;
        string Offered() => string.Join(",", ClientConfiguration.Status(executable, environment).Where(app => app.Offer).Select(app => app.Name));
        Equal("Antigravity", Offered());
        File.WriteAllText(Path.Combine(home, ".gemini", "settings.json"), "{}");
        Directory.CreateDirectory(Path.Combine(home, ".copilot"));
        Equal("GitHub Copilot,Gemini CLI,Antigravity", Offered());
    }

    // What the host asks before it opens the offer window. Whoever gets a name has to show it.
    private static void OneQuestionADay(string root)
    {
        var (executable, home, environment) = Computer(root);
        var now = new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero);
        string? Next(double hours) => ClientConfiguration.NextOffer(executable, environment, now.AddHours(hours));
        Equal(null, Next(0));
        Folder(home, ".cursor");
        Folder(home, Path.Combine(".codeium", "windsurf"));

        // Several hosts look at the same moment, and one of them gets the question.
        Equal("Cursor", string.Join(",", Enumerable.Range(0, 6).AsParallel().WithDegreeOfParallelism(6).Select(_ => Next(0)).OfType<string>()));
        // The window was closed without an answer, so it asks again another day. For an agent that lists the apps the offer stays open.
        Equal(null, Next(23));
        Equal(true, ClientConfiguration.Status(executable, environment).Single(app => app.Name == "Cursor").Offer);
        Equal("Cursor", Next(25));
        Equal(null, Next(26));
        // A no is final and frees the next question, as a yes does.
        ClientConfiguration.Decline("Cursor", environment);
        Equal("Windsurf", Next(26));
        ClientConfiguration.Connect(executable, "Windsurf", environment);
        Equal(null, Next(300));
        // A clock that was wrong and is right again doesn't hold a question back.
        Folder(home, ".copilot");
        Equal("GitHub Copilot", Next(9000));
        Equal("GitHub Copilot", Next(301));
        // An update leaves an app that was only asked about to the question, and setup by hand connects it.
        ClientConfiguration.UpdateAll(executable, environment);
        Equal("notConnected", State(executable, environment, "GitHub Copilot"));
        ClientConfiguration.RegisterAll(executable, environment);
        Equal("connected", State(executable, environment, "GitHub Copilot"));
        // Gone and back is new, even when nothing but this looked in between.
        Directory.Delete(Path.Combine(home, ".cursor"), true);
        Equal(null, Next(302));
        Folder(home, ".cursor");
        Equal("Cursor", Next(302));
    }

    private static void TestRunsKeepNoChoices(string root)
    {
        // A run with redirected settings files must never read or change the real user's choices.
        var (executable, home, environment) = Computer(root);
        environment["KILLERMCP_TEST_CURSOR_CONFIG"] = Path.Combine(root, "cursor.json");
        ClientConfiguration.RegisterAll(executable, environment);
        Equal(executable, Command(Path.Combine(root, "cursor.json")));
        Equal(false, Directory.Exists(Path.Combine(home, ".killermcp")));
        Equal(false, ClientConfiguration.Status(executable, environment).Any(app => app.Offer));
    }

    // The configurator itself, as the host, setup and a Linux terminal start it. Every settings file is redirected.
    private static void Commands(string root)
    {
        var name = OperatingSystem.IsWindows() ? "KillerMCP.Configure.exe" : "KillerMCP.Configure";
        var configurator = Path.Combine(AppContext.BaseDirectory, name);
        var host = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "KillerMCP.exe" : "KillerMCP");
        var settings = new Dictionary<string, string>();
        foreach (var client in new[] { "CLAUDE", "CURSOR", "COPILOT", "GEMINI", "ANTIGRAVITY", "WINDSURF", "CLAUDE_DESKTOP" })
            settings[$"KILLERMCP_TEST_{client}_CONFIG"] = Path.Combine(root, client + ".json");
        settings["PATH"] = string.Empty;
        settings["CODEX_CLI_PATH"] = Path.Combine(root, "no-codex");
        settings["KILLERMCP_TEST_AI_APPS"] = Path.Combine(root, "choices", "ai-apps.json");
        (int Code, string Output, string Error) Run(params string[] arguments)
        {
            var start = new ProcessStartInfo(configurator, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var (key, value) in settings) start.Environment[key] = value;
            using var process = Process.Start(start)!;
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, output.Trim(), error.Result.Trim());
        }

        var version = typeof(KillerMcpEntry).Assembly.GetName().Version!.ToString(3);
        Equal("KillerMCP " + version, Run("version").Output);

        var status = JsonNode.Parse(Run("status", "--json").Output)!;
        Equal(1, status["formatVersion"]!.GetValue<int>());
        Equal(version, status["version"]!.GetValue<string>());
        Equal(8, status["apps"]!.AsArray().Count);
        var cursor = status["apps"]!.AsArray().Single(app => app!["name"]!.GetValue<string>() == "Cursor")!;
        Equal("notConnected", cursor["state"]!.GetValue<string>());
        Equal(true, cursor["offer"]!.GetValue<bool>());

        // A person reads the same without --json, the apps that weren't found included.
        var text = Run("status").Output;
        Equal(true, text.Contains("KillerMCP " + version, StringComparison.Ordinal) && text.Contains("Cursor: not connected", StringComparison.Ordinal) && text.Contains("Codex: not installed", StringComparison.Ordinal));

        Equal("KillerMCP was added to Cursor. Restart Cursor to use it.", Run("connect", "Cursor").Output);
        Equal(host, Command(settings["KILLERMCP_TEST_CURSOR_CONFIG"]));
        // In a terminal nobody quotes the name.
        Equal(0, Run("connect", "Claude", "Code").Code);
        Equal(host, Command(settings["KILLERMCP_TEST_CLAUDE_CONFIG"]));
        Equal(0, Run("disconnect", "Cursor").Code);
        Equal(false, HasEntry(settings["KILLERMCP_TEST_CURSOR_CONFIG"]));
        Equal("KillerMCP won't offer to connect Windsurf again.", Run("decline", "Windsurf").Output);
        Equal("Claude Desktop", Run("offer").Output);
        Equal(string.Empty, Run("offer").Output);

        // Setup's own call says what it looked for and didn't find, and leaves the two apps above alone.
        var registered = Run("register", host);
        Equal(0, registered.Code);
        Equal(true, registered.Output.StartsWith("KillerMCP " + version, StringComparison.Ordinal));
        Equal(true, registered.Output.Contains("Not found on this computer: Codex.", StringComparison.Ordinal));
        Equal(false, HasEntry(settings["KILLERMCP_TEST_CURSOR_CONFIG"]));
        Equal(false, HasEntry(settings["KILLERMCP_TEST_WINDSURF_CONFIG"]));
        Equal(host, Command(settings["KILLERMCP_TEST_GEMINI_CONFIG"]));

        // An update refreshes what is connected and leaves an app nobody was asked about to the offer.
        settings["KILLERMCP_TEST_AI_APPS"] = Path.Combine(root, "update", "ai-apps.json");
        File.Delete(settings["KILLERMCP_TEST_GEMINI_CONFIG"]);
        var updated = Run("update", host);
        Equal(0, updated.Code);
        Equal(false, HasEntry(settings["KILLERMCP_TEST_GEMINI_CONFIG"]));
        Equal(false, HasEntry(settings["KILLERMCP_TEST_CURSOR_CONFIG"]));
        Equal(host, Command(settings["KILLERMCP_TEST_CLAUDE_CONFIG"]));
        Equal(true, updated.Output.Contains("Gemini CLI was left alone, because nobody has chosen to connect it yet.", StringComparison.Ordinal));
        Equal(true, JsonNode.Parse(Run("status", "--json").Output)!["apps"]!.AsArray().Single(app => app!["name"]!.GetValue<string>() == "Gemini CLI")!["offer"]!.GetValue<bool>());
        // That holds when the choices cannot be read, too. Setup, which the user starts, does connect it.
        File.WriteAllText(settings["KILLERMCP_TEST_AI_APPS"], "{ not json");
        Equal(0, Run("update", host).Code);
        Equal(false, HasEntry(settings["KILLERMCP_TEST_GEMINI_CONFIG"]));
        File.Delete(settings["KILLERMCP_TEST_AI_APPS"]);
        Equal(0, Run("register", host).Code);
        Equal(host, Command(settings["KILLERMCP_TEST_GEMINI_CONFIG"]));
        Equal(2, Run("update", Path.Combine(root, Path.GetFileName(host))).Code);

        var missing = Run("connect", "Codex");
        Equal(1, missing.Code);
        Equal("Codex was not found on this computer.", missing.Error);
        Equal(1, Run("connect", "Notepad").Code);
        foreach (var wrong in new string[][] { [], ["connect"], ["status", "Cursor"], ["offer", "Cursor"], ["nonsense"] }) Equal(2, Run(wrong).Code);
    }

    // A program that starts the configurator reads UTF-8, whatever code page the console has. On a computer whose own code
    // page is UTF-8 the difference would not show, so the console gets another one first.
    private static void LettersOutsideAscii(string root, string account)
    {
        var folder = Folder(root, account);
        foreach (var file in Directory.GetFiles(AppContext.BaseDirectory)) File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        var settings = new Dictionary<string, string>();
        foreach (var client in new[] { "CLAUDE", "CURSOR", "COPILOT", "GEMINI", "ANTIGRAVITY", "WINDSURF", "CLAUDE_DESKTOP" })
            settings[$"KILLERMCP_TEST_{client}_CONFIG"] = Path.Combine(folder, client + ".json");
        settings["CODEX_CLI_PATH"] = Environment.ProcessPath!;
        settings["KILLERMCP_FAKE_CODEX_STATE"] = Path.Combine(folder, "codex.json");
        settings["KILLERMCP_TEST_AI_APPS"] = Path.Combine(folder, "choices", "ai-apps.json");
        settings["CODEX_HOME"] = folder;
        // Setup's commands go through every app, so nothing may lead to the real user's folders.
        foreach (var name in new[] { "HOME", "USERPROFILE", "APPDATA", "LOCALAPPDATA" }) settings[name] = Folder(folder, "home");
        settings["PATH"] = Environment.GetFolderPath(Environment.SpecialFolder.System);
        (int Code, string Output, string Error) Run(string arguments)
        {
            var start = new ProcessStartInfo("cmd.exe", $"/d /s /c \"chcp 850 >nul & \"{Path.Combine(folder, "KillerMCP.Configure.exe")}\" {arguments}\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8,
            };
            foreach (var (key, value) in settings) start.Environment[key] = value;
            using var process = Process.Start(start)!;
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, output.Trim(), error.Result.Trim());
        }

        // The reason of a refusal names the file with its own letters.
        Directory.CreateDirectory(settings["KILLERMCP_TEST_CURSOR_CONFIG"]);
        var refused = Run("connect Cursor");
        Equal(1, refused.Code);
        Equal(refused.Error, refused.Error.Contains(folder, StringComparison.Ordinal) ? refused.Error : "a reason that names " + folder);
        // Codex answers with KillerMCP's own path, which has to be recognized.
        Equal((0, "KillerMCP was added to Codex. Restart Codex to use it.", string.Empty), Run("connect Codex"));
        Equal("connected", JsonNode.Parse(Run("status --json").Output)!["apps"]!.AsArray().Single(app => app!["name"]!.GetValue<string>() == "Codex")!["state"]!.GetValue<string>());
        Equal((0, "KillerMCP was removed from Codex. Restart Codex to finish.", string.Empty), Run("disconnect Codex"));

        // Another program gets what the user has to do in parts, from the list and from a change it asked for.
        Directory.Delete(settings["KILLERMCP_TEST_CURSOR_CONFIG"]);
        string cursorFile = settings["KILLERMCP_TEST_CURSOR_CONFIG"], host = Path.Combine(folder, "KillerMCP.exe");
        JsonObject InList() => JsonNode.Parse(Run("status --json").Output)!["apps"]!.AsArray().Single(app => app!["name"]!.GetValue<string>() == "Cursor")!.AsObject();
        // Nothing to do: the fields that were always there, and no others.
        Equal("name,state,offer,note", string.Join(',', InList().Select(field => field.Key)));
        File.WriteAllText(cursorFile, "{ // mine\n}");
        var step = InList();
        Equal("name,state,offer,note,reason,action,settings,entryName,entry", string.Join(',', step.Select(field => field.Key)));
        Equal(("comments", "add", cursorFile, "killermcp"), (step["reason"]!.GetValue<string>(), step["action"]!.GetValue<string>(), step["settings"]!.GetValue<string>(), step["entryName"]!.GetValue<string>()));
        var asked = Run("connect Cursor --json");
        var answer = JsonNode.Parse(asked.Output)!.AsObject();
        Equal((1, 1, false), (asked.Code, answer["formatVersion"]!.GetValue<int>(), answer["done"]!.GetValue<bool>()));
        Equal(asked.Error, answer["note"]!.GetValue<string>());
        foreach (var field in new[] { "reason", "action", "settings", "entryName", "entry" }) Equal(step[field]!.GetValue<string>(), answer[field]!.GetValue<string>());
        // Pasted, it connects the app.
        File.WriteAllText(cursorFile, "{ // mine\n\"mcpServers\": {" + answer["entry"]!.GetValue<string>() + "}}");
        Equal(host, JsonNode.Parse("{" + answer["entry"]!.GetValue<string>() + "}")!["killermcp"]!["command"]!.GetValue<string>());
        Equal("connected", InList()["state"]!.GetValue<string>());
        Equal("remove", JsonNode.Parse(Run("disconnect Cursor --json").Output)!["action"]!.GetValue<string>());
        File.Delete(cursorFile);
        asked = Run("connect Claude Code --json");
        Equal((0, "{\"formatVersion\":1,\"name\":\"Claude Code\",\"done\":true,\"note\":\"KillerMCP was added to Claude Code. Restart Claude Code to use it.\"}"), (asked.Code, asked.Output));
        Equal(2, Run("connect --json").Code);

        // Setup takes the whole install back when register fails, and shows its warnings.
        File.Delete(settings["KILLERMCP_TEST_AI_APPS"]);
        string InCodex() => JsonNode.Parse(Run("status --json").Output)!["apps"]!.AsArray().Single(app => app!["name"]!.GetValue<string>() == "Codex")!["state"]!.GetValue<string>();
        foreach (var (command, state) in new[] { ("register", "connected"), ("unregister", "notConnected") })
        {
            // One file has a comment, which rewriting would lose, and the other isn't finished, so both are left to the user.
            var settingsFile = settings["KILLERMCP_TEST_CURSOR_CONFIG"];
            File.WriteAllText(settingsFile, command == "register" ? "{ /* mine */ }" : "{");
            var setup = Run($"{command} \"{Path.Combine(folder, "KillerMCP.exe")}\"");
            Equal((command, 0, state), (command, setup.Code, InCodex()));
            var warning = setup.Output.Split('\n').Single(line => line.StartsWith("Warning: Cursor", StringComparison.Ordinal));
            Equal(warning, warning.Contains(settingsFile, StringComparison.Ordinal) ? warning : "a warning that names " + settingsFile);
        }
    }

    private static (string Executable, string Home, Dictionary<string, string?> Environment) Computer(string root)
    {
        var home = Folder(root, "home");
        return (Host(root), home, new Dictionary<string, string?>
        {
            ["PATH"] = string.Empty, ["HOME"] = home, ["USERPROFILE"] = home, ["APPDATA"] = Path.Combine(root, "roaming"),
            ["LOCALAPPDATA"] = Path.Combine(root, "local"), ["ProgramFiles"] = Path.Combine(root, "program-files"),
        });
    }

    private static string Host(string root) => Path.Combine(root, OperatingSystem.IsWindows() ? "KillerMCP.exe" : "KillerMCP");
    private static string Folder(string root, string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
    private static string Install(string home, string folder, string file) => Path.Combine(Folder(home, folder), file);
    private static string State(string executable, IReadOnlyDictionary<string, string?> environment, string name) =>
        ClientConfiguration.Status(executable, environment).Single(app => app.Name == name).State;
    private static JsonNode? Entry(string path) => File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path))!["mcpServers"]?["killermcp"] : null;
    private static bool HasEntry(string path) => Entry(path) is not null;
    private static string Command(string path) => Entry(path)!["command"]!.GetValue<string>();

    private static void Equal<T>(T expected, T actual, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"ConnectionChecks line {line}: expected {expected}, got {actual}.");
    }

    private static void Throws<T, TOther>(Action action) where T : Exception where TOther : Exception
    {
        try { action(); }
        catch (Exception exception) when (exception is T or TOther) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
