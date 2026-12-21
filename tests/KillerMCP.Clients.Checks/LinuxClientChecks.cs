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
        foreach (var name in new[] { "Claude", "Packages/Claude_x" }) Directory.CreateDirectory(Path.Combine(elsewhere, name));
        foreach (string name in Environment.GetEnvironmentVariables().Keys)
            if (name.StartsWith("XDG_", StringComparison.Ordinal) || name.StartsWith("KILLERMCP_TEST_", StringComparison.Ordinal)) Environment.SetEnvironmentVariable(name, null);
        Environment.SetEnvironmentVariable("HOME", home);
        Environment.SetEnvironmentVariable("PATH", "/nonexistent");
        Environment.CurrentDirectory = elsewhere;
        var failures = new List<string>();
        try
        {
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
}
