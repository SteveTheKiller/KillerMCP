using KillerMCP;
using KillerMCP.Models;

// Agent writes must never land where another program reads instructions, settings or code:
// dot-folders, agent instruction files, PowerShell profiles and build configuration.
internal static class AgentWriteBoundaryChecks
{
    public static void Run()
    {
        var failures = new List<string>();
        var temp = Path.Combine(Path.GetTempPath(), "killermcp-boundary-" + Guid.NewGuid().ToString("N"));
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        foreach (var path in new[]
        {
            Path.Combine(home, ".claude", "settings.json"),
            Path.Combine(home, ".claude", "x"),
            Path.Combine(home, ".gemini", "config", "mcp_config.json"),
            Path.Combine(temp, ".agents", "skills", "x", "SKILL.md"),
            Path.Combine(temp, "_agents", "rules", "x.md"),
            Path.Combine(temp, "_agent", "skills", "x", "SKILL.md"),
            Path.Combine(temp, ".git", "hooks", "pre-commit"),
            Path.Combine(temp, ".vscode", "tasks.json"),
            Path.Combine(temp, "repo", "CLAUDE.md"),
            Path.Combine(temp, "repo", "claude.local.md"),
            Path.Combine(temp, "repo", "AGENTS.md"),
            Path.Combine(temp, "repo", "GEMINI.md"),
            Path.Combine(temp, "repo", "copilot-instructions.md"),
            Path.Combine(temp, "repo", "Directory.Build.props"),
            Path.Combine(temp, "repo", "Directory.Build.targets"),
            Path.Combine(temp, "repo", "Directory.Build.rsp"),
            Path.Combine(temp, "repo", "NuGet.Config"),
            Path.Combine(temp, "repo", "global.json"),
            Path.Combine(temp, "repo", "Directory.Solution.props"),
            Path.Combine(temp, "repo", "Directory.Solution.targets"),
            Path.Combine(temp, "repo", "desktop.ini"),
            Path.Combine(temp, "repo", "autorun.inf"),
            Path.Combine(documents, "WindowsPowerShell", "profile.pdf"),
            Path.Combine(documents, "PowerShell", "Modules", "x.pdf"),
        })
            if (AgentPaths.WriteRefusal(path) is null) failures.Add("Write accepted an instruction or config destination: " + path);
        foreach (var path in new[] { Path.Combine(temp, "report.pdf"), Path.Combine(temp, "notes", "claude-notes.md"), Path.Combine(temp, "v1.2", "out.pdf") })
            if (AgentPaths.WriteRefusal(path) is { } refusal) failures.Add("Write refused an ordinary destination " + path + ": " + refusal);
        try { StagedFolders(temp, failures); Allowlist(temp, failures); ToolCalls(failures); }
        finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
        Console.WriteLine("PASS: agent writes refuse dot-folders, instruction files, PowerShell profiles, build configuration and unsafe entries in published folders.");
    }

    // Every tool that creates a file or folder an agent names, by the argument it names it with. The
    // call goes through the host's tools/call path, the way a client sends it, and must be refused
    // before the app runs.
    private static readonly (string Tool, string Argument)[] Writers =
    [
        ("killer_create_pdf", "output"), ("killernotes_export_pdf", "output"), ("killernotes_export_notes_pdf", "output"),
        ("killerscan_export_report_pdf", "output"), ("killerscan_export_report_html", "output"), ("killendar_export_agenda_pdf", "output"),
        ("killershell_export_directory_pdf", "output"), ("killernotes_export", "output"),
        ("killershot_capture_monitor", "output"), ("killershot_capture_all", "output"), ("killershot_capture_window", "output"),
        ("killershot_capture_region", "output"), ("killershot_record", "output"), ("killershot_export_capture", "output"), ("killershot_edit_image", "output"),
        ("killerpdf_merge", "output"), ("killerpdf_scan_to_text", "output"), ("killerpdf_scan_to_text", "reviewFolder"),
        ("killerpdf_split", "outputFolder"), ("killerpdf_extract_attachments", "outputFolder"), ("killerpdf_render_pages", "outputFolder"),
        ("killerpdf_bates", "outputFolder"), ("killerpdf_data_merge", "outputFolder"),
    ];

