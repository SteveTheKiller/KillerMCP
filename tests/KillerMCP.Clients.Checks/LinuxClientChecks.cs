using KillerMCP.Configuration;

// Client settings on Linux, in a home folder of its own that starts without ~/.config.
internal static class LinuxClientChecks
{
    public static int Run()
    {
        if (!OperatingSystem.IsLinux()) { Console.WriteLine("SKIP: the Linux client checks run on Linux."); return 0; }
        var root = Path.Combine(Path.GetTempPath(), "killermcp-linux-clients-" + Guid.NewGuid().ToString("N"));
        var home = Path.Combine(root, "home");
        var elsewhere = Path.Combine(root, "elsewhere");
        Directory.CreateDirectory(home);
        // Folders with a client's name in the current folder are not that client's settings.
        foreach (var name in new[] { "Claude", "Packages/Claude_x", "Cursor", "Antigravity" }) Directory.CreateDirectory(Path.Combine(elsewhere, name));
        foreach (var name in new[] { "Claude/Claude.exe", "Cursor/Cursor.exe", "Antigravity/Antigravity.exe" }) File.WriteAllText(Path.Combine(elsewhere, name), "x");
        foreach (string name in Environment.GetEnvironmentVariables().Keys)
            if (name.StartsWith("XDG_", StringComparison.Ordinal) || name.StartsWith("KILLERMCP_TEST_", StringComparison.Ordinal)) Environment.SetEnvironmentVariable(name, null);
        Environment.SetEnvironmentVariable("HOME", home);
        Environment.SetEnvironmentVariable("PATH", "/nonexistent");
        Environment.CurrentDirectory = elsewhere;
        var failures = new List<string>();
        try
        {
            // Linux variable names are case-sensitive, and many accounts set a proxy under both spellings.
            Environment.SetEnvironmentVariable("http_proxy", "http://127.0.0.1:9");
            Environment.SetEnvironmentVariable("HTTP_PROXY", "http://127.0.0.1:9");
            try { ClientConfiguration.JsonClients(); }
            catch (ArgumentException exception) { failures.Add("Two variables that differ only in case stopped setup: " + exception.Message); }
            Environment.SetEnvironmentVariable("http_proxy", null);
            SuppliedFolders(Path.Combine(root, "supplied"), elsewhere, failures);
            AntigravityPlaces(Path.Combine(root, "antigravity"), failures);
            foreach (var client in ClientConfiguration.JsonClients()) failures.Add($"{client.Name} was found at {client.Path} on a new account.");
            Directory.CreateDirectory(Path.Combine(home, ".config", "Claude"));
            var desktop = ClientConfiguration.JsonClients().SingleOrDefault(client => client.Name == "Claude Desktop");
            if (desktop?.Path != Path.Combine(home, ".config", "Claude", "claude_desktop_config.json")) failures.Add("Claude Desktop's settings are at " + desktop?.Path);

            // Claude Code's settings hold sign-in details, so no copy made while saving may be open to other accounts.
            var settings = Path.Combine(home, ".claude.json");
            File.WriteAllText(settings, """{"secret":"keep"}""");
            File.SetUnixFileMode(settings, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            var copies = 0;
            ClientRegistration.BeforePublish = target =>
            {
                if (!OperatingSystem.IsLinux() || target != settings) return;
                foreach (var file in Directory.GetFiles(home, ".claude.json*"))
                {
                    copies++;
                    if (File.GetUnixFileMode(file) != (UnixFileMode.UserRead | UnixFileMode.UserWrite)) failures.Add($"{Path.GetFileName(file)} was saved with mode {File.GetUnixFileMode(file)}.");
                }
            };
            ClientConfiguration.RegisterAll("/opt/KillerMCP/KillerMCP");
            ClientRegistration.BeforePublish = null;
            if (copies != 3) failures.Add($"Saving used {copies} files instead of 3.");
            var saved = File.ReadAllText(settings);
            if (!saved.Contains("\"keep\"", StringComparison.Ordinal) || !saved.Contains("/opt/KillerMCP/KillerMCP", StringComparison.Ordinal)) failures.Add("Claude Code's settings are " + saved);
            ClientConfiguration.RemoveAll("/opt/KillerMCP/KillerMCP");
            if (File.ReadAllText(settings).Contains("KillerMCP", StringComparison.Ordinal)) failures.Add("The connection was not removed.");

            // Antigravity uses ~/.gemini/config/mcp_config.json on Linux and is detected without triggering on ~/.gemini alone.
            Directory.CreateDirectory(Path.Combine(home, ".gemini"));
            if (ClientConfiguration.JsonClients().Any(client => client.Name == "Antigravity")) failures.Add("Antigravity was found from ~/.gemini alone.");
            Directory.CreateDirectory(Path.Combine(home, ".gemini", "antigravity"));
            var antigravity = ClientConfiguration.JsonClients().SingleOrDefault(client => client.Name == "Antigravity");
            var expectedAntigravity = Path.Combine(home, ".gemini", "config", "mcp_config.json");
            if (antigravity?.Path != expectedAntigravity) failures.Add("Antigravity's settings are at " + antigravity?.Path);
            ClientConfiguration.RegisterAll("/opt/KillerMCP/KillerMCP");
            if (!File.Exists(expectedAntigravity) || !File.ReadAllText(expectedAntigravity).Contains("/opt/KillerMCP/KillerMCP", StringComparison.Ordinal))
                failures.Add("Antigravity was not registered.");
            else if (File.GetUnixFileMode(expectedAntigravity) != (UnixFileMode.UserRead | UnixFileMode.UserWrite))
                failures.Add("Antigravity settings were saved with mode " + File.GetUnixFileMode(expectedAntigravity));
            ClientConfiguration.RemoveAll("/opt/KillerMCP/KillerMCP");
            if (File.Exists(expectedAntigravity) && File.ReadAllText(expectedAntigravity).Contains("KillerMCP", StringComparison.Ordinal))
                failures.Add("Antigravity's connection was not removed.");

            // A settings folder made for a client is closed to other accounts, and one that was there keeps its mode.
            var existing = Path.Combine(home, "existing");
            Directory.CreateDirectory(existing);
            const UnixFileMode Shared = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute;
            File.SetUnixFileMode(existing, Shared);
            ClientRegistration.RegisterJsonClient(Path.Combine(existing, "made", "nested", "mcp.json"), "Cursor", "/opt/KillerMCP/KillerMCP");
            foreach (var made in new[] { "made", "made/nested" })
                if (File.GetUnixFileMode(Path.Combine(existing, made)) != (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute))
                    failures.Add($"The new settings folder {made} has mode {File.GetUnixFileMode(Path.Combine(existing, made))}.");
            if (File.GetUnixFileMode(existing) != Shared) failures.Add("An existing folder's mode was changed to " + File.GetUnixFileMode(existing));
        }
        finally
        {
            Environment.CurrentDirectory = "/";
            Directory.Delete(root, true);
        }
        foreach (var failure in failures) Console.Error.WriteLine("FAIL: " + failure);
        if (failures.Count == 0) Console.WriteLine("PASS: Linux client settings, their private copies and registration.");
        return failures.Count == 0 ? 0 : 1;
    }

    // The folders come from HOME and the XDG variables of the environment that was passed in. Windows variables,
    // which WSL can share with Linux, and relative XDG folders are not used.
    private static void SuppliedFolders(string home, string windows, List<string> failures)
    {
        foreach (var folder in new[] { "settings/Claude", ".config/Claude", ".codeium/windsurf" }) Directory.CreateDirectory(Path.Combine(home, folder));
        void Expect(string settings, Dictionary<string, string?> environment)
        {
            var found = string.Join(", ", ClientConfiguration.JsonClients(environment).Select(client => client.Path));
            var expected = Path.Combine(home, ".codeium", "windsurf", "mcp_config.json") + ", " + Path.Combine(settings, "Claude", "claude_desktop_config.json");
            if (found != expected) failures.Add($"The supplied folders gave {found} instead of {expected}.");
        }
        Expect(Path.Combine(home, "settings"), new() { ["PATH"] = "", ["HOME"] = home, ["XDG_CONFIG_HOME"] = Path.Combine(home, "settings"), ["USERPROFILE"] = windows, ["APPDATA"] = windows, ["LOCALAPPDATA"] = windows, ["ProgramFiles"] = windows });
        Expect(Path.Combine(home, ".config"), new() { ["PATH"] = "", ["HOME"] = home, ["XDG_CONFIG_HOME"] = "settings" });
        Expect(Path.Combine(home, ".config"), new() { ["PATH"] = "", ["HOME"] = home });
    }

    // Each sign of an Antigravity install finds it on its own, and the settings file it uses is the one changed.
    private static void AntigravityPlaces(string root, List<string> failures)
    {
        const string Program = "/opt/KillerMCP/KillerMCP";
        var index = 0;
        foreach (var sign in new[] { ".local/bin/agy", "bin/agy", "bin/antigravity", ".gemini/config/", ".gemini/antigravity/", ".gemini/antigravity-cli/" })
        {
            var home = Path.Combine(root, "home" + index++);
            var place = Path.Combine(home, sign);
            Directory.CreateDirectory(sign.EndsWith('/') ? place : Path.GetDirectoryName(place)!);
            if (!sign.EndsWith('/')) File.WriteAllText(place, "x");
            var found = ClientConfiguration.JsonClients(new Dictionary<string, string?> { ["PATH"] = Path.Combine(home, "bin"), ["HOME"] = home }).SingleOrDefault(client => client.Name == "Antigravity");
            if (found?.Path != Path.Combine(home, ".gemini", "config", "mcp_config.json")) failures.Add($"Antigravity installed with {sign} was found at {found?.Path ?? "no path"}.");
        }
        // Only the old settings file is there, so it is the one changed. After Antigravity moves, uninstall clears both.
        var moved = Path.Combine(root, "moved");
        var environment = new Dictionary<string, string?> { ["PATH"] = "", ["HOME"] = moved };
        var old = Path.Combine(moved, ".gemini", "antigravity", "mcp_config.json");
        var current = Path.Combine(moved, ".gemini", "config", "mcp_config.json");
        Directory.CreateDirectory(Path.GetDirectoryName(old)!);
        File.WriteAllText(old, "{}");
        ClientConfiguration.RegisterAll(Program, environment);
        if (!File.ReadAllText(old).Contains(Program, StringComparison.Ordinal) || File.Exists(current)) failures.Add("Antigravity's old settings file was not the one changed.");
        Directory.CreateDirectory(Path.GetDirectoryName(current)!);
        ClientConfiguration.RegisterAll(Program, environment);
        ClientConfiguration.RemoveAll(Program, environment);
        foreach (var file in new[] { old, current })
            if (!File.Exists(file) || File.ReadAllText(file).Contains(Program, StringComparison.Ordinal)) failures.Add("Uninstall left a connection in " + file);
    }
}
