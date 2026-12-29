using System.Diagnostics;
using System.Text.Json;
using KillerMCP;

internal static class NotesBridgeReviewChecks
{
    public static async Task RunAsync()
    {
        await ClosedAsync(); await UnknownOutcomeAsync(); await ExtensionsAsync(); await CalendarClosedAsync();
    }

    public static bool Serve(string[] args)
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_FIXTURE") != "1") return false;
        if (args.SequenceEqual(["--help"]) && Environment.GetEnvironmentVariable("KILLERMCP_CALENDAR_BRIDGE_FIXTURE") == "1")
        { Console.Write("agenda <yyyy-MM-dd>\ncreate <json> appointment-request-id-v1\napp-pipe-v1"); return true; }
        if (args.SequenceEqual(["--help"])) Console.Write("create --title title --content-file path\n" + (Environment.GetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_SLOW") == "1" ? "" : "app-pipe-v1\n") + "search <query>\n" +
            (Environment.GetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_EXTRA") == "1" ? "templates trash-list version-get tag-definitions create-from-template today restore pin unpin version-restore rename-group create-tag rename-tag set-tag-color template-group daily-group trash convert export-all import-folder backup-now" : ""));
        else if (args[0] == "list") Console.Write("""[{"id":7,"title":"Router","group":"Work","tags":"lan","snippet":"password fixture","modified":"2026-01-02"}]""");
        else if (args[0] == "convert" && args.Contains("9"))
        {
            Console.Error.Write("Conversion loses formatting. Review these features and pass --allow-loss: Tables become plain lines of text; Colors are lost");
            Environment.ExitCode = 1;
        }
        else
        {
            if (Environment.GetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_LOG") is { } log) File.WriteAllText(log, JsonSerializer.Serialize(args));
            if (Environment.GetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_SLOW") == "1") Thread.Sleep(5000);
            Console.Write(JsonSerializer.Serialize(new { arguments = args }));
        }
        return true;
    }

    public static async Task ClosedAsync()
    {
        using var pipeNames = NotesContent.WithPipeNames(_ => "KillerMCP-closed-test-" + Guid.NewGuid().ToString("N"));
        string log = Path.Combine(Path.GetTempPath(), "killermcp-notes-closed-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_FIXTURE", "1");
        Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_LOG", log);
        try
        {
            var tool = (await KillerNotesAdapter.CreateAsync(Environment.ProcessPath)).Single(item => item.Tool.Name == "killernotes_stats");
            var clock = Stopwatch.StartNew();
            var result = await tool.CallAsync(JsonSerializer.SerializeToElement(new { }), CancellationToken.None);
            if (!result.IsError || !result.Text.Contains("Open and unlock KillerNotes", StringComparison.Ordinal) || clock.ElapsedMilliseconds >= 200 || File.Exists(log))
                throw new InvalidOperationException("Closed app must be refused before spawn in under 200 ms: " + result.Text + "; " + clock.ElapsedMilliseconds + " ms");
            Console.WriteLine("PASS closed Notes refuses before spawning in " + clock.ElapsedMilliseconds + " ms (1 selected regression)");
        }
        finally
        {
            Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_FIXTURE", null);
            Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_LOG", null);
            if (File.Exists(log)) File.Delete(log);
        }
    }

    public static async Task UnknownOutcomeAsync()
    {
        string log = Path.Combine(Path.GetTempPath(), "killermcp-notes-dispatch-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_FIXTURE", "1");
        Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_SLOW", "1");
        Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_LOG", log);
        try
        {
            var tool = (await KillerNotesAdapter.CreateAsync(Environment.ProcessPath)).Single(item => item.Tool.Name == "killernotes_create");
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var call = tool.CallAsync(JsonSerializer.SerializeToElement(new { title = "fixture", content = "fixture" }), stop.Token);
            while (!File.Exists(log) && !call.IsCompleted) await Task.Delay(10);
            if (!File.Exists(log)) throw new InvalidOperationException("Fake note write was never dispatched.");
            stop.Cancel();
            AppCallResult result;
            try { result = await call; }
            catch (OperationCanceledException) { throw new InvalidOperationException("A dispatched write lost its unknown-outcome warning on cancellation."); }
            if (!result.IsError || !result.Text.Contains("outcome unknown", StringComparison.OrdinalIgnoreCase) || !result.Text.Contains("retry", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("A dispatched write must warn to check before retrying: " + result.Text);
            Console.WriteLine("PASS dispatched Notes write reports unknown outcome on cancellation (1 selected regression)");
        }
        finally
        {
            Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_FIXTURE", null);
            Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_SLOW", null);
            Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_LOG", null);
            if (File.Exists(log)) File.Delete(log);
        }
    }

    public static async Task ExtensionsAsync()
    {
        string folder = Path.Combine(Path.GetTempPath(), "notes-folder-" + Guid.NewGuid().ToString("N"));
        (string Name, object Input, string[] Arguments)[] cases =
        [
            ("templates", new { }, ["templates"]), ("trash_list", new { }, ["trash-list"]),
            ("tag_definitions", new { }, ["tag-definitions"]), ("version_get", new { id = 3, versionId = 5 }, ["version-get", "--id", "3", "--version-id", "5"]),
            ("create_from_template", new { templateId = 4, title = "fixture", group = "Work" }, ["create-from-template", "--template-id", "4", "--title", "fixture", "--group", "Work"]),
            ("today", new { }, ["today"]), ("restore", new { id = 3 }, ["restore", "--id", "3"]),
            ("pin", new { id = 3 }, ["pin", "--id", "3"]), ("unpin", new { id = 3 }, ["unpin", "--id", "3"]),
            ("version_restore", new { id = 3, versionId = 5 }, ["version-restore", "--id", "3", "--version-id", "5"]),
            ("rename_group", new { name = "Work", newName = "Cases" }, ["rename-group", "--name", "Work", "--new-name", "Cases"]),
            ("create_tag", new { name = "urgent", color = "Red" }, ["create-tag", "--name", "urgent", "--color", "Red"]),
            ("rename_tag", new { name = "urgent", newName = "priority" }, ["rename-tag", "--name", "urgent", "--new-name", "priority"]),
            ("set_tag_color", new { name = "urgent", color = "" }, ["set-tag-color", "--name", "urgent", "--color", ""]),
            ("template_group", new { name = "Templates" }, ["template-group", "--name", "Templates"]),
            ("daily_group", new { name = "Daily" }, ["daily-group", "--name", "Daily"]),
            ("trash", new { id = 3 }, ["trash", "--id", "3"]),
            ("convert", new { id = 3, format = "markdown" }, ["convert", "--id", "3", "--format", "markdown"]),
            ("convert", new { id = 3, format = "rich", allowLoss = true }, ["convert", "--id", "3", "--format", "rich", "--allow-loss"]),
            ("export_all", new { outputFolder = folder + "-new" }, ["export-all", "--output", folder + "-new"]),
            ("import_folder", new { path = folder }, ["import-folder", "--path", folder]),
            ("import_folder", new { path = folder, dryRun = true }, ["import-folder", "--path", folder, "--dry-run"]),
            ("backup_now", new { output = folder + ".kndb" }, ["backup-now", "--output", folder + ".kndb"]),
        ];
        Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_FIXTURE", "1");
        try
        {
            var old = await KillerNotesAdapter.CreateAsync(Environment.ProcessPath);
            if (old.Any(tool => cases.Any(item => tool.Tool.Name == "killernotes_" + item.Name))) throw new InvalidOperationException("Older help exposed unsupported tools.");
            Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_EXTRA", "1");
            var tools = (await KillerNotesAdapter.CreateAsync(Environment.ProcessPath)).ToDictionary(item => item.Tool.Name);
            string pipeName = "KillerMCP-notes-extension-test-" + Guid.NewGuid().ToString("N");
            using var pipeNames = NotesContent.WithPipeNames(_ => pipeName);
            using var pipe = new System.IO.Pipes.NamedPipeServerStream(pipeName,
                System.IO.Pipes.PipeDirection.InOut, 1, System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous);
            foreach (var item in cases)
            {
                if (!tools.TryGetValue("killernotes_" + item.Name, out var tool)) throw new InvalidOperationException("Missing supported tool: " + item.Name);
                var result = await tool.CallAsync(JsonSerializer.SerializeToElement(item.Input), CancellationToken.None);
                using var response = JsonDocument.Parse(result.Text);
                if (result.IsError || !response.RootElement.GetProperty("arguments").EnumerateArray().Select(value => value.GetString()).SequenceEqual(item.Arguments))
                    throw new InvalidOperationException("Wrong arguments for " + item.Name + ": " + result.Text);
            }
            Console.WriteLine($"PASS capability-gated Notes extensions and exact arguments ({cases.Length} selected cases)");
            // Notes can hold passwords, so a list has their text only when the caller asks for it.
            var plain = await tools["killernotes_list"].CallAsync(JsonSerializer.SerializeToElement(new { limit = 5 }), CancellationToken.None);
            if (plain.IsError || plain.Text.Contains("password fixture", StringComparison.Ordinal) || !plain.Text.Contains("Router", StringComparison.Ordinal))
                throw new InvalidOperationException("A list must leave note text out: " + plain.Text);
            var previews = await tools["killernotes_list"].CallAsync(JsonSerializer.SerializeToElement(new { previews = true }), CancellationToken.None);
            if (!previews.Text.Contains("password fixture", StringComparison.Ordinal)) throw new InvalidOperationException("Previews were asked for: " + previews.Text);
            Console.WriteLine("PASS a list of notes has their text only when asked");
            // A folder that holds a credential store is refused before KillerNotes reads any of it.
            var profile = await tools["killernotes_import_folder"].CallAsync(JsonSerializer.SerializeToElement(new { path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) }), CancellationToken.None);
            if (!profile.IsError) throw new InvalidOperationException("The whole user profile was offered to a note import: " + profile.Text);
            var format = await tools["killernotes_convert"].CallAsync(JsonSerializer.SerializeToElement(new { id = 3, format = "--allow-loss" }), CancellationToken.None);
            // KillerNotes names the option of its command line, and the tool's is spelled differently.
            var lossy = await tools["killernotes_convert"].CallAsync(JsonSerializer.SerializeToElement(new { id = 9, format = "markdown" }), CancellationToken.None);
            if (!lossy.IsError || lossy.Text != "Conversion loses formatting. Review these features and pass `allowLoss: true`: Tables become plain lines of text; Colors are lost")
                throw new InvalidOperationException("A refused conversion must name the tool's own option: " + lossy.Text);
            if (!format.IsError || !format.Text.Contains("format", StringComparison.Ordinal)) throw new InvalidOperationException("An unknown note format was sent on: " + format.Text);
            if (KillerNotesAdapter.Deadline("killernotes_export_all") <= TimeSpan.FromMinutes(10) || KillerNotesAdapter.Deadline("killernotes_import_folder") <= TimeSpan.FromMinutes(10) || KillerNotesAdapter.Deadline("killernotes_get") > TimeSpan.FromMinutes(1))
                throw new InvalidOperationException("A whole notepad job must outlast the 10 minutes KillerNotes allows it, and nothing else should.");
            Console.WriteLine("PASS Notes import location, formats and deadlines");
        }
        finally
        {
            Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_FIXTURE", null);
            Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_EXTRA", null);
        }
    }

    public static async Task CalendarClosedAsync()
    {
        using var pipeNames = NotesContent.WithPipeNames(_ => "KillerMCP-calendar-closed-test-" + Guid.NewGuid().ToString("N"));
        string log = Path.Combine(Path.GetTempPath(), "killermcp-calendar-closed-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_FIXTURE", "1");
        Environment.SetEnvironmentVariable("KILLERMCP_CALENDAR_BRIDGE_FIXTURE", "1");
        Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_LOG", log);
        try
        {
            var tool = await KillendarAdapter.CreateAsync(Environment.ProcessPath) ?? throw new InvalidOperationException("No calendar fixture adapter.");
            var clock = Stopwatch.StartNew();
            var result = await tool.CallAsync(JsonSerializer.SerializeToElement(new { date = "2026-11-13" }), CancellationToken.None);
            if (!result.IsError || !result.Text.Contains("Open and unlock Killendar", StringComparison.Ordinal) || clock.ElapsedMilliseconds >= 200 || File.Exists(log))
                throw new InvalidOperationException("Closed calendar must refuse before spawn in under 200 ms: " + result.Text);
            Console.WriteLine("PASS closed Calendar refuses before spawning in " + clock.ElapsedMilliseconds + " ms (1 selected regression)");
        }
        finally
        {
            Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_FIXTURE", null);
            Environment.SetEnvironmentVariable("KILLERMCP_CALENDAR_BRIDGE_FIXTURE", null);
            Environment.SetEnvironmentVariable("KILLERMCP_NOTES_BRIDGE_LOG", null);
            if (File.Exists(log)) File.Delete(log);
        }
    }
}