    private static void ToolCalls(List<string> failures)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var reached = new List<string>();
        var open = new System.Text.Json.Nodes.JsonObject { ["type"] = "object" };
        KillerMCP.Services.Mcp.ToolRegistry.SetAdapters(Writers.Select(item => item.Tool).Distinct().Select(name =>
            new AppAdapter(new RuntimeTool(ToolSafety.Additive, name, "Write boundary fixture", open.DeepClone().AsObject()), (_, _) => { reached.Add(name); return Task.FromResult(new AppCallResult("{}", false)); })));
        try
        {
            var destinations = new[] { Path.Combine(home, ".claude", "agents", "x.pdf"), Path.Combine(home, ".claude"), Path.Combine(home, "killermcp-unlisted", "x.pdf") };
            foreach (var (tool, argument) in Writers)
            foreach (var destination in destinations)
                Expect(tool, new Dictionary<string, object> { [argument] = destination }, failures);
            foreach (var tool in new[] { "write_text_file_local", "decode_file_base64_local" })
                Expect(tool, new Dictionary<string, object> { ["path"] = Path.Combine(home, ".claude", "CLAUDE.md"), [tool == "write_text_file_local" ? "text" : "base64"] = tool == "write_text_file_local" ? "x" : "eA==" }, failures);
            if (reached.Count > 0) failures.Add("A refused write reached the app: " + string.Join(", ", reached.Distinct()));
        }
        finally { KillerMCP.Services.Mcp.ToolRegistry.SetAdapters([]); }
    }

    private static void Expect(string tool, Dictionary<string, object> arguments, List<string> failures)
    {
        var call = System.Text.Json.JsonSerializer.SerializeToElement(new { name = tool, arguments });
        var result = System.Text.Json.JsonSerializer.SerializeToElement(KillerMCP.Services.Mcp.ToolRegistry.Call(call, new System.Text.Json.JsonSerializerOptions()));
        var text = result.GetProperty("content")[0].GetProperty("text").GetString();
        if (!result.TryGetProperty("isError", out var error) || !error.GetBoolean()
            || text is not (AgentPaths.InstructionMessage or AgentPaths.OutsideMessage))
            failures.Add(tool + " did not refuse " + string.Join(", ", arguments.Values) + ": " + text);
    }

    // Agents write only into the user's own standard folders and folders the user lists.
    private static void Allowlist(string temp, List<string> failures)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var state = Path.Combine(temp, "state");
        using var folders = KillerBenchSettings.UseTestFolders(state, Path.Combine(temp, "bench"));
        var unlisted = Path.Combine(home, "killermcp-unlisted-" + Guid.NewGuid().ToString("N"));
        var listed = Path.Combine(home, "killermcp-listed-" + Guid.NewGuid().ToString("N"));
        foreach (var path in new[] { Path.Combine(unlisted, "out.pdf"), Path.Combine(home, "out.pdf"), Path.Combine(listed, "out.pdf"), @"C:\killermcp-root-probe\out.pdf" })
            if (AgentPaths.WriteRefusal(path) is null) failures.Add("Write accepted a folder the user never listed: " + path);
        foreach (var root in new[]
        {
            IntegrationAdapterDownloads(), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), Path.GetTempPath(),
        })
            if (AgentPaths.WriteRefusal(Path.Combine(root, "killermcp-probe", "out.pdf")) is { } refusal) failures.Add("Write refused a standard folder " + root + ": " + refusal);

        Directory.CreateDirectory(state);
        var list = Path.Combine(state, "output-folders.json");
        File.WriteAllText(list, System.Text.Json.JsonSerializer.Serialize(new { folders = new[] { listed, "relative\\folder" } }));
        if (AgentPaths.WriteRefusal(Path.Combine(listed, "sub", "out.pdf")) is { } listedRefusal) failures.Add("Write refused a listed folder: " + listedRefusal);
        if (AgentPaths.WriteRefusal(Path.Combine(unlisted, "out.pdf")) is null) failures.Add("Listing one folder opened another.");
        if (AgentPaths.WriteRefusal(Path.Combine(listed, ".git", "config")) is null) failures.Add("A listed folder skipped the name rules.");
        if (AgentPaths.WriteRefusal(Path.Combine(Environment.CurrentDirectory, "relative", "folder", "out.pdf")) is null && !IsStandard(Environment.CurrentDirectory))
            failures.Add("A relative entry in output-folders.json was honored.");
        File.WriteAllText(list, "{ not json");
        if (AgentPaths.WriteRefusal(Path.Combine(listed, "out.pdf")) is null) failures.Add("A broken output-folders.json still opened a folder.");
    }

    private static string IntegrationAdapterDownloads() => KillerMCP.Features.Tools.DownloadFiles.DownloadsFolder;

    private static bool IsStandard(string folder) => folder.StartsWith(Path.GetTempPath().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    // A tool that publishes a whole folder, such as extracted attachments, names every file inside it
    // from the PDF, so each entry is checked before the folder appears.
    private static void StagedFolders(string temp, List<string> failures)
    {
        var index = 0;
        foreach (var entry in new[] { ".claude/settings.json", "sub/.git/config", "_agents/rules/x.md", "CLAUDE.md", "docs/AGENTS.md", "Directory.Build.targets", "run.ps1", "start.LNK", "share.url", "icon.scf", "tool.exe", "macro.vbs", "setup.bat", "desktop.ini",
            "global.json", "Directory.Solution.props", "console.psc1", "scriptlet.sct", "component.wsc", "script.ws", "addin.xll", "fix.diagcab",
            "remote.rdp", "pinned.website", "letter.docm", "budget.xlsm", "deck.pptm" })
        {
            var staged = Path.Combine(temp, "staged" + index);
            var output = Path.Combine(temp, "out" + index++);
            var file = Path.Combine(staged, entry.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "x");
            try
            {
                IntegrationAdapter.PublishFolder(staged, output);
                failures.Add("Published a folder holding " + entry);
            }
            catch (UnauthorizedAccessException) { }
            if (Directory.Exists(output)) failures.Add("A refused folder still appeared for " + entry);
        }
        var good = Path.Combine(temp, "staged-good");
        var goodOutput = Path.Combine(temp, "out-good");
        Directory.CreateDirectory(Path.Combine(good, "nested"));
        File.WriteAllText(Path.Combine(good, "invoice.pdf"), "x");
        File.WriteAllText(Path.Combine(good, "nested", "photo.v2.png"), "x");
        File.WriteAllText(Path.Combine(good, "README"), "x");
        try { IntegrationAdapter.PublishFolder(good, goodOutput); }
        catch (Exception exception) { failures.Add("Refused an ordinary folder: " + exception.Message); }
        if (!File.Exists(Path.Combine(goodOutput, "nested", "photo.v2.png"))) failures.Add("An ordinary folder was not published.");
    }
}
