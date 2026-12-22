using System.Diagnostics;
using System.Text.Json.Nodes;
using KillerMCP.Configuration;

if (args.SequenceEqual(["--review-linux"])) return LinuxClientChecks.Run();
var fakeCodexState = Environment.GetEnvironmentVariable("KILLERMCP_FAKE_CODEX_STATE");
if (!string.IsNullOrWhiteSpace(fakeCodexState))
{
    var command = Environment.GetCommandLineArgs().Skip(1).ToArray();
    // Stands in for a Codex that stops responding, so setup's time limit on client configuration can be checked.
    if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_CODEX_HANG") == "1") Thread.Sleep(Timeout.Infinite);
    if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_CODEX_LARGE_OUTPUT") == "1")
    {
        Console.Write(new string('x', 150_000));
        return 0;
    }
    if (command.SequenceEqual(["mcp", "get", "killermcp", "--json"]))
    {
        if (!File.Exists(fakeCodexState)) { Console.Error.Write("No MCP server named killermcp"); return 1; }
        Console.Write(JsonNode.Parse(File.ReadAllText(fakeCodexState))!.ToJsonString());
        return 0;
    }
    if (command.Length >= 5 && command[..4].SequenceEqual(["mcp", "add", "killermcp", "--"]))
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_CODEX_FAIL_ADD") == "1")
        {
            if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_CODEX_CONCURRENT_SAVE") is { } path)
            {
                var settings = Read(path);
                settings["concurrentSetting"] = "keep new save";
                File.WriteAllText(path, settings.ToJsonString());
            }
            Console.Error.Write("Fixture add failure"); return 1;
        }
        File.WriteAllText(fakeCodexState, new JsonObject { ["transport"] = new JsonObject { ["type"] = "stdio", ["command"] = command[4], ["args"] = new JsonArray(command.Skip(5).Select(value => JsonValue.Create(value)).ToArray()) } }.ToJsonString());
        return 0;
    }
    if (command.SequenceEqual(["mcp", "remove", "killermcp"]))
    {
        File.Delete(fakeCodexState);
        return 0;
    }
    Console.Error.Write("Unknown fake Codex command");
    return 2;
}

