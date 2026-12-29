using System.Text.Json.Nodes;
using KillerMCP.Configuration;

/// <summary>Which AI apps KillerMCP is connected to, connecting one of them, and the choices it remembers.</summary>
internal static class ConnectionChecks
{
    public static void Run(string scratch)
    {
        // Antigravity can write its own entry for KillerMCP without args. That is the same connection, not a different one.
        EntryWithoutArguments(Folder(scratch, "no-arguments"));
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
        Equal(false, ClientRegistration.Matches(new JsonObject { ["command"] = executable, ["env"] = new JsonObject() }, executable));
        Equal(false, ClientRegistration.Matches(new JsonObject { ["command"] = executable, ["args"] = "text" }, executable));
    }

    private static string Host(string root) => Path.Combine(root, OperatingSystem.IsWindows() ? "KillerMCP.exe" : "KillerMCP");
    private static string Folder(string root, string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;

    private static void Equal<T>(T expected, T actual, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"ConnectionChecks line {line}: expected {expected}, got {actual}.");
    }
}
