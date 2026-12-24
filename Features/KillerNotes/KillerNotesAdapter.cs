using System.Text.Json;
using System.Text.Json.Nodes;

namespace KillerMCP;

public static class KillerNotesAdapter
{
    private static readonly Version MinimumVersion = new(1, 3, 1);

    public static async Task<IReadOnlyList<AppAdapter>> CreateAsync(string? path, CancellationToken cancellationToken = default)
    {
        if (!IsFile(path) || !AppVersion.IsAtLeast(path!, MinimumVersion)) return [];
        var help = await Run(path!, ["--help"], cancellationToken).ConfigureAwait(false);
        if (help.ExitCode != 0 || !help.StandardOutput.Contains("create --title", StringComparison.Ordinal)) return [];
        // KillerNotes that reads long text from a file takes a whole note; older ones take what fits on a command line.
        NotesContent.Remember(path!, help.StandardOutput);
        bool longNotes = NotesContent.AcceptsFile(help.StandardOutput);
        int contentLimit = longNotes ? NotesContent.NoteLimit : NotesContent.CommandLineLimit;
        string limitText = longNotes ? "500,000" : "30,000";
        List<AppAdapter> tools =
        [
            Make(path!, ToolSafety.ReadOnly, "killernotes_search", "Search notes by title, tags, and content.", Schema(new() { ["query"] = Text(200), ["limit"] = Integer(1, 20, 10) }, "query"), i => ["search", Str(i, "query"), "--limit", Num(i, "limit", 10)]),
            Make(path!, ToolSafety.ReadOnly, "killernotes_list", "List notes, optionally filtered by group or tag.", Schema(new() { ["group"] = Text(240), ["tag"] = Text(240), ["limit"] = Integer(1, 50, 20) }), i => Optional(["list", "--limit", Num(i, "limit", 20)], i, ("group", "--group"), ("tag", "--tag"))),
            Make(path!, ToolSafety.ReadOnly, "killernotes_get", "Read one note by ID.", Schema(new() { ["id"] = Id(), ["maxChars"] = Integer(1, 50000, 12000) }, "id"), i => ["get", Num(i, "id"), "--max-chars", Num(i, "maxChars", 12000)]),
            Make(path!, ToolSafety.ReadOnly, "killernotes_groups", "List note groups, colors, and note counts.", Schema(new()), _ => ["groups"]),
            Make(path!, ToolSafety.ReadOnly, "killernotes_tags", "List tags, colors, and note counts.", Schema(new()), _ => ["tags"]),
            Make(path!, ToolSafety.ReadOnly, "killernotes_backlinks", "List notes that link to a note.", Schema(new() { ["id"] = Id(), ["limit"] = Integer(1, 50, 20) }, "id"), i => ["backlinks", Num(i, "id"), "--limit", Num(i, "limit", 20)]),
            Make(path!, ToolSafety.ReadOnly, "killernotes_links", "List links from a note and whether each target exists.", Schema(new() { ["id"] = Id(), ["limit"] = Integer(1, 50, 20) }, "id"), i => ["links", Num(i, "id"), "--limit", Num(i, "limit", 20)]),
            Make(path!, ToolSafety.ReadOnly, "killernotes_history", "List saved versions for a note.", Schema(new() { ["id"] = Id(), ["limit"] = Integer(1, 50, 20) }, "id"), i => ["history", Num(i, "id"), "--limit", Num(i, "limit", 20)]),
            Make(path!, ToolSafety.ReadOnly, "killernotes_stats", "Return note, group, tag, link, history, trash, pin, and Markdown counts.", Schema(new()), _ => ["stats"]),
            Make(path!, ToolSafety.Additive, "killernotes_create", $"Create a Markdown note of up to {limitText} characters in the open KillerNotes vault.", Schema(new() { ["title"] = Text(240), ["content"] = Text(contentLimit), ["group"] = Text(240), ["tags"] = Text(1000), ["titleColor"] = Color() }, "title", "content"), i => Optional(["create", "--title", Str(i, "title"), "--content", Str(i, "content")], i, ("group", "--group"), ("tags", "--tags"), ("titleColor", "--title-color"))),
            Make(path!, ToolSafety.Destructive, "killernotes_update", $"Update a note's title, Markdown content of up to {limitText} characters, group, tags, or title color.", Schema(new() { ["id"] = Id(), ["title"] = Text(240), ["content"] = Text(contentLimit), ["group"] = Text(240, true), ["tags"] = Text(1000, true), ["titleColor"] = Color(true) }, "id"), i => Optional(["update", "--id", Num(i, "id")], i, ("title", "--title"), ("content", "--content"), ("group", "--group"), ("tags", "--tags"), ("titleColor", "--title-color"))),
            Make(path!, ToolSafety.Additive, "killernotes_create_group", "Create a note group and optionally set its color.", Schema(new() { ["name"] = Text(240), ["parent"] = Text(240), ["color"] = Color() }, "name"), i => Optional(["create-group", "--name", Str(i, "name")], i, ("parent", "--parent"), ("color", "--color"))),
            Make(path!, ToolSafety.Destructive, "killernotes_set_group_color", "Set or clear a note group color.", Schema(new() { ["name"] = Text(240), ["color"] = Color(true) }, "name", "color"), i => ["set-group-color", "--name", Str(i, "name"), "--color", Str(i, "color")]),
            Make(path!, ToolSafety.Destructive, "killernotes_set_title_color", "Set or clear a note title color.", Schema(new() { ["id"] = Id(), ["color"] = Color(true) }, "id", "color"), i => ["set-title-color", "--id", Num(i, "id"), "--color", Str(i, "color")]),
            Make(path!, ToolSafety.Additive, "killernotes_import_image", "Save a local image as a new rich KillerNotes note.", Schema(new() { ["path"] = PathValue("Absolute path to a local image"), ["group"] = Text(240) }, "path"), i => Optional(["import-image", "--path", Str(i, "path")], i, ("group", "--group"))),
            Make(path!, ToolSafety.Additive, "killernotes_export", "Export a note to a new TXT, Markdown, HTML, RTF, or KNOTE file. Its absolute output path can be passed to another Killer app.", Schema(new() { ["id"] = Id(), ["output"] = PathValue("Absolute path for a new .txt, .md, .html, .rtf, or .knote file") }, "id", "output"), i => ["export", "--id", Num(i, "id"), "--output", Str(i, "output")]),
        ];
        tools.AddRange(ExtraTools(path!, help.StandardOutput));
        return tools;
    }

