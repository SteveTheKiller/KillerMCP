using KillerFamily.AiApps;

namespace KillerMCP.Configuration;

/// <summary>What KillerMCP is to an AI app. The rest of the work is in AiApps, which every Killer app can use.</summary>
internal static class KillerMcpEntry
{
    internal static readonly McpServerEntry Entry = new("killermcp", "KillerMCP")
    {
        NamesInApps = new Dictionary<string, string> { ["Claude Desktop"] = "KillerMCP" },
        IsOlder = StartsNode,
    };

    // Before 0.2 KillerMCP was a Node program, started by the Node beside it.
    private static bool StartsNode(string executablePath, string command, IReadOnlyList<string> arguments) =>
        Path.GetDirectoryName(executablePath) is { } folder && arguments.Count == 1
        && ClientRegistration.PathEquals(command, Path.Combine(folder, OperatingSystem.IsWindows() ? "node.exe" : "node"))
        && ClientRegistration.PathEquals(arguments[0], Path.Combine(folder, "killermcp.mjs"));
}
