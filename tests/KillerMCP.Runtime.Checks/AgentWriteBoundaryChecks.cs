using KillerMCP;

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
            Path.Combine(temp, "repo", "desktop.ini"),
            Path.Combine(temp, "repo", "autorun.inf"),
            Path.Combine(documents, "WindowsPowerShell", "profile.pdf"),
            Path.Combine(documents, "PowerShell", "Modules", "x.pdf"),
        })
            if (AgentPaths.WriteRefusal(path) is null) failures.Add("Write accepted an instruction or config destination: " + path);
        foreach (var path in new[] { Path.Combine(temp, "report.pdf"), Path.Combine(temp, "notes", "claude-notes.md"), Path.Combine(temp, "v1.2", "out.pdf") })
            if (AgentPaths.WriteRefusal(path) is { } refusal) failures.Add("Write refused an ordinary destination " + path + ": " + refusal);
        try { StagedFolders(temp, failures); Allowlist(temp, failures); }
        finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
        Console.WriteLine("PASS: agent writes refuse dot-folders, instruction files, PowerShell profiles, build configuration and unsafe entries in published folders.");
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
        foreach (var entry in new[] { ".claude/settings.json", "sub/.git/config", "CLAUDE.md", "docs/AGENTS.md", "Directory.Build.targets", "run.ps1", "start.LNK", "share.url", "icon.scf", "tool.exe", "macro.vbs", "setup.bat", "desktop.ini" })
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