    private static IEnumerable<AppAdapter> ExtraTools(string path, string help)
    {
        var supported = help.Split([' ', '\r', '\n', '|'], StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var tools = new List<(string Command, AppAdapter Tool)>();
        void Add(ToolSafety safety, string command, string name, string description, JsonObject schema, Func<JsonElement, List<string>> arguments) =>
            tools.Add((command, Make(path, safety, "killernotes_" + name, description, schema, arguments)));
        Add(ToolSafety.ReadOnly, "templates", "templates", "List note templates in the open, unlocked vault.", Schema(new()), _ => ["templates"]);
        Add(ToolSafety.ReadOnly, "trash-list", "trash_list", "List recoverable notes in the vault trash.", Schema(new()), _ => ["trash-list"]);
        Add(ToolSafety.ReadOnly, "tag-definitions", "tag_definitions", "List defined tags and their colors.", Schema(new()), _ => ["tag-definitions"]);
        Add(ToolSafety.ReadOnly, "version-get", "version_get", "Read a saved version of one note without restoring it.", Schema(new() { ["id"] = Id(), ["versionId"] = Id() }, "id", "versionId"), i => ["version-get", "--id", Num(i, "id"), "--version-id", Num(i, "versionId")]);
        Add(ToolSafety.Additive, "create-from-template", "create_from_template", "Create a new note from a template, with an optional title and group.", Schema(new() { ["templateId"] = Id(), ["title"] = Text(240), ["group"] = Text(240) }, "templateId"), i => Optional(["create-from-template", "--template-id", Num(i, "templateId")], i, ("title", "--title"), ("group", "--group")));
        Add(ToolSafety.Additive, "today", "today", "Create or open today's daily note in the unlocked vault.", Schema(new()), _ => ["today"]);
        foreach (string command in new[] { "restore", "pin", "unpin" })
            Add(command == "restore" ? ToolSafety.Additive : ToolSafety.Destructive, command, command, command == "restore" ? "Restore one recoverable note from trash." : command == "pin" ? "Pin one note." : "Unpin one note.", Schema(new() { ["id"] = Id() }, "id"), i => [command, "--id", Num(i, "id")]);
        Add(ToolSafety.Destructive, "version-restore", "version_restore", "Restore a saved version over a note's current content. Check the requested version first.", Schema(new() { ["id"] = Id(), ["versionId"] = Id() }, "id", "versionId"), i => ["version-restore", "--id", Num(i, "id"), "--version-id", Num(i, "versionId")]);
        Add(ToolSafety.Destructive, "rename-group", "rename_group", "Rename a note group and preserve its contents.", Schema(new() { ["name"] = Text(240), ["newName"] = Text(240) }, "name", "newName"), i => ["rename-group", "--name", Str(i, "name"), "--new-name", Str(i, "newName")]);
        Add(ToolSafety.Additive, "create-tag", "create_tag", "Create a tag definition with an optional color.", Schema(new() { ["name"] = Text(240), ["color"] = Color() }, "name"), i => Optional(["create-tag", "--name", Str(i, "name")], i, ("color", "--color")));
        Add(ToolSafety.Destructive, "rename-tag", "rename_tag", "Rename a tag definition and update the notes using it.", Schema(new() { ["name"] = Text(240), ["newName"] = Text(240) }, "name", "newName"), i => ["rename-tag", "--name", Str(i, "name"), "--new-name", Str(i, "newName")]);
        Add(ToolSafety.Destructive, "set-tag-color", "set_tag_color", "Set a tag's color, or clear it with an empty color.", Schema(new() { ["name"] = Text(240), ["color"] = Color(true) }, "name", "color"), i => ["set-tag-color", "--name", Str(i, "name"), "--color", Str(i, "color")]);
        foreach (string command in new[] { "template-group", "daily-group" })
            Add(ToolSafety.Destructive, command, command.Replace('-', '_'), command == "template-group" ? "Read or set the templates group. An empty name clears the setting." : "Read or set the daily notes group. An empty name clears the setting.", Schema(new() { ["name"] = Text(240, true) }), i => Optional([command], i, ("name", "--name")));
        Add(ToolSafety.Destructive, "trash", "trash", "Move one note to the vault trash. killernotes_restore brings it back. Permanent deletion is only possible in KillerNotes itself.", Schema(new() { ["id"] = Id() }, "id"), i => ["trash", "--id", Num(i, "id")]);
        Add(ToolSafety.Destructive, "convert", "convert", "Convert one note between Markdown and rich text. KillerNotes saves a version first, and refuses a conversion that would lose formatting, naming what would be lost, unless allowLoss is true.",
            Schema(new() { ["id"] = Id(), ["format"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("markdown", "rich") }, ["allowLoss"] = Boolean() }, "id", "format"), i => Flag(["convert", "--id", Num(i, "id"), "--format", Str(i, "format")], i, "allowLoss", "--allow-loss"));
        Add(ToolSafety.Additive, "export-all", "export_all", "Export every note outside the trash to files in a new folder. The exported files are not encrypted, even when the vault is. Use killernotes_backup_now for a backup.",
            Schema(new() { ["outputFolder"] = PathValue("Absolute path for a new folder") }, "outputFolder"), i => ["export-all", "--output", Str(i, "outputFolder")]);
        Add(ToolSafety.Additive, "import-folder", "import_folder", "Import the Markdown files in a local folder and its subfolders as new notes, skipping ones imported before. Set dryRun first to see what would be added. count is the number of notes.",
            Schema(new() { ["path"] = PathValue("Absolute path to a local folder of .md files"), ["dryRun"] = Boolean() }, "path"), i => Flag(["import-folder", "--path", Str(i, "path")], i, "dryRun", "--dry-run"));
        Add(ToolSafety.Additive, "backup-now", "backup_now", "Back up the open vault to a new .kndb file, with the same password when it has one.",
            Schema(new() { ["output"] = PathValue("Absolute path for a new .kndb file") }, "output"), i => ["backup-now", "--output", Str(i, "output")]);
        return tools.Where(item => supported.Contains(item.Command)).Select(item => item.Tool);
    }

    private static AppAdapter Make(string path, ToolSafety safety, string name, string description, JsonObject schema, Func<JsonElement, List<string>> args) => new(new RuntimeTool(safety, name, description, schema), async (input, token) =>
    {
        if (Problem(input, schema) is { } problem) return new AppCallResult(problem, true);
        if (name == "killernotes_search" && Str(input, "query").StartsWith("--", StringComparison.Ordinal))
            return new AppCallResult("query must not start with --", true);
        if (name == "killernotes_import_folder" && AgentPaths.RecursiveReadRefusal(Str(input, "path")) is { } refusal) return new AppCallResult(refusal, true);
        if (NotesContent.AvailabilityRefusal(path) is { } unavailable) return new AppCallResult(unavailable, true);
        var arguments = args(input);
        string? folder = null;
        bool dispatched = false;
        try
        {
            // Text too long for a command line goes to KillerNotes in a file.
            int index = -1;
            if (name is "killernotes_create" or "killernotes_update")
                for (int flag = 1; flag + 1 < arguments.Count; flag += 2)
                    if (arguments[flag] == "--content") { index = flag; break; }
            if (index >= 0)
            {
                var prepared = await NotesContent.ArgumentsAsync(path, arguments[index + 1], token,
                    arguments.Where((_, position) => position != index && position != index + 1)).ConfigureAwait(false);
                if (prepared.Error is not null) return new AppCallResult(prepared.Error, true);
                arguments.RemoveRange(index, 2);
                arguments.InsertRange(index, prepared.Arguments);
                folder = prepared.Folder;
            }
            token.ThrowIfCancellationRequested();
            dispatched = true;
            // One UTF-16 code unit can occupy six characters in an escaped JSON string.
            int responseLimit = name switch
            {
                "killernotes_get" => 65536 + 6 * 50000,
                "killernotes_version_get" => 65536 + 6 * NotesContent.NoteLimit,
                _ => 65536,
            };
            var r = await Run(path, arguments, token, responseLimit, Deadline(name)).ConfigureAwait(false);
            if (r.ExitCode != 0 || r.OutputExceeded) return new AppCallResult(Error(r), true);
            using var doc = JsonDocument.Parse(r.StandardOutput);
            return new AppCallResult(doc.RootElement.GetRawText());
        }
        catch (Exception ex) when (dispatched && !safety.IsReadOnly && ex is TimeoutException or OperationCanceledException)
        { return new AppCallResult("KillerNotes outcome unknown. Check the note before retrying; the command may already have run.", true); }
        catch (Exception ex) when (ex is JsonException or TimeoutException or InvalidOperationException or IOException or UnauthorizedAccessException) { return new AppCallResult(Limit(ex.Message), true); }
        finally { NotesContent.Delete(folder); }
    });

    /// <summary>A little longer than KillerNotes itself waits, which is 10 minutes for a whole notepad and 30 seconds for the rest.</summary>
    internal static TimeSpan Deadline(string name) => name is "killernotes_export_all" or "killernotes_import_folder" ? TimeSpan.FromSeconds(610) : TimeSpan.FromSeconds(40);
    private static List<string> Flag(List<string> args, JsonElement input, string property, string flag) { if (input.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True) args.Add(flag); return args; }
    private static JsonObject Boolean() => new() { ["type"] = "boolean", ["default"] = false };
    private static Task<ProcessResult> Run(string path, IEnumerable<string> args, CancellationToken token, int responseLimit = 65536, TimeSpan? deadline = null) { var prefix = path.EndsWith("KillerNotes.exe", StringComparison.OrdinalIgnoreCase) ? new[] { "--cli" } : Array.Empty<string>(); return ProcessRunner.RunAsync(path, prefix.Concat(args), deadline ?? TimeSpan.FromSeconds(40), responseLimit, token); }
    private static List<string> Optional(List<string> args, JsonElement input, params (string Property, string Flag)[] options) { foreach (var o in options) if (input.TryGetProperty(o.Property, out var v) && v.ValueKind == JsonValueKind.String) args.AddRange([o.Flag, v.GetString()!]); return args; }
    private static JsonObject Schema(JsonObject properties, params string[] required) { var value = new JsonObject { ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false }; if (required.Length > 0) value["required"] = new JsonArray(required.Select(item => JsonValue.Create(item)).ToArray()); return value; }
    private static JsonObject Text(int max, bool empty = false) => new() { ["type"] = "string", ["minLength"] = empty ? 0 : 1, ["maxLength"] = max };
    private static JsonObject Color(bool empty = false) => new() { ["type"] = "string", ["minLength"] = empty ? 0 : 1, ["maxLength"] = 32, ["description"] = "Named color or #RRGGBB. Use an empty string to clear when allowed." };
    private static JsonObject Id() => Integer(1, int.MaxValue);
    private static JsonObject Integer(int min, int max, int? fallback = null) { var v = new JsonObject { ["type"] = "integer", ["minimum"] = min, ["maximum"] = max }; if (fallback.HasValue) v["default"] = fallback; return v; }
    private static JsonObject PathValue(string description) => new() { ["type"] = "string", ["minLength"] = 3, ["maxLength"] = 1024, ["description"] = description };
    /// <summary>Returns null when the arguments fit the tool, otherwise what is wrong with them. KillerNotes counts
    /// text the way Windows does, where most emoji are two characters, so a title can pass the published schema and still be too long.</summary>
    private static string? Problem(JsonElement input, JsonObject schema)
    {
        const string invalid = "Invalid KillerNotes tool arguments";
        if (input.ValueKind != JsonValueKind.Object || schema["properties"] is not JsonObject properties) return invalid;
        foreach (var item in input.EnumerateObject())
            if (!properties.ContainsKey(item.Name)) return $"{invalid}: {item.Name} is not accepted";
        if (schema["required"] is JsonArray required)
            foreach (var item in required)
                if (!input.TryGetProperty(item!.GetValue<string>(), out _)) return $"{invalid}: {item.GetValue<string>()} is required";
        foreach (var item in input.EnumerateObject())
        {
            if (properties[item.Name] is not JsonObject rule || rule["type"] is null) return invalid;
            string type = rule["type"]!.GetValue<string>();
            if (type == "string")
            {
                if (item.Value.ValueKind != JsonValueKind.String) return $"{invalid}: {item.Name} must be text";
                if (rule["enum"] is JsonArray choices && !choices.Any(choice => choice!.GetValue<string>() == item.Value.GetString())) return $"{invalid}: {item.Name} must be {string.Join(" or ", choices.Select(choice => choice!.GetValue<string>()))}";
                int length = item.Value.GetString()!.Length;
                if (rule["minLength"] is JsonValue min && length < min.GetValue<int>()) return $"{invalid}: {item.Name} must be at least {min.GetValue<int>()} characters";
                if (rule["maxLength"] is JsonValue max && length > max.GetValue<int>()) return $"{invalid}: {item.Name} must be at most {max.GetValue<int>()} characters, and most emoji count as two";
            }
            else if (type == "integer")
            {
                if (item.Value.ValueKind != JsonValueKind.Number || !item.Value.TryGetInt32(out int number)) return $"{invalid}: {item.Name} must be a whole number";
                if (rule["minimum"] is JsonValue min && number < min.GetValue<int>() || rule["maximum"] is JsonValue max && number > max.GetValue<int>()) return $"{invalid}: {item.Name} is out of range";
            }
            else if (type == "boolean" && item.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return $"{invalid}: {item.Name} must be true or false";
        }
        return null;
    }
    private static string Str(JsonElement input, string name) => input.GetProperty(name).GetString()!;
    private static string Num(JsonElement input, string name, int fallback = 0) => input.TryGetProperty(name, out var v) ? v.GetRawText() : fallback.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private static bool IsFile(string? path) { try { return !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) && File.Exists(path); } catch { return false; } }
    private static string Error(ProcessResult r) => Limit(string.IsNullOrWhiteSpace(r.StandardError) ? "KillerNotes command failed" : r.StandardError.Trim());
    private static string Limit(string value) => value.Length <= 1024 ? value : value[..1024];
}
