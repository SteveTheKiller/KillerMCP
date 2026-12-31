using System.Text.Json;
using KillerMCP.Models;

namespace KillerMCP.Features.Tools;

// The other AI apps on this computer. The configurator beside the host reads and writes their settings, the same one
// setup uses, so every app is handled, checked and refused in one place.
internal static partial class BuiltInTools
{
    private static readonly string[] AiApps = ["Claude Code", "Claude Desktop", "Codex", "Cursor", "GitHub Copilot", "Gemini CLI", "Antigravity", "Windsurf"];

    // Above the configurator's own limits for each time it asks Codex.
    private static readonly TimeSpan ConfiguratorTimeout = TimeSpan.FromSeconds(100);

    private static async Task<object> ListAiAppsAsync(CancellationToken token)
    {
        using var answer = JsonDocument.Parse(await ConfigureAsync(["status", "--json"], token).ConfigureAwait(false));
        return new
        {
            apps = answer.RootElement.GetProperty("apps").Clone(),
            meaning = "connected: KillerMCP is in the app's settings. notConnected: the app is here and KillerMCP isn't in it. notInstalled: the app wasn't found. needsAttention: note says why. "
                + "reason and action are there when the user has to do it: settings is the file, entry goes inside its mcpServers, command is for a terminal. "
                + "offer is true for an app the user has not decided about. Connect one with killermcp_connect_ai_app only when the user asks for it.",
        };
    }

    private static async Task<object> ConnectAiAppAsync(JsonElement arguments, CancellationToken token)
    {
        var command = OptionalString(arguments, "action", "connect") switch { "disconnect" => "disconnect", "never" => "decline", _ => "connect" };
        token.ThrowIfCancellationRequested();
        // A change that has begun is finished, because stopping it halfway could leave the app's settings half done.
        return new { result = (await ConfigureAsync([command, arguments.GetProperty("app").GetString()!], CancellationToken.None).ConfigureAwait(false)).Trim() };
    }

    private static async Task<string> ConfigureAsync(string[] arguments, CancellationToken token)
    {
        var configurator = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "KillerMCP.Configure.exe" : "KillerMCP.Configure");
        if (!File.Exists(configurator)) throw new ToolCallException("KillerMCP.Configure is missing from the KillerMCP folder. Install KillerMCP again.");
        var result = await ProcessRunner.RunAsync(configurator, arguments, ConfiguratorTimeout, 65_536, token).ConfigureAwait(false);
        if (result.ExitCode == 0) return result.StandardOutput;
        var reason = result.StandardError.Trim();
        throw new ToolCallException(reason.Length > 0 ? reason : "KillerMCP could not read or change the AI apps' settings.");
    }
}
