using System.Text.Json.Nodes;
using KillerFamily.AiApps;
using Connections = KillerFamily.AiApps.ClientConfiguration;

/// <summary>AiApps for a Killer app other than KillerMCP: one that starts with arguments, tells Codex a variable and how long to wait, and
/// was installed somewhere else before. A finished Codex can be given instead of the made-up one, and gets a settings folder of its own.</summary>
internal static class SharedEntryChecks
{
    internal const string Name = "killerother";

    private static readonly McpServerEntry Other = new(Name, "KillerOther")
    {
        Arguments = ["--mcp"],
        CodexEnvironment = new Dictionary<string, string> { ["KILLEROTHER_HOST"] = "codex" },
        CodexToolTimeoutSeconds = 660,
        IsOlder = (_, command, arguments) => Path.GetFileName(command) == "KillerOther.exe" && arguments.SequenceEqual(["--mcp"]),
    };

    internal static void Run(string root, string? codex = null)
    {
        var home = Directory.CreateDirectory(Path.Combine(root, "home")).FullName;
        var codexHome = Directory.CreateDirectory(Path.Combine(root, "codex")).FullName;
        string executable = Path.Combine(root, "new", "KillerOther.exe"), older = Path.Combine(root, "old", "KillerOther.exe");
        var environment = new Dictionary<string, string?>
        {
            ["PATH"] = string.Empty, ["HOME"] = home, ["USERPROFILE"] = home, ["APPDATA"] = Path.Combine(root, "roaming"),
            ["LOCALAPPDATA"] = Path.Combine(root, "local"), ["ProgramFiles"] = Path.Combine(root, "program-files"),
            ["CODEX_CLI_PATH"] = codex ?? Environment.ProcessPath, ["CODEX_HOME"] = codexHome,
        };
        string? previousHome = Environment.GetEnvironmentVariable("CODEX_HOME"), previousState = Environment.GetEnvironmentVariable("KILLERMCP_FAKE_CODEX_STATE");
        Environment.SetEnvironmentVariable("CODEX_HOME", codexHome);
        if (codex is null) Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_STATE", Path.Combine(root, "codex.json"));
        try
        {
            var apps = new Connections(Other);
            string State(string app) => apps.Status(executable, environment).Single(item => item.Name == app).State;

            // Beside KillerMCP in the same file, and neither touches the other one.
            var cursor = Path.Combine(Directory.CreateDirectory(Path.Combine(home, ".cursor")).FullName, "mcp.json");
            var killerMcp = new Connections(new McpServerEntry("killermcp", "KillerMCP"));
            killerMcp.Connect(older, "Cursor", environment);
            Equal("KillerOther was added to Cursor. Restart Cursor to use it.", apps.Connect(executable, "Cursor", environment));
            Equal("{\"command\":" + JsonValue.Create(executable)!.ToJsonString() + ",\"args\":[\"--mcp\"]}", Entry(cursor, Name)!.ToJsonString());
            Equal("connected", State("Cursor"));
            Equal("KillerOther was removed from Cursor. Restart Cursor to finish.", apps.Disconnect(executable, "Cursor", environment));
            Equal(true, Entry(cursor, Name) is null && Entry(cursor, "killermcp") is not null);
            // Each Killer app keeps its own choices.
            Equal(true, File.Exists(Path.Combine(home, ".killerother", "ai-apps.json")) && File.Exists(Path.Combine(home, ".killermcp", "ai-apps.json")));

            // The one at the old place is brought up to date, with the empty env an app can add. Other arguments are somebody else's.
            var claude = Path.Combine(home, ".claude.json");
            void Write(string command, string argument) => File.WriteAllText(claude, new JsonObject { ["mcpServers"] = new JsonObject
                { [Name] = new JsonObject { ["type"] = "stdio", ["command"] = command, ["args"] = new JsonArray(argument), ["env"] = new JsonObject() } } }.ToJsonString());
            Write(executable, "--mcp");
            Equal("connected", State("Claude Code"));
            Write(older, "--mcp");
            Equal("needsAttention", State("Claude Code"));
            Equal("KillerOther was upgraded in Claude Code. Restart Claude Code to use it.", apps.Connect(executable, "Claude Code", environment));
            Equal(executable, Entry(claude, Name)!["command"]!.GetValue<string>());
            Write(executable, "--else");
            Equal("needsAttention", State("Claude Code"));
            try { apps.Connect(executable, "Claude Code", environment); throw new InvalidOperationException("A different entry was replaced."); }
            catch (InvalidOperationException exception) when (exception.Message.Contains("different killerother", StringComparison.Ordinal)) { }

            var settings = Path.Combine(codexHome, "config.toml");
            foreach (var expected in new[] { "added to", "upgraded in" })
            {
                Equal($"KillerOther was {expected} Codex. Restart Codex to use it.", apps.Connect(executable, "Codex", environment));
                Equal("connected", State("Codex"));
                var text = File.ReadAllText(settings);
                Equal(2, text.Split("tool_timeout_sec = 660").Length);
                Equal(true, text.Contains("KILLEROTHER_HOST = \"codex\"", StringComparison.Ordinal));
                Equal("Codex already has the correct KillerOther connection.", apps.Connect(executable, "Codex", environment));
                // Next time it stands at the old place, with the settings it wrote itself.
                if (expected == "added to") Move(executable, older, codex, settings);
            }
            Equal("KillerOther was removed from Codex. Restart Codex to finish.", apps.Disconnect(executable, "Codex", environment));
            Equal("notConnected", State("Codex"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("CODEX_HOME", previousHome);
            Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CODEX_STATE", previousState);
        }
        Console.WriteLine("PASS: AI app connections of another Killer app" + (codex is null ? "." : ", with a real Codex."));
    }

    /// <summary>Puts the program's old place into Codex's settings, as if an older version had written them.</summary>
    private static void Move(string executable, string older, string? codex, string settings)
    {
        File.WriteAllText(settings, File.ReadAllText(settings).Replace(executable, older, StringComparison.Ordinal).Replace(executable.Replace("\\", "\\\\"), older.Replace("\\", "\\\\"), StringComparison.Ordinal));
        if (codex is not null) return;
        var state = Environment.GetEnvironmentVariable("KILLERMCP_FAKE_CODEX_STATE")!;
        var saved = JsonNode.Parse(File.ReadAllText(state))!;
        saved["transport"]!["command"] = older;
        File.WriteAllText(state, saved.ToJsonString());
    }

    /// <summary>What Codex does with its settings for this app, in the shape Codex 0.167 writes and prints.</summary>
    internal static int FakeCodex(string[] command, string state)
    {
        var settings = Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME")!, "config.toml");
        switch (command[1])
        {
            case "get" when !File.Exists(state):
                Console.Error.Write("No MCP server named " + Name);
                return 1;
            case "get":
                var saved = JsonNode.Parse(File.ReadAllText(state))!;
                if (File.ReadAllText(settings).Contains("tool_timeout_sec = 660", StringComparison.Ordinal)) saved["tool_timeout_sec"] = 660.0;
                Console.Write(saved.ToJsonString());
                return 0;
            case "add" when command[3] == "--env" && command[5] == "--":
                var variable = command[4].Split('=');
                File.WriteAllText(state, new JsonObject { ["name"] = Name, ["enabled"] = true, ["transport"] = new JsonObject { ["type"] = "stdio", ["command"] = command[6],
                    ["args"] = new JsonArray([.. command[7..].Select(argument => (JsonNode)argument)]), ["env"] = new JsonObject { [variable[0]] = variable[1] }, ["env_vars"] = new JsonArray(), ["cwd"] = null } }.ToJsonString());
                File.WriteAllText(settings, $"[mcp_servers.{Name}]\ncommand = '{command[6]}'\nargs = [\"--mcp\"]\n\n[mcp_servers.{Name}.env]\n{variable[0]} = \"{variable[1]}\"\n");
                return 0;
            case "remove":
                File.Delete(state);
                File.Delete(settings);
                return 0;
            default:
                Console.Error.Write("Unknown fake Codex command");
                return 2;
        }
    }

    private static JsonNode? Entry(string path, string name) => JsonNode.Parse(File.ReadAllText(path))!["mcpServers"]?[name];

    private static void Equal<T>(T expected, T actual, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"SharedEntryChecks line {line}: expected {expected}, got {actual}.");
    }
}
