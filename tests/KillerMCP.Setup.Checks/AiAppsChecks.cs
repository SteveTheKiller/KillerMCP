using System;
using System.IO;
using System.Linq;
using KillerMCP.Localization;
using KillerMCP.Notify;
using KillerMCP.Setup;

/// <summary>What the AI apps list reads from the configurator, and the Start menu entry that opens it.</summary>
internal static class AiAppsChecks
{
    public static void Run(string root)
    {
        // The apps on this computer come first, whatever their state, then the others, each group from A to Z.
        var apps = AiApps.Parse("{\"formatVersion\":1,\"version\":\"2.1.0\",\"apps\":["
            + string.Join(",", App("Claude Code", "connected"), App("Claude Desktop", "notInstalled"), App("Codex", "needsAttention", "Codex says no."), App("Cursor", "notConnected"),
                App("GitHub Copilot", "connected"), App("Gemini CLI", "notInstalled"), App("Antigravity", "notConnected"), App("Windsurf", "connected")) + "]}");
        Equal("Antigravity,Claude Code,Codex,Cursor,GitHub Copilot,Windsurf,Claude Desktop,Gemini CLI",string.Join(",", apps.Select(app => app.Name)));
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
        Refusal();
        Parts();
        Steps(root);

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

    // Every message about an app becomes what the user can do about it, in each reading direction, and none is lost.
    private static void Steps(string root)
    {
        string settings = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "steps")).FullName, "mcp.json");
        const string program = "C:\\Users\\someone\\J\u00FCrgen\u0141ukasz, {Zo\u00EB}\\KillerMCP.exe";
        string sent = "\"killermcp\": {\"type\":\"stdio\",\"command\":\"" + program.Replace("\\", "\\\\") + "\",\"args\":[]}", add = "Warning: Cursor settings at " + settings
            + " contain comments, so KillerMCP left them unchanged. Add this entry inside \"mcpServers\": " + sent;
        foreach (var tag in new[] { "en-US", "ar" })
        {
            Loc.Use(tag);
            File.WriteAllText(settings, "{ // mine\n}");
            var step = AppStep.Read(add);
            Equal("Cursor", step.App);
            Equal(true, step.IsStep);
            Equal(settings, step.Settings);
            Equal(Loc.Get("Str_Step_Paste"), step.Text);
            Equal(string.Join(Environment.NewLine, "\"killermcp\": {", "  \"type\": \"stdio\",", "  \"command\": \"" + program.Replace("\\", "\\\\") + "\",", "  \"args\": []", "}"), step.Entry);
            // One that is there already has to go, because two of one name don't work.
            File.WriteAllText(settings, "{ // mine\n\"mcpServers\": {\"killermcp\": {}}}");
            Equal(Loc.Format("Str_Step_Replace", "killermcp"), AppStep.Read(add).Text);

            step = AppStep.Read("Warning: Cursor was left unchanged. Cursor settings at " + settings + " contain comments, so KillerMCP left them unchanged. Remove the killermcp entry from " + settings + " if it is still there.");
            Equal(Loc.Format("Str_Step_Remove", "killermcp"), step.Text);
            Equal(settings + "|" + null, step.Settings + "|" + step.Entry);
            step = AppStep.Read("Warning: Cursor was left unchanged. Cursor MCP configuration is invalid. Remove the killermcp entry from " + settings + " if it is still there.");
            Equal(Loc.Format("Str_Client_Invalid", "Cursor") + Environment.NewLine + Loc.Format("Str_Step_RemoveOther", "killermcp"), step.Text);
            Equal(settings, step.Settings);

            step = AppStep.Read(@"Warning: Codex was found at C:\npm\codex.cmd, but KillerMCP could not find the Codex program it starts, so Codex was left unchanged. Run: codex mcp add killermcp -- ""C:\K\KillerMCP.exe""");
            Equal(@"Codex|codex mcp add killermcp -- ""C:\K\KillerMCP.exe""|", step.App + "|" + step.Entry + "|" + step.Settings);
            step = AppStep.Read("Warning: Codex was left unchanged. Codex could not remove its KillerMCP connection: busy Remove its killermcp server with: codex mcp remove killermcp");
            Equal("codex mcp remove killermcp", step.Entry);
            Equal(Loc.Format("Str_Codex_NotRemoved", "busy") + Environment.NewLine + Loc.Get("Str_Step_Command"), step.Text);

            step = AppStep.Read("Warning: Cursor was skipped. Cursor MCP configuration is invalid.");
            Equal(true, step.Failed);
            Equal(Loc.Format("Str_Step_Failed", "Cursor") + "|" + Loc.Format("Str_Client_Invalid", "Cursor"), step.Heading + "|" + step.Text);
            foreach (var (about, shown) in new[] { (ClientWarnings.ConfiguratorMissing, Loc.Translate(ClientWarnings.ConfiguratorMissing.Substring(AppStep.Prefix.Length))), ("Warning: Something new.", "Something new.") })
            {
                step = AppStep.Read(about);
                Equal(null + "|" + null + "|" + shown + "|" + false, step.App + "|" + step.Heading + "|" + step.Text + "|" + step.IsStep);
            }
        }
        Loc.Use(Loc.EnglishTag);
    }

    // The configurator's reason arrives with its own letters, whatever code page the console has.
    private static void Refusal()
    {
        string configurator = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "KillerMCP.Configure.exe");
        File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location, configurator, true);
        var before = Console.OutputEncoding;
        string? reason = null;
        AppStep? step = null;
        try
        {
            Console.OutputEncoding = System.Text.Encoding.GetEncoding(850);
            new AiApps().DisconnectAsync("Cursor").GetAwaiter().GetResult();
        }
        catch (AiAppRefusal refused) { (reason, step) = (refused.Message, refused.Step); }
        finally
        {
            Console.OutputEncoding = before;
            File.Delete(configurator);
        }
        Equal("Refused for J\u00FCrgen.", reason);
        Equal("Cursor|" + Loc.Format("Str_Step_Remove", "killermcp") + "|C:\\J\u00FCrgen\\mcp.json|", step?.App + "|" + step?.Text + "|" + step?.Settings + "|" + step?.Entry);
    }

    // The list's own parts, one for each action. An action from a newer KillerMCP is no step, and its note is shown.
    private static void Parts()
    {
        AppStep? Step(string fields) => AiApps.Parse("{\"formatVersion\":1,\"apps\":[" + App("Codex", "needsAttention", "Do it.").TrimEnd('}') + fields + "}]}").Single().Step;
        string Shown(string fields) => Step(fields) is { } step ? step.Text + "|" + step.Entry + "|" + step.Settings + "|" + step.IsStep : "none";
        Equal("none", Shown(""));
        Equal(Loc.Get("Str_Step_Paste") + "|\"killermcp\": {}|C:\\a.json|True", Shown(",\"reason\":\"comments\",\"action\":\"add\",\"settings\":\"C:\\\\a.json\",\"entryName\":\"killermcp\",\"entry\":\"\\\"killermcp\\\": {}\""));
        Equal(Loc.Format("Str_Step_Replace", "KillerMCP") + "|e|s|True", Shown(",\"action\":\"replace\",\"settings\":\"s\",\"entryName\":\"KillerMCP\",\"entry\":\"e\""));
        Equal(Loc.Get("Str_Step_Codex") + "|codex mcp add||True", Shown(",\"reason\":\"codexNotFound\",\"action\":\"run\",\"command\":\"codex mcp add\""));
        Equal("Do it.||s|True", Shown(",\"reason\":\"customized\",\"action\":\"edit\",\"settings\":\"s\""));
        Equal("none", Shown(",\"reason\":\"other\",\"action\":\"later\""));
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