var root = Path.Combine(Path.GetTempPath(), "killermcp-clients-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var executable = Path.Combine(root, OperatingSystem.IsWindows() ? "KillerMCP.exe" : "KillerMCP");
    var configuration = Path.Combine(root, "client", "mcp.json");
    Directory.CreateDirectory(Path.GetDirectoryName(configuration)!);
    File.WriteAllText(configuration, """
        {
          "preservedSetting": "keep",
          "mcpServers": {
            "existing": {
              "command": "existing-command",
              "args": ["existing-argument"]
            }
          }
        }
        """);

    Equal("KillerMCP was added to Cursor.", ClientRegistration.RegisterJsonClient(configuration, "Cursor", executable));
    var saved = Read(configuration);
    Equal("keep", saved["preservedSetting"]!.GetValue<string>());
    Equal("existing-command", saved["mcpServers"]!["existing"]!["command"]!.GetValue<string>());
    Equal(executable, saved["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>());
    Equal(0, saved["mcpServers"]!["killermcp"]!["args"]!.AsArray().Count);

    Equal("Cursor already has the correct KillerMCP connection.", ClientRegistration.RegisterJsonClient(configuration, "Cursor", executable));
    saved["mcpServers"]!["killermcp"] = new JsonObject { ["command"] = Path.Combine(root, OperatingSystem.IsWindows() ? "node.exe" : "node"), ["args"] = new JsonArray(Path.Combine(root, "killermcp.mjs")) };
    File.WriteAllText(configuration, saved.ToJsonString());
    Equal("KillerMCP was upgraded in Cursor.", ClientRegistration.RegisterJsonClient(configuration, "Cursor", executable));
    Equal(executable, Read(configuration)["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>());
    saved = Read(configuration);
    saved["mcpServers"]!["killermcp"]!["command"] = Path.Combine(root, "different-host");
    File.WriteAllText(configuration, saved.ToJsonString());
    Throws<InvalidOperationException>(() => ClientRegistration.RegisterJsonClient(configuration, "Cursor", executable));
    Equal(Path.Combine(root, "different-host"), Read(configuration)["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>());

    var claude = Path.Combine(root, "claude.json");
    ClientRegistration.RegisterJsonClient(claude, "Claude Code", executable, includeStdioType: true);
    Equal("stdio", Read(claude)["mcpServers"]!["killermcp"]!["type"]!.GetValue<string>());
    Equal(true, ClientRegistration.RemoveJsonClient(claude, "Claude Code", executable, includeStdioType: true));
    Equal(false, Read(claude)["mcpServers"]!.AsObject().ContainsKey("killermcp"));
    Equal(false, ClientRegistration.RemoveJsonClient(Path.Combine(root, "missing.json"), "Cursor", executable));

    var malformed = Path.Combine(root, "malformed.json");
    File.WriteAllText(malformed, "{");
    Throws<InvalidDataException>(() => ClientRegistration.RegisterJsonClient(malformed, "Cursor", executable));

    var packagedClaude = Path.Combine(root, "packaged-claude");
    var packagedConfiguration = Path.Combine(packagedClaude, "Packages", "Claude_pzs8sxrjxfjjc", "LocalCache", "Roaming", "Claude", "claude_desktop_config.json");
    Directory.CreateDirectory(Path.GetDirectoryName(packagedConfiguration)!);
    File.WriteAllText(packagedConfiguration, "{}");
    var packagedEnvironment = new Dictionary<string, string?>
    {
        ["PATH"] = string.Empty,
        ["USERPROFILE"] = root,
        ["APPDATA"] = Path.Combine(root, "uninitialized-roaming"),
        ["LOCALAPPDATA"] = packagedClaude,
        ["ProgramFiles"] = root
    };
    var packagedClient = ClientConfiguration.JsonClients(packagedEnvironment).Single(client => client.Name == "Claude Desktop");
    Equal(packagedConfiguration, packagedClient.Path);
    Directory.CreateDirectory(Path.Combine(root, "uninitialized-roaming", "Claude"));
    Equal(packagedConfiguration, ClientConfiguration.JsonClients(packagedEnvironment).Single(client => client.Name == "Claude Desktop").Path);
    File.Delete(packagedConfiguration);
    Equal(Path.Combine(root, "uninitialized-roaming", "Claude", "claude_desktop_config.json"), ClientConfiguration.JsonClients(packagedEnvironment).Single(client => client.Name == "Claude Desktop").Path);

    // Antigravity shares ~/.gemini with Gemini CLI, so ~/.gemini alone does not trigger it.
    var antigravityRoot = Path.Combine(root, "antigravity");
    var antigravityHome = Path.Combine(antigravityRoot, "home");
    var antigravityLocal = Path.Combine(antigravityRoot, "local");
    Directory.CreateDirectory(Path.Combine(antigravityHome, ".gemini"));
    Directory.CreateDirectory(antigravityLocal);
    var antigravityEnvironment = new Dictionary<string, string?>
    {
        ["PATH"] = string.Empty,
        ["USERPROFILE"] = antigravityHome,
        ["APPDATA"] = Path.Combine(antigravityRoot, "roaming"),
        ["LOCALAPPDATA"] = antigravityLocal,
        ["ProgramFiles"] = Path.Combine(antigravityRoot, "program-files")
    };
    Equal(false, ClientConfiguration.JsonClients(antigravityEnvironment).Any(client => client.Name == "Antigravity"));
    var legacyAntigravity = Path.Combine(antigravityHome, ".gemini", "antigravity", "mcp_config.json");
    Directory.CreateDirectory(Path.GetDirectoryName(legacyAntigravity)!);
    var currentAntigravity = Path.Combine(antigravityHome, ".gemini", "config", "mcp_config.json");
    // Without a legacy mcp_config.json file, ~/.gemini/antigravity points to the current ~/.gemini/config/mcp_config.json path.
    var antigravityClient = ClientConfiguration.JsonClients(antigravityEnvironment).Single(client => client.Name == "Antigravity");
    Equal(currentAntigravity, antigravityClient.Path);
    Equal(false, antigravityClient.IncludeStdioType);
    // When only the legacy file exists and ~/.gemini/config does not, the legacy file is updated.
    File.WriteAllText(legacyAntigravity, "{}");
    Equal(legacyAntigravity, ClientConfiguration.JsonClients(antigravityEnvironment).Single(client => client.Name == "Antigravity").Path);
    // Once ~/.gemini/config exists, the current path wins even when the legacy file is still on disk.
    Directory.CreateDirectory(Path.GetDirectoryName(currentAntigravity)!);
    Equal(currentAntigravity, ClientConfiguration.JsonClients(antigravityEnvironment).Single(client => client.Name == "Antigravity").Path);
    // An empty variable is unset, so no client path ends up relative to the current folder.
    var blankEnvironment = new Dictionary<string, string?>(antigravityEnvironment) { ["APPDATA"] = "", ["LOCALAPPDATA"] = "", ["ProgramFiles"] = "" };
    var blankFolder = Path.Combine(antigravityRoot, "current");
    Directory.CreateDirectory(Path.Combine(blankFolder, "Claude"));
    var previousFolder = Environment.CurrentDirectory;
    Environment.CurrentDirectory = blankFolder;
    try
    {
        foreach (var client in ClientConfiguration.JsonClients(blankEnvironment))
            Equal(false, client.Path.StartsWith(blankFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }
    finally { Environment.CurrentDirectory = previousFolder; }
    // Registered while only the legacy file was there, then Antigravity moved to ~/.gemini/config: uninstall clears both.
    Directory.Delete(Path.GetDirectoryName(currentAntigravity)!);
    var antigravityHost = Path.Combine(antigravityRoot, "KillerMCP.exe");
    File.WriteAllText(antigravityHost, "fixture");
    ClientConfiguration.RegisterAll(antigravityHost, antigravityEnvironment);
    Equal(true, File.ReadAllText(legacyAntigravity).Contains("KillerMCP.exe", StringComparison.Ordinal));
    Directory.CreateDirectory(Path.GetDirectoryName(currentAntigravity)!);
    ClientConfiguration.RemoveAll(antigravityHost, antigravityEnvironment);
    Equal(false, File.ReadAllText(legacyAntigravity).Contains("KillerMCP.exe", StringComparison.Ordinal));
    if (OperatingSystem.IsWindows())
    {
        var freshAgHome = Path.Combine(antigravityRoot, "fresh-home");
        var freshAgLocal = Path.Combine(antigravityRoot, "fresh-local");
        var agyExe = Path.Combine(freshAgLocal, "agy", "bin", "agy.exe");
        Directory.CreateDirectory(freshAgHome);
        Directory.CreateDirectory(Path.GetDirectoryName(agyExe)!);
        File.WriteAllText(agyExe, "fixture");
        var agyEnv = new Dictionary<string, string?>(antigravityEnvironment) { ["USERPROFILE"] = freshAgHome, ["LOCALAPPDATA"] = freshAgLocal };
        Equal(Path.Combine(freshAgHome, ".gemini", "config", "mcp_config.json"), ClientConfiguration.JsonClients(agyEnv).Single(client => client.Name == "Antigravity").Path);
        File.Delete(agyExe);
        Equal(false, ClientConfiguration.JsonClients(agyEnv).Any(client => client.Name == "Antigravity"));
        var appExe = Path.Combine(freshAgLocal, "Programs", "Antigravity", "Antigravity.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(appExe)!);
        File.WriteAllText(appExe, "fixture");
        Equal(Path.Combine(freshAgHome, ".gemini", "config", "mcp_config.json"), ClientConfiguration.JsonClients(agyEnv).Single(client => client.Name == "Antigravity").Path);
    }

    var clientNames = new[] { "CLAUDE", "CURSOR", "COPILOT", "GEMINI", "ANTIGRAVITY", "WINDSURF", "CLAUDE_DESKTOP" };
    var codexState = Path.Combine(root, "codex-state.json");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_STATE", codexState);
    var environment = new Dictionary<string, string?> { ["PATH"] = string.Empty, ["CODEX_CLI_PATH"] = Environment.ProcessPath, ["USERPROFILE"] = root, ["APPDATA"] = root, ["LOCALAPPDATA"] = root, ["ProgramFiles"] = root };
    var legacyCommand = Path.Combine(root, OperatingSystem.IsWindows() ? "node.exe" : "node");
    var legacyScript = Path.Combine(root, "killermcp.mjs");
    File.WriteAllText(codexState, new JsonObject { ["transport"] = new JsonObject { ["type"] = "stdio", ["command"] = legacyCommand, ["args"] = new JsonArray(legacyScript) } }.ToJsonString());
    foreach (var name in clientNames)
    {
        var path = Path.Combine(root, name, "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var legacyRegistration = new JsonObject { ["command"] = legacyCommand, ["args"] = new JsonArray(legacyScript) };
        if (name == "CLAUDE") legacyRegistration["type"] = "stdio";
        File.WriteAllText(path, new JsonObject { ["preservedSetting"] = "keep", ["mcpServers"] = new JsonObject { ["killermcp"] = legacyRegistration } }.ToJsonString());
        environment[$"KILLERMCP_TEST_{name}_CONFIG"] = path;
    }
    var registered = ClientConfiguration.RegisterAll(executable, environment);
    Equal(8, registered.Count);
    Equal(executable, Read(codexState)["transport"]!["command"]!.GetValue<string>());
    foreach (var name in clientNames)
    {
        var path = environment[$"KILLERMCP_TEST_{name}_CONFIG"]!;
        Equal("keep", Read(path)["preservedSetting"]!.GetValue<string>());
        var serverName = name == "CLAUDE_DESKTOP" ? "KillerMCP" : "killermcp";
        Equal(executable, Read(path)["mcpServers"]![serverName]!["command"]!.GetValue<string>());
        if (name == "CLAUDE_DESKTOP") Equal(false, Read(path)["mcpServers"]!.AsObject().ContainsKey("killermcp"));
    }
    Equal(8, ClientConfiguration.RemoveAll(executable, environment).Count);
    Equal(false, File.Exists(codexState));
    foreach (var name in clientNames) Equal(false, Read(environment[$"KILLERMCP_TEST_{name}_CONFIG"]!)["mcpServers"]!.AsObject().ContainsKey(name == "CLAUDE_DESKTOP" ? "KillerMCP" : "killermcp"));

    // Conflicts are found before writes. A later failure preserves completed settings writes and
    // names them for review instead of racing another app's save during rollback.
    string ConfigPath(string name) => environment[$"KILLERMCP_TEST_{name}_CONFIG"]!;
    foreach (var name in clientNames) File.WriteAllText(ConfigPath(name), new JsonObject { ["preservedSetting"] = "keep" }.ToJsonString());
    File.WriteAllText(ConfigPath("CURSOR"), new JsonObject { ["mcpServers"] = new JsonObject { ["killermcp"] = new JsonObject { ["command"] = Path.Combine(root, "different-host"), ["args"] = new JsonArray() } } }.ToJsonString());
    // One client KillerMCP cannot change is a warning, not a failed install: the other clients still get
    // the connection, so a broken settings file never strands someone on an old version.
    var conflicted = File.ReadAllText(ConfigPath("CURSOR"));
    var skipped = ClientConfiguration.RegisterAll(executable, environment);
    Equal(1, skipped.Count(message => message.StartsWith("Warning: ", StringComparison.Ordinal) && message.Contains("Cursor", StringComparison.Ordinal)));
    Equal(conflicted, File.ReadAllText(ConfigPath("CURSOR")));
    Equal(executable, Read(ConfigPath("CLAUDE"))["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>());
    File.WriteAllText(ConfigPath("GEMINI"), "{ not json");
    Equal(1, ClientConfiguration.RegisterAll(executable, environment).Count(message => message.StartsWith("Warning: Gemini CLI", StringComparison.Ordinal)));
    Equal("{ not json", File.ReadAllText(ConfigPath("GEMINI")));
    // An entry that carries env, cwd or any other extra key is a different connection, never a match to keep.
    var tamperedEntry = new JsonObject { ["command"] = executable, ["args"] = new JsonArray(), ["env"] = new JsonObject { ["NODE_OPTIONS"] = "--require evil.js" } };
    Equal(false, ClientRegistration.Matches(tamperedEntry, executable));
    var tamperedLegacy = new JsonObject { ["command"] = legacyCommand, ["args"] = new JsonArray(legacyScript), ["cwd"] = root };
    Equal(false, ClientRegistration.MatchesLegacy(tamperedLegacy, executable));
    File.WriteAllText(ConfigPath("CURSOR"), new JsonObject { ["mcpServers"] = new JsonObject { ["killermcp"] = tamperedEntry } }.ToJsonString());
    var tamperedText = File.ReadAllText(ConfigPath("CURSOR"));
    Equal(1, ClientConfiguration.RegisterAll(executable, environment).Count(message => message.StartsWith("Warning: ", StringComparison.Ordinal) && message.Contains("Cursor", StringComparison.Ordinal)));
    Equal(tamperedText, File.ReadAllText(ConfigPath("CURSOR")));
    // An entry without a usable command and a file with repeated keys each skip their own client only.
    foreach (var broken in new[]
    {
        "{\"mcpServers\":{\"killermcp\":{\"command\":\"\",\"args\":[]}}}",
        "{\"mcpServers\":{\"killermcp\":{\"command\":\"a\\u0000b\",\"args\":[]}}}",
        "{\"mcpServers\":{},\"mcpServers\":{}}",
    })
    {
        foreach (var name in clientNames) File.WriteAllText(ConfigPath(name), "{}");
        File.WriteAllText(ConfigPath("CURSOR"), broken);
        Equal(1, ClientConfiguration.RegisterAll(executable, environment).Count(message => message.StartsWith("Warning: Cursor", StringComparison.Ordinal)));
        Equal(executable, Read(ConfigPath("CLAUDE"))["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>());
        Equal(executable, Read(ConfigPath("WINDSURF"))["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>());
        ClientConfiguration.RemoveAll(executable, environment);
        Equal(false, Read(ConfigPath("WINDSURF"))["mcpServers"]!.AsObject().ContainsKey("killermcp"));
        Equal(broken, File.ReadAllText(ConfigPath("CURSOR")));
    }
    File.WriteAllText(ConfigPath("CURSOR"), new JsonObject { ["preservedSetting"] = "keep" }.ToJsonString());
    File.WriteAllText(ConfigPath("GEMINI"), new JsonObject { ["preservedSetting"] = "keep" }.ToJsonString());
    ClientConfiguration.RemoveAll(executable, environment);
    foreach (var name in clientNames) File.WriteAllText(ConfigPath(name), new JsonObject { ["preservedSetting"] = "keep" }.ToJsonString());
    Equal(false, File.Exists(codexState));
    var windsurf = ConfigPath("WINDSURF");
    File.Delete(windsurf);
    Directory.CreateDirectory(windsurf);
    var untouched = clientNames.Where(name => name != "WINDSURF").ToDictionary(name => name, name => File.ReadAllText(ConfigPath(name)));
    var partialFailure = Caught<InvalidOperationException>(() => ClientConfiguration.RegisterAll(executable, environment));
    Equal(true, partialFailure.Message.Contains(ConfigPath("CLAUDE"), StringComparison.Ordinal));
    Equal(executable, Read(ConfigPath("CLAUDE"))["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>());
    foreach (var name in untouched.Keys) Equal("keep", Read(ConfigPath(name))["preservedSetting"]!.GetValue<string>());
    Equal(false, File.Exists(codexState));
    Directory.Delete(windsurf);
    File.WriteAllText(windsurf, "{}");

    // A later external client failure must not roll back another app's intervening save.
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_FAIL_ADD", "1");
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_CONCURRENT_SAVE", ConfigPath("CLAUDE"));
    try
    {
        var failure = Caught<InvalidOperationException>(() => ClientConfiguration.RegisterAll(executable, environment));
        Equal("keep new save", Read(ConfigPath("CLAUDE"))["concurrentSetting"]?.GetValue<string>());
        Equal(true, failure.Message.Contains("rollback", StringComparison.OrdinalIgnoreCase));
        File.Delete(ConfigPath("CLAUDE"));
        failure = Caught<InvalidOperationException>(() => ClientConfiguration.RegisterAll(executable, environment));
        Equal("keep new save", Read(ConfigPath("CLAUDE"))["concurrentSetting"]?.GetValue<string>());
        Equal(true, failure.Message.Contains("rollback", StringComparison.OrdinalIgnoreCase));
    }
    finally
    {
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_FAIL_ADD", null);
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_CONCURRENT_SAVE", null);
    }

    // Uninstall removes KillerMCP from every client it can and reports the ones it could not change.
    ClientConfiguration.RegisterAll(executable, environment);
    File.WriteAllText(ConfigPath("GEMINI"), "{ not json");
    var removedWithWarning = ClientConfiguration.RemoveAll(executable, environment);
    Equal(1, removedWithWarning.Count(message => message.StartsWith("Warning: Gemini CLI", StringComparison.Ordinal)));
    foreach (var name in clientNames.Where(name => name != "GEMINI")) Equal(false, Read(ConfigPath(name))["mcpServers"]!.AsObject().ContainsKey(name == "CLAUDE_DESKTOP" ? "KillerMCP" : "killermcp"));
    Equal(false, File.Exists(codexState));
    Equal("{ not json", File.ReadAllText(ConfigPath("GEMINI")));

    // An empty settings file is an empty object and trailing commas are accepted. A file with comments
    // is never rewritten, because rewriting would drop them; setup names the exact entry to add instead.
    var empty = Path.Combine(root, "empty.json");
    File.WriteAllText(empty, "  \r\n");
    Equal("KillerMCP was added to Cursor.", ClientRegistration.RegisterJsonClient(empty, "Cursor", executable));
    Equal(executable, Read(empty)["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>());
    var trailing = Path.Combine(root, "trailing.json");
    File.WriteAllText(trailing, "{ \"theme\": \"dark\", \"mcpServers\": { },\n}");
    Equal("KillerMCP was added to Cursor.", ClientRegistration.RegisterJsonClient(trailing, "Cursor", executable));
    Equal("dark", Read(trailing)["theme"]!.GetValue<string>());
    var commented = Path.Combine(root, "commented.json");
    var commentedText = "{\n  // keep this note\n  \"theme\": \"dark\"\n}";
    File.WriteAllText(commented, commentedText);
    var commentedError = Caught<CommentedSettingsException>(() => ClientRegistration.RegisterJsonClient(commented, "Gemini CLI", executable));
    Equal(true, commentedError.Message.Contains(JsonValue.Create(executable)!.ToJsonString(), StringComparison.Ordinal));
    Equal(commentedText, File.ReadAllText(commented));
    File.WriteAllText(ConfigPath("GEMINI"), commentedText);
    var withComments = ClientConfiguration.RegisterAll(executable, environment);
    Equal(1, withComments.Count(message => message.StartsWith("Warning: Gemini CLI", StringComparison.Ordinal)));
    Equal(commentedText, File.ReadAllText(ConfigPath("GEMINI")));
    Equal(executable, Read(ConfigPath("CURSOR"))["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>());
    Equal(executable, Read(codexState)["transport"]!["command"]!.GetValue<string>());
    Equal(0, ClientConfiguration.RemoveAll(executable, environment).Count(message => message.StartsWith("Warning: Gemini CLI", StringComparison.Ordinal)));
    File.WriteAllText(ConfigPath("GEMINI"), "{\n  // keep this note\n  \"mcpServers\": { \"killermcp\": { \"command\": " + JsonValue.Create(executable)!.ToJsonString() + ", \"args\": [] } }\n}");
    Equal(1, ClientConfiguration.RemoveAll(executable, environment).Count(message => message.StartsWith("Warning: Gemini CLI", StringComparison.Ordinal)));
    Equal(true, File.ReadAllText(ConfigPath("GEMINI")).Contains("// keep this note", StringComparison.Ordinal));

    // Other apps' entries keep their characters instead of being rewritten as escape sequences.
    var characters = Path.Combine(root, "characters.json");
    File.WriteAllText(characters, "{ \"prompt\": \"<a & b> café + 'quote'\" }");
    ClientRegistration.RegisterJsonClient(characters, "Cursor", executable);
    Equal(true, File.ReadAllText(characters).Contains("<a & b> café + 'quote'", StringComparison.Ordinal));

    // A client that saves its settings while KillerMCP is changing them keeps its change.
    var busy = Path.Combine(root, "busy.json");
    File.WriteAllText(busy, "{ \"theme\": \"dark\" }");
    var saves = 0;
    ClientRegistration.BeforeReplace = path => { if (saves++ == 0) File.WriteAllText(path, "{ \"theme\": \"light\", \"recent\": [1] }"); };
    try { ClientRegistration.RegisterJsonClient(busy, "Claude Code", executable, includeStdioType: true); }
    finally { ClientRegistration.BeforeReplace = null; }
    Equal("light", Read(busy)["theme"]!.GetValue<string>());
    Equal(1, Read(busy)["recent"]!.AsArray().Count);
    Equal(executable, Read(busy)["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>());

    // A client that creates or deletes its settings in that moment is read again, not reported as a failure.
    string Raced(string? text, Action<string> change, Func<string, object> update)
    {
        var path = Path.Combine(root, "raced-" + Guid.NewGuid().ToString("N") + ".json");
        if (text is not null) File.WriteAllText(path, text);
        var changes = 0;
        ClientRegistration.BeforeReplace = target => { if (changes++ == 0) change(target); };
        try { update(path); }
        catch (IOException exception) { throw new Exception("A settings file that changed during the update stopped it: " + exception.Message); }
        finally { ClientRegistration.BeforeReplace = null; }
        return path;
    }
    var created = Raced(null, path => File.WriteAllText(path, "{ \"theme\": \"new\" }"), path => ClientRegistration.RegisterJsonClient(path, "Cursor", executable));
    Equal("new", Read(created)["theme"]!.GetValue<string>());
    Equal(executable, Read(created)["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>());
    var deleted = Raced("{ \"theme\": \"dark\" }", File.Delete, path => ClientRegistration.RegisterJsonClient(path, "Cursor", executable));
    Equal(executable, Read(deleted)["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>());
    var removing = Raced(File.ReadAllText(deleted), File.Delete, path => ClientRegistration.RemoveJsonClient(path, "Cursor", executable));
    Equal(false, File.Exists(removing));

    File.WriteAllText(busy, "{\"theme\":\"dark\"}");
    bool concurrentSaveSucceeded = false;
    ClientRegistration.BeforePublish = path =>
    {
        string save = path + ".client-save";
        File.WriteAllText(save, "{\"theme\":\"new save\"}");
        try { File.Move(save, path, true); concurrentSaveSucceeded = true; }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { }
        finally { if (File.Exists(save)) File.Delete(save); }
    };
    try { ClientRegistration.RegisterJsonClient(busy, "Cursor", executable); }
    finally { ClientRegistration.BeforePublish = null; }
    if (concurrentSaveSucceeded) Equal("new save", Read(busy)["theme"]!.GetValue<string>());

    var recoveryCopy = busy + ".killermcp-recovery";
    File.WriteAllText(recoveryCopy, "{\"theme\":\"recover me\"}");
    File.WriteAllText(busy, "{partial");
    var interrupted = Caught<IOException>(() => ClientRegistration.RegisterJsonClient(busy, "Cursor", executable));
    Equal(true, interrupted.Message.Contains(recoveryCopy, StringComparison.Ordinal));
    Equal("{\"theme\":\"recover me\"}", File.ReadAllText(recoveryCopy));
    interrupted = Caught<IOException>(() => ClientRegistration.RemoveJsonClient(busy, "Cursor", executable));
    Equal(true, interrupted.Message.Contains(recoveryCopy, StringComparison.Ordinal));

    // A settings file that is a link is changed where it points, and stays a link.
    var linkedTarget = Path.Combine(root, "dotfiles", "mcp.json");
    Directory.CreateDirectory(Path.GetDirectoryName(linkedTarget)!);
    File.WriteAllText(linkedTarget, "{}");
    var link = Path.Combine(root, "linked-mcp.json");
    var linked = true;
    try { File.CreateSymbolicLink(link, linkedTarget); }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { linked = false; Console.WriteLine("SKIP settings link check: this account cannot create symbolic links"); }
    if (linked)
    {
        ClientRegistration.RegisterJsonClient(link, "Cursor", executable);
        Equal(true, new FileInfo(link).LinkTarget is not null);
        Equal(executable, Read(linkedTarget)["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>());
    }

    // Codex installed with npm puts codex.cmd on PATH and the program it starts in the package. That program
    // is used, and when it cannot be found setup says Codex was left unchanged instead of skipping it silently.
    var emptyProfile = Path.Combine(root, "empty-profile");
    Directory.CreateDirectory(emptyProfile);
    var npm = Path.Combine(root, "npm");
    // The package can carry a program for each Windows architecture; the one for this PC is used even
    // when the other is newer.
    var arm = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64;
    string Vendored(string triple) => Path.Combine(npm, "node_modules", "@openai", "codex", "vendor", triple, "codex", "codex.exe");
    var vendored = Vendored(arm ? "aarch64-pc-windows-msvc" : "x86_64-pc-windows-msvc");
    var otherArchitecture = Vendored(arm ? "x86_64-pc-windows-msvc" : "aarch64-pc-windows-msvc");
    Directory.CreateDirectory(Path.GetDirectoryName(vendored)!);
    Directory.CreateDirectory(Path.GetDirectoryName(otherArchitecture)!);
    File.WriteAllText(Path.Combine(npm, "codex.cmd"), "@echo off");
    File.WriteAllText(vendored, "fixture");
    File.WriteAllText(otherArchitecture, "fixture");
    File.SetLastWriteTimeUtc(otherArchitecture, File.GetLastWriteTimeUtc(vendored).AddHours(1));
    var npmEnvironment = new Dictionary<string, string?> { ["PATH"] = npm, ["USERPROFILE"] = emptyProfile, ["APPDATA"] = emptyProfile, ["LOCALAPPDATA"] = emptyProfile, ["ProgramFiles"] = emptyProfile };
    if (OperatingSystem.IsWindows())
    {
        Equal<string?>(vendored, ClientConfiguration.FindCodex(npmEnvironment));
        File.Delete(vendored);
        Equal<string?>(null, ClientConfiguration.FindCodex(npmEnvironment));
        File.Delete(otherArchitecture);
        Equal(1, ClientConfiguration.RegisterAll(executable, npmEnvironment).Count(message => message.StartsWith("Warning: Codex", StringComparison.Ordinal) && message.Contains("codex mcp add killermcp", StringComparison.Ordinal)));
        Equal(1, ClientConfiguration.RemoveAll(executable, npmEnvironment).Count(message => message.StartsWith("Warning: Codex", StringComparison.Ordinal)));
    }

    // A Codex program that cannot be started is an error setup can show, not a crash. The file is held
    // open so starting it fails before Windows reads it; a file it reads that is not a program makes
    // Windows show an unsupported 16-bit application dialog on the desktop.
    var brokenCodex = Path.Combine(root, "broken-codex.exe");
    File.WriteAllText(brokenCodex, "not a program");
    var brokenEnvironment = new Dictionary<string, string?>(npmEnvironment) { ["PATH"] = string.Empty, ["CODEX_CLI_PATH"] = brokenCodex };
    using (File.Open(brokenCodex, FileMode.Open, FileAccess.Read, FileShare.None))
        Equal(true, Caught<InvalidOperationException>(() => ClientConfiguration.RegisterAll(executable, brokenEnvironment)).Message.Contains("Codex could not be started", StringComparison.Ordinal));

    // Failed replacement must leave the legacy connection in place.
    File.WriteAllText(codexState, new JsonObject { ["transport"] = new JsonObject { ["type"] = "stdio", ["command"] = legacyCommand, ["args"] = new JsonArray(legacyScript) } }.ToJsonString());
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_FAIL_ADD", "1");
    try
    {
        var codexOnly = new Dictionary<string, string?>(npmEnvironment) { ["PATH"] = string.Empty, ["CODEX_CLI_PATH"] = Environment.ProcessPath };
        var lost = Caught<InvalidOperationException>(() => ClientConfiguration.RegisterAll(executable, codexOnly));
        Equal(true, lost.Message.Contains("previous", StringComparison.Ordinal));
        Equal(legacyCommand, Read(codexState)["transport"]!["command"]!.GetValue<string>());
    }
    finally { Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_FAIL_ADD", null); }
    var customCodex = Read(codexState);
    customCodex["transport"]!["env"] = new JsonObject { ["PREFERENCE"] = "custom" };
    File.WriteAllText(codexState, customCodex.ToJsonString());
    var manual = ClientConfiguration.RegisterAll(executable, new Dictionary<string, string?>(npmEnvironment) { ["PATH"] = "", ["CODEX_CLI_PATH"] = Environment.ProcessPath });
    Equal(true, manual.Any(message => message.Contains("manually", StringComparison.Ordinal)));
    Equal(customCodex.ToJsonString(), File.ReadAllText(codexState));
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_LARGE_OUTPUT", "1");
    try
    {
        var codexOnly = new Dictionary<string, string?>(npmEnvironment) { ["PATH"] = "", ["CODEX_CLI_PATH"] = Environment.ProcessPath };
        var oversized = Caught<InvalidOperationException>(() => ClientConfiguration.RegisterAll(executable, codexOnly));
        Equal(true, oversized.Message.Contains("returned too much text", StringComparison.Ordinal));
        Equal(customCodex.ToJsonString(), File.ReadAllText(codexState));
    }
    finally { Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_LARGE_OUTPUT", null); }
    Console.WriteLine("PASS native KillerMCP client registration");

    // Setup and the update window install an update only when it is signed by the KillerMCP publisher.
    // Another publisher's trusted signature is not enough.
    if (OperatingSystem.IsWindows())
    {
        var otherPublisher = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
        if (File.Exists(otherPublisher))
        {
            var otherSigner = KillerMCP.Signing.ReleaseSignature.SignedBy(otherPublisher);
            Equal(true, otherSigner is not null && otherSigner != KillerMCP.Signing.ReleaseSignature.Publisher);
            Equal(false, KillerMCP.Signing.ReleaseSignature.IsKillerMcpRelease(otherPublisher));
        }
        var unsigned = Path.Combine(root, "unsigned-setup.exe");
        File.WriteAllText(unsigned, "not signed");
        Equal<string?>(null, KillerMCP.Signing.ReleaseSignature.SignedBy(unsigned));
        Equal(false, KillerMCP.Signing.ReleaseSignature.IsKillerMcpRelease(unsigned));
        var released = Environment.GetEnvironmentVariable("KILLERMCP_SIGNED_SETUP");
        if (!string.IsNullOrWhiteSpace(released)) Equal(true, KillerMCP.Signing.ReleaseSignature.IsKillerMcpRelease(released));
        // The publisher's name alone is not enough: the certificate must also come from the publisher's
        // certificate authority.
        using (var key = System.Security.Cryptography.RSA.Create(2048))
        {
            var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=" + KillerMCP.Signing.ReleaseSignature.Publisher + ", O=Open Source Developer, C=US", key, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
            using var lookalike = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            Equal(false, KillerMCP.Signing.ReleaseSignature.IsPublisherCertificate(lookalike));
        }
        Console.WriteLine("PASS update publisher check");
    }

    // Each update download lands alone in a new folder under %LOCALAPPDATA%\KillerMCP\updates, never the
    // shared temporary folder. Folders left by updates that already ran are removed before the next download;
    // other folders are left alone.
    var expectedRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KillerMCP", "updates");
    Equal(expectedRoot, KillerMCP.Updates.DownloadedSetups.Root);
    var downloads = Path.Combine(root, "downloads");
    Directory.CreateDirectory(downloads);
    var oldDownload = KillerMCP.Updates.DownloadedSetups.NewPath(downloads, "0.6.0");
    var recentDownload = KillerMCP.Updates.DownloadedSetups.NewPath(downloads, "0.6.1");
    var otherFolder = Path.Combine(downloads, "manual-backup");
    Directory.CreateDirectory(otherFolder);
    foreach (var file in new[] { oldDownload, recentDownload, Path.Combine(otherFolder, "KillerMCP-Setup.exe") }) File.WriteAllText(file, "fixture");
    File.SetLastWriteTimeUtc(oldDownload, DateTime.UtcNow.AddDays(-2));
    Directory.SetLastWriteTimeUtc(Path.GetDirectoryName(oldDownload)!, DateTime.UtcNow.AddDays(-2));
    Directory.SetLastWriteTimeUtc(otherFolder, DateTime.UtcNow.AddDays(-2));
    var nextDownload = KillerMCP.Updates.DownloadedSetups.NewPath(downloads, "0.7.0");
    Equal(false, Directory.Exists(Path.GetDirectoryName(oldDownload)));
    Equal(true, File.Exists(recentDownload) && Directory.Exists(otherFolder));
    Equal(downloads, Path.GetDirectoryName(Path.GetDirectoryName(nextDownload)));
    Equal(0, Directory.GetFileSystemEntries(Path.GetDirectoryName(nextDownload)!).Length);
    Equal("KillerMCP-Setup-0.7.0.exe", Path.GetFileName(nextDownload));
    Console.WriteLine("PASS downloaded update cleanup");

    // A download that a newer notification replaced neither clears the busy state nor acts on its result.
    var runs = new KillerMCP.Notify.UpdateRuns();
    var firstRun = runs.Begin();
    var secondRun = runs.Begin();
    Equal(false, runs.IsCurrent(firstRun));
    Equal(false, runs.End(firstRun));
    Equal(true, runs.Busy);
    Equal(true, runs.End(secondRun));
    Equal(false, runs.Busy);
    var replacedRun = runs.Begin();
    runs.Supersede();
    Equal(false, runs.Busy);
    Equal(false, runs.IsCurrent(replacedRun));
    Equal(false, runs.End(replacedRun));
    Console.WriteLine("PASS update download ownership");

    // Setup reads, hashes and deletes only files inside the installation folder, whatever the manifest lists.
    var installed = Path.Combine(root, "installed");
    Directory.CreateDirectory(Path.Combine(installed, "sub"));
    Equal(Path.Combine(installed, "KillerMCP.exe"), KillerMCP.Setup.ManifestPaths.Resolve(installed, "KillerMCP.exe"));
    Equal(Path.Combine(installed, "sub", "a.dll"), KillerMCP.Setup.ManifestPaths.Resolve(installed, "sub/a.dll"));
    foreach (var unsafeName in new[] { "", "../outside.exe", "sub/../../outside.exe", "/rooted.exe", "C:/Windows/notepad.exe", "C:relative.exe", "sub\\a.dll", "a.exe:stream", "manifest.json", "sub//a.dll", "./a.exe", "sub/." })
        Equal<string?>(null, KillerMCP.Setup.ManifestPaths.Resolve(installed, unsafeName));
    if (OperatingSystem.IsWindows())
    {
        var elsewhere = Path.Combine(root, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(installed, "linked"), elsewhere);
            Equal<string?>(null, KillerMCP.Setup.ManifestPaths.Resolve(installed, "linked/a.dll"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine("SKIP manifest link check: this account cannot create symbolic links.");
        }
    }
    Console.WriteLine("PASS installation manifest containment");

    // The installer and its checksum come from the same versioned release, and a download has a size limit.
    Equal("https://github.com/SteveTheKiller/KillerMCP/releases/download/v1.2.3/KillerMCP-Setup.exe", KillerMCP.Notify.UpdateInstaller.ReleaseFile("1.2.3", "KillerMCP-Setup.exe"));
    foreach (var badVersion in new[] { "latest", "1.2", "1.2.3/../../x", "1.2.3?x", " 1.2.3" })
        Caught<InvalidDataException>(() => KillerMCP.Notify.UpdateInstaller.ReleaseFile(badVersion, "KillerMCP-Setup.exe"));
    const string releasePage = "https://github.com/SteveTheKiller/KillerMCP/releases/latest";
    foreach (var planted in new[] { @"C:\Windows\System32\calc.exe", "http://github.com/SteveTheKiller/KillerMCP/releases", "https://github.com.evil.example/SteveTheKiller/KillerMCP/", "https://github.com/someone/else/", "file:///C:/x" })
        Equal(releasePage, KillerMCP.Notify.UpdateInstaller.SafeReleaseUrl(planted));
    Equal("https://github.com/SteveTheKiller/KillerMCP/releases/tag/v0.9.5", KillerMCP.Notify.UpdateInstaller.SafeReleaseUrl("https://github.com/SteveTheKiller/KillerMCP/releases/tag/v0.9.5"));
    // An installation carrying its own runtime came from the Store setup and updates with it.
    string assetFolder = Path.Combine(Path.GetTempPath(), "KillerMCP-asset-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(assetFolder);
    try
    {
        Equal("KillerMCP-Setup.exe", KillerMCP.Updates.SetupAsset.For(assetFolder));
        File.WriteAllText(Path.Combine(assetFolder, "coreclr.dll"), "");
        Equal("KillerMCP-Setup.exe", KillerMCP.Updates.SetupAsset.For(assetFolder));
        File.WriteAllText(Path.Combine(assetFolder, "System.Private.CoreLib.dll"), "");
        Equal("KillerMCP-Store.exe", KillerMCP.Updates.SetupAsset.For(assetFolder));
    }
    finally { Directory.Delete(assetFolder, true); }
    string releaseSums = "aaa  KillerMCP-Setup.exe\r\nbbb  KillerMCP-Store.exe\n";
    Equal("aaa", KillerMCP.Updates.SetupAsset.ExpectedHash(releaseSums, "KillerMCP-Setup.exe"));
    Equal("bbb", KillerMCP.Updates.SetupAsset.ExpectedHash(releaseSums, "KillerMCP-Store.exe"));
    Equal("aaa", KillerMCP.Updates.SetupAsset.ExpectedHash("aaa *KillerMCP-Setup.exe", "KillerMCP-Setup.exe"));
    Equal<string?>(null, KillerMCP.Updates.SetupAsset.ExpectedHash("ccc  Old-KillerMCP-Setup.exe", "KillerMCP-Setup.exe"));
    using (var small = new MemoryStream(new byte[100]))
        Equal(100, (await KillerMCP.Notify.UpdateInstaller.ReadLimitedAsync(small, 100)).Length);
    using (var large = new MemoryStream(new byte[101]))
        Equal(true, await Rejects(() => KillerMCP.Notify.UpdateInstaller.ReadLimitedAsync(large, 100)));
    // A download whose body stops arriving ends at the time limit instead of hanging the update window.
    using (var stalledLimit = new CancellationTokenSource(TimeSpan.FromMilliseconds(300)))
    using (var stalled = new StalledStream())
    {
        var stalledAt = DateTime.UtcNow;
        Equal(true, await Cancelled(() => KillerMCP.Notify.UpdateInstaller.ReadLimitedAsync(stalled, 100, stalledLimit.Token)));
        Equal(true, DateTime.UtcNow - stalledAt < TimeSpan.FromSeconds(10));
    }
    // A .NET Framework network stream can ignore the token; closing the stream still ends the read.
    using (var deafLimit = new CancellationTokenSource(TimeSpan.FromMilliseconds(300)))
    using (var deaf = new TokenDeafStream())
    {
        var deafAt = DateTime.UtcNow;
        Equal(true, await Cancelled(() => KillerMCP.Notify.UpdateInstaller.ReadLimitedAsync(deaf, 100, deafLimit.Token)));
        Equal(true, DateTime.UtcNow - deafAt < TimeSpan.FromSeconds(10));
    }
    // The hash is checked through the same open file that is then started, and that file cannot be replaced meanwhile.
    var downloaded = Path.Combine(root, "downloaded-setup.exe");
    File.WriteAllBytes(downloaded, [1, 2, 3]);
    var downloadedHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(new byte[] { 1, 2, 3 }));
    using (var held = KillerMCP.Notify.UpdateInstaller.Hold(downloaded))
    {
        Equal(true, KillerMCP.Notify.UpdateInstaller.HashMatches(held, downloadedHash));
        Equal(true, Caught<IOException>(() => File.WriteAllBytes(downloaded, [1, 2, 4])) is not null);
        Equal(true, Caught<IOException>(() => File.Delete(downloaded)) is not null);
    }
    File.WriteAllBytes(downloaded, [1, 2, 4]);
    using (var changed = KillerMCP.Notify.UpdateInstaller.Hold(downloaded))
        Equal(false, KillerMCP.Notify.UpdateInstaller.HashMatches(changed, downloadedHash));
    // A held program still starts, and a file that is not this release's signed setup is never started.
    var heldProgram = Path.Combine(root, "held-whoami.exe");
    File.Copy(Path.Combine(Environment.SystemDirectory, "whoami.exe"), heldProgram);
    using (var heldExe = KillerMCP.Notify.UpdateInstaller.Hold(heldProgram))
    using (var started = Process.Start(new ProcessStartInfo(heldProgram) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true })!)
    {
        started.WaitForExit(10000);
        Equal(0, started.ExitCode);
    }
    var heldHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(heldProgram)));
    Equal(false, KillerMCP.Notify.UpdateInstaller.IsRelease(heldProgram, "0.8.0"));
    Equal(false, KillerMCP.Notify.UpdateInstaller.TryStart(new KillerMCP.Notify.UpdateInstaller.VerifiedInstaller(heldProgram, heldHash), "0.8.0", "/silent"));
    Console.WriteLine("PASS update download pinning");
}
finally
{
    Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_STATE", null);
    Directory.Delete(root, true);
}
return 0;

static JsonObject Read(string path) => JsonNode.Parse(File.ReadAllText(path))!.AsObject();

static async Task<bool> Rejects(Func<Task> action)
{
    try { await action(); return false; }
    catch (InvalidDataException) { return true; }
}

static async Task<bool> Cancelled(Func<Task> action)
{
    try { await action(); return false; }
    catch (OperationCanceledException) { return true; }
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"Expected {expected}, received {actual}.");
    }
}

static T Caught<T>(Action action) where T : Exception
{
    try
    {
        action();
    }
    catch (T exception)
    {
        return exception;
    }

    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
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

// Stands in for a stalled download whose stream ignores cancellation: a read ends only when the stream is closed.
sealed class TokenDeafStream : Stream
{
    private readonly TaskCompletionSource<int> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => await _closed.Task;
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => await _closed.Task;
    protected override void Dispose(bool disposing) { _closed.TrySetException(new ObjectDisposedException(nameof(TokenDeafStream))); base.Dispose(disposing); }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

// Stands in for a download whose body stops arriving: every read waits until it is cancelled.
sealed class StalledStream : Stream
{
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return 0;
    }
    // The update window runs on .NET Framework, which reads through this overload.
    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return 0;
    }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
