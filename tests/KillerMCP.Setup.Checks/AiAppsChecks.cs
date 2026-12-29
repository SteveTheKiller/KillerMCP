using System;
using System.IO;
using System.Linq;
using KillerMCP.Notify;
using KillerMCP.Setup;

/// <summary>What the AI apps list reads from the configurator, and the Start menu entry that opens it.</summary>
internal static class AiAppsChecks
{
    public static void Run(string root)
    {
        // The list goes by state and then by name, whatever order the configurator has.
        var apps = AiApps.Parse("{\"formatVersion\":1,\"version\":\"2.0.3\",\"apps\":["
            + string.Join(",", App("Claude Code", "connected"), App("Claude Desktop", "notInstalled"), App("Codex", "needsAttention", "Codex says no."), App("Cursor", "notConnected"),
                App("GitHub Copilot", "connected"), App("Gemini CLI", "notInstalled"), App("Antigravity", "notConnected"), App("Windsurf", "connected")) + "]}");
        Equal("Claude Code,GitHub Copilot,Windsurf,Antigravity,Cursor,Codex,Claude Desktop,Gemini CLI", string.Join(",", apps.Select(app => app.Name)));
        Equal("Codex says no.", apps.Single(app => app.State == AiAppState.NeedsAttention).Note);

        // An answer this window doesn't know shows a reason instead of a wrong list.
        foreach (var wrong in new[] { "", "null", "[]", "{}", "{\"formatVersion\":2,\"apps\":[]}", "{\"formatVersion\":1,\"apps\":[" + App("Notepad", "connected") + "]}", "{\"formatVersion\":1,\"apps\":[" + App("Codex", "later") + "]}" })
        {
            try { AiApps.Parse(wrong); }
            catch (InvalidOperationException) { continue; }
            throw new InvalidOperationException("The list accepted " + wrong);
        }
        Equal("Codex", AiApps.Known("codex"));
        Equal<string?>(null, AiApps.Known("codex & calc"));

        // The Start menu entry starts the list, comes back after an update, and goes with KillerMCP.
        string menu = Path.Combine(root, "Start Menu"), destination = Path.Combine(root, "Programs", "KillerMCP"), entry = Path.Combine(menu, "Connect AI apps.lnk");
        Directory.CreateDirectory(destination);
        string program = Path.Combine(destination, "KillerMCP.Notify.exe");
        File.WriteAllText(program, "fixture");
        StartMenuEntry.Create(menu, destination);
        StartMenuEntry.Create(menu, destination);
        Equal("Connect AI apps.lnk", string.Join(",", Directory.GetFiles(menu).Select(Path.GetFileName)));
        Equal(program, StartMenuEntry.Target(entry), StringComparer.OrdinalIgnoreCase);
        Equal("--connect-ai-apps", StartMenuEntry.Arguments(entry));
        // An entry of that name for something else is somebody else's.
        StartMenuEntry.Remove(menu, Path.Combine(root, "Programs", "Other"));
        Equal(true, File.Exists(entry));
        StartMenuEntry.Create(menu, Path.Combine(root, "Programs", "Other"));
        Equal(program, StartMenuEntry.Target(entry), StringComparer.OrdinalIgnoreCase);
        // The programs are gone by the time setup removes it.
        File.Delete(program);
        StartMenuEntry.Remove(menu, destination);
        Equal(false, File.Exists(entry));
        StartMenuEntry.Remove(menu, destination);
        Console.WriteLine("PASS AI apps list and Start menu entry");
    }

    private static string App(string name, string state, string? note = null) =>
        "{\"name\":\"" + name + "\",\"state\":\"" + state + "\",\"offer\":false,\"note\":" + (note == null ? "null" : "\"" + note + "\"") + "}";

    private static void Equal(string expected, string? actual, StringComparer comparer)
    {
        if (!comparer.Equals(expected, actual)) throw new InvalidOperationException("Expected " + expected + ", received " + actual);
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!Equals(expected, actual)) throw new InvalidOperationException("Expected " + expected + ", received " + actual);
    }
}
