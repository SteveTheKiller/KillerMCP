using System.Text.Json;
using KillerMCP.Services;

namespace KillerMCP.Services.Mcp;

/// <summary>
/// What one client connection sees in tools/list. By default only the discovery tools are listed and the client
/// loads groups or single tools as it needs them; with --all-tools or KILLERMCP_ALL_TOOLS=1 every tool is listed.
/// Every installed tool can still be called directly whether or not it is listed.
/// </summary>
internal sealed class ToolSession(bool allTools)
{
    private readonly object gate = new();
    private readonly HashSet<string> loaded = new(StringComparer.Ordinal);

    public bool AllTools { get; } = allTools;

    public static bool AllToolsRequested(IEnumerable<string> arguments, Func<string, string?> environment) =>
        arguments.Contains("--all-tools", StringComparer.Ordinal) || environment("KILLERMCP_ALL_TOOLS") == "1";

    public static readonly object[] DiscoveryDefinitions =
    [
        Tool(ToolSafety.ReadOnly, "killermcp_list_groups", "List the KillerMCP tool groups on this computer with how many tools each has and how many are loaded. Load a group with killermcp_load_tools.",
            new { }, []),
        Tool(ToolSafety.ReadOnly, "killermcp_find_tools", "Search every installed KillerMCP tool by words in its name, description, group or the values it takes, optionally inside one group. Returns names, groups and descriptions.",
            new
            {
                query = new { type = "string", minLength = 1, maxLength = 200, description = "What you want to do, in plain words" },
                group = new { type = "string", maxLength = 64, description = "Only search this group, as killermcp_list_groups names it" },
                limit = new { type = "integer", minimum = 1, maximum = 50, @default = 15, description = "Most results to return" },
            }, ["query"]),
        Tool(ToolSafety.ReadOnly, "killermcp_describe_tool", "Show one KillerMCP tool in full: every argument it takes, what it can change, and how to run it without loading it.",
            new { name = new { type = "string", minLength = 1, maxLength = 128, description = "Tool to describe, as killermcp_find_tools names it" } }, ["name"]),
        Tool(ToolSafety.ReadOnly, "killermcp_load_tools", "Add groups or single tools to this session's tool list, or take them off with unload. The client is told the list changed. If it doesn't show the new tools, see what they take with killermcp_describe_tool and run them with killermcp_run_readonly or killermcp_run_tool.",
            new
            {
                groups = new { type = "array", maxItems = 20, items = new { type = "string", maxLength = 64 }, description = "Group ids to load, as killermcp_list_groups names them" },
                tools = new { type = "array", maxItems = 200, items = new { type = "string", maxLength = 128 }, description = "Single tool names to load" },
                replace = new { type = "boolean", @default = false, description = "Clear the loaded tools first, so only these stay loaded" },
                unload = new { type = "boolean", @default = false, description = "Take these groups and tools off the list instead of adding them" },
            }, []),
        // The tools these two run may reach past this computer, so both say they can.
        Tool(ToolSafety.ReadOnlyOpenWorld, "killermcp_run_readonly", "Run any installed read-only KillerMCP tool by name without loading it first. Tools that change files, settings or apps are refused; use killermcp_run_tool for those.",
            new
            {
                name = new { type = "string", minLength = 1, maxLength = 128, description = "Tool to run" },
                arguments = new { type = "object", description = "That tool's arguments" },
            }, ["name"]),
        Tool(ToolSafety.DestructiveOpenWorld, "killermcp_run_tool", "Run any installed KillerMCP tool by name without loading it first, including tools that change files, settings or apps.",
            new
            {
                name = new { type = "string", minLength = 1, maxLength = 128, description = "Tool to run" },
                arguments = new { type = "object", description = "That tool's arguments" },
            }, ["name"]),
    ];

    private static object Tool(ToolSafety safety, string name, string description, object properties, string[] required) => new
    {
        name,
        description,
        inputSchema = new { type = "object", properties, required, additionalProperties = false },
        annotations = safety.Annotations,
    };

    public static string NameOf(object tool) => (string)tool.GetType().GetProperty("name")!.GetValue(tool)!;

    // What the tool's own list entry declares. An entry that declares nothing is not read-only.
    private static bool IsReadOnly(object tool) => Hint(tool, "readOnlyHint");

    private static bool Hint(object tool, string name) =>
        tool.GetType().GetProperty("annotations")?.GetValue(tool) is { } hints
        && hints.GetType().GetProperty(name)?.GetValue(hints) is true;

    /// <summary>Above this many listed tools some clients slow down or refuse the list, so a load warns.</summary>
    public const int ActiveToolWarning = 90;

    private static readonly JsonElement EmptyArguments = JsonDocument.Parse("{}").RootElement.Clone();

    private static readonly HashSet<string> DiscoveryNames = new(DiscoveryDefinitions.Select(NameOf), StringComparer.Ordinal);
    private static readonly Dictionary<string, JsonElement> DiscoverySchemas = DiscoveryDefinitions.ToDictionary(
        NameOf, tool => JsonSerializer.SerializeToElement(tool.GetType().GetProperty("inputSchema")!.GetValue(tool)), StringComparer.Ordinal);

    public static bool Handles(string? name) => name is "killermcp_list_groups" or "killermcp_find_tools" or "killermcp_describe_tool" or "killermcp_load_tools";

    public static bool IsDiscoveryTool(string? name) => name is not null && DiscoveryNames.Contains(name);

    public static bool IsRunner(string? name) => name is "killermcp_run_readonly" or "killermcp_run_tool";

    /// <summary>
    /// Turns a runner call into the plain tools/call params of the tool it names, so that call gets every check a
    /// direct call gets. Returns a refusal instead when the runner may not run it.
    /// </summary>
    public static string? RunnerTarget(string runner, JsonElement arguments, object[] catalog, out JsonElement call)
    {
        call = default;
        if (ToolSchema.Validate(arguments, DiscoverySchemas[runner]) is { } problem) return "Invalid arguments: " + problem;
        var name = arguments.GetProperty("name").GetString()!;
        if (IsDiscoveryTool(name)) return $"{runner} runs other KillerMCP tools; call {name} directly.";
        if (catalog.FirstOrDefault(tool => NameOf(tool) == name) is not { } target) return $"Unknown tool: {name}. killermcp_find_tools shows what is installed.";
        if (runner == "killermcp_run_readonly" && !IsReadOnly(target))
            // KillerScan's checks change nothing, but other devices see them.
            return (name.StartsWith("killerscan_", StringComparison.Ordinal) && Hint(target, "openWorldHint") ? $"{name} sends traffic over the network" : $"{name} can change files, settings or apps")
                + ", so killermcp_run_readonly will not run it. Use killermcp_run_tool, which asks the client for approval.";
        var inner = arguments.TryGetProperty("arguments", out var given) ? given : EmptyArguments;
        call = JsonSerializer.SerializeToElement(new { name, arguments = inner });
        return null;
    }

    /// <summary>
    /// Answers the list, find and load tools. Changed is true when the listed tools are different afterwards, which
    /// is when the client should be told to read the list again.
    /// </summary>
    public object Call(string name, JsonElement arguments, object[] catalog, out bool changed)
    {
        changed = false;
        if (ToolSchema.Validate(arguments, DiscoverySchemas[name]) is { } problem) return Error("Invalid arguments: " + problem);
        var members = Members(catalog);
        return name switch
        {
            "killermcp_list_groups" => ListGroups(members),
            "killermcp_find_tools" => FindTools(arguments, catalog, members),
            "killermcp_describe_tool" => Describe(arguments.GetProperty("name").GetString()!, catalog),
            _=> Load(arguments, members, out changed),
        };
    }

    // Group id to member names, in catalog order. A tool no group claims is left out of discovery, never fatal.
    private static Dictionary<string, List<string>> Members(object[] catalog)
    {
        var members = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var tool in catalog)
        {
            var name = NameOf(tool);
            if (ToolGroups.IsCore(name)) continue;
            IReadOnlyList<string> groups;
            try { groups = ToolGroups.GroupsFor(name); }
            catch (InvalidOperationException)
            {
                Console.Error.WriteLine("KillerMCP discovery: no group for " + name);
                continue;
            }
            foreach (var group in groups)
            {
                if (!members.TryGetValue(group, out var list)) members[group] = list = [];
                list.Add(name);
            }
        }
        return members;
    }

    private static object Describe(string name, object[] catalog)
    {
        if (catalog.Concat(DiscoveryDefinitions).FirstOrDefault(tool => NameOf(tool) == name) is not { } target)
            return Error($"Unknown tool: {name}. killermcp_find_tools shows what is installed.");
        object? Part(string part) => target.GetType().GetProperty(part)?.GetValue(target);
        var runner = IsDiscoveryTool(name) ? "Call it by its own name." : IsReadOnly(target) ? "killermcp_run_readonly" : "killermcp_run_tool";
        return new { name, description = Part("description"), inputSchema = Part("inputSchema"), annotations = Part("annotations"), runWith = runner };
    }

    private object ListGroups(Dictionary<string, List<string>> members)
    {
        lock (gate)
        {
            return new
            {
                groups = ToolGroups.Definitions.Where(group => members.ContainsKey(group.Id)).Select(group => new
                {
                    id = group.Id,
                    title = group.Title,
                    description = group.Description,
                    tools = members[group.Id].Count,
                    loaded = members[group.Id].Count(loaded.Contains),
                }).ToArray(),
                listed = ListedCountLocked(),
            };
        }
    }

    private static object FindTools(JsonElement arguments, object[] catalog, Dictionary<string, List<string>> members)
    {
        var query = arguments.GetProperty("query").GetString()!;
        if (string.IsNullOrWhiteSpace(query)) return Error("Give at least one word to search for.");
        var group = arguments.TryGetProperty("group", out var given) ? given.GetString() : null;
        var limit = arguments.TryGetProperty("limit", out var max) ? max.GetInt32() : 15;
        if (group is not null && !members.ContainsKey(group)) return Error($"Unknown group: {group}. killermcp_list_groups lists the groups on this computer.");
        var groupsOf = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (id, names) in members)
            foreach (var name in names)
            {
                if (!groupsOf.TryGetValue(name, out var list)) groupsOf[name] = list = [];
                list.Add(id);
            }
        var descriptions = catalog.ToDictionary(NameOf, tool => (string?)tool.GetType().GetProperty("description")?.GetValue(tool) ?? "", StringComparer.Ordinal);
        var titles = ToolGroups.Definitions.ToDictionary(info => info.Id, info => info.Title + " " + info.Description, StringComparer.Ordinal);
        var matches = ToolSearch.Rank(query, [.. catalog.Select(tool => new ToolSearch.Searched(NameOf(tool), descriptions[NameOf(tool)], FixedValues(tool),
                string.Join(' ', groupsOf.GetValueOrDefault(NameOf(tool), []).Select(id => titles.GetValueOrDefault(id, "")))))])
            .Where(name => groupsOf.TryGetValue(name, out var ids) && (group is null || ids.Contains(group)))
            .Take(limit)
            .Select(name => new { name, groups = groupsOf[name], description = descriptions[name] })
            .ToArray();
        return new { tools = matches, note = "Call any of these directly, or load them with killermcp_load_tools to list them. killermcp_describe_tool shows what one takes." };
    }

    /// <summary>The words a tool's own arguments are limited to, such as the checks of killerbench_check.</summary>
    private static string[] FixedValues(object tool)
    {
        if (tool.GetType().GetProperty("inputSchema")?.GetValue(tool) is not { } given) return [];
        var schema = JsonSerializer.SerializeToElement(given);
        if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object) return [];
        return [.. properties.EnumerateObject()
            .Where(property => property.Value.ValueKind == JsonValueKind.Object && property.Value.TryGetProperty("enum", out var words) && words.ValueKind == JsonValueKind.Array)
            .SelectMany(property => property.Value.GetProperty("enum").EnumerateArray())
            .Where(word => word.ValueKind == JsonValueKind.String).Select(word => word.GetString()!)];
    }

    private object Load(JsonElement arguments, Dictionary<string, List<string>> members, out bool changed)
    {
        changed = false;
        var groups = Strings(arguments, "groups");
        var tools = Strings(arguments, "tools");
        var replace = arguments.TryGetProperty("replace", out var r) && r.GetBoolean();
        var unload = arguments.TryGetProperty("unload", out var u) && u.GetBoolean();
        if (groups.Length == 0 && tools.Length == 0 && !replace) return Error("Name at least one group or tool to load.");
        // In all-tools mode everything is listed already, so nothing changes and no notice is owed.
        if (AllTools) return new { note = "Every tool is already listed in this session." };
        // Core tools are always listed, so naming one is not an error and changes nothing.
        tools = [.. tools.Where(tool => !ToolGroups.IsCore(tool) && !IsDiscoveryTool(tool))];
        var known = members.Values.SelectMany(list => list).ToHashSet(StringComparer.Ordinal);
        var unknownGroups = groups.Where(group => !members.ContainsKey(group)).ToArray();
        // Taking off something that is not there is already done.
        var unknownTools = unload ? [] : tools.Where(tool => !known.Contains(tool)).ToArray();
        if (unknownGroups.Length > 0 || unknownTools.Length > 0)
            return Error("Not installed on this computer: " + string.Join(", ", unknownGroups.Concat(unknownTools)) + ". killermcp_list_groups and killermcp_find_tools show what is.");
        var named = groups.SelectMany(group => members[group]).Concat(tools.Where(known.Contains)).ToHashSet(StringComparer.Ordinal);
        lock (gate)
        {
            var before = loaded.ToHashSet(StringComparer.Ordinal);
            if (replace) loaded.Clear();
            if (unload) loaded.ExceptWith(named);
            else loaded.UnionWith(named);
            changed = !before.SetEquals(loaded);
            var listed = ListedCountLocked();
            var warning = listed > ActiveToolWarning
                ? $"{listed} tools are listed now. Some clients slow down or refuse more than {ActiveToolWarning}; load with replace: true or name single tools to keep the list short."
                : null;
            var answer = new Dictionary<string, object> { ["listed"] = listed, ["loaded"] = loaded.Order(StringComparer.Ordinal).ToArray() };
            // Whether and when a new tool shows up is the client's doing, so the answer names the way that always works.
            if (!unload && named.Count > 0) answer["next"] = "Call these tools by their own names. If your client doesn't show them, killermcp_describe_tool says what each one takes. Run them with killermcp_run_readonly or killermcp_run_tool, which need no loading.";
            if (warning is not null) answer["warning"] = warning;
            return answer;
        }
    }

    /// <summary>What the initialize instructions add, so an agent knows how to reach tools that are not listed yet.</summary>
    // Installed apps can still be loading when a client initializes, so only the fixed categories are named here.
    public string Instruction() => AllTools ? "" :
        " Only the discovery tools are listed at first. Groups: windows, network, conversion, web, text, crypto, development, photography, images_and_videos, one per installed Killer app, and workflows; killermcp_list_groups shows which are on this computer."
        + " Use killermcp_find_tools or killermcp_list_groups to look, killermcp_load_tools to list a group, or killermcp_run_readonly and killermcp_run_tool to run any tool by name.";

    private int ListedCountLocked() => DiscoveryDefinitions.Length + 1 + loaded.Count;

    private static string[] Strings(JsonElement arguments, string property) =>
        arguments.TryGetProperty(property, out var list) ? [.. list.EnumerateArray().Select(item => item.GetString()!).Distinct(StringComparer.Ordinal)] : [];

    private static object Error(string text) => new DiscoveryError(text);

    public sealed record DiscoveryError(string Text);

    /// <summary>The tools this session lists: everything in all-tools mode, otherwise the core tools and what was loaded.</summary>
    public object[] Listed(object[] catalog)
    {
        if (AllTools) return [.. catalog, .. DiscoveryDefinitions];
        lock (gate)
        {
            return [.. DiscoveryDefinitions, .. catalog.Where(tool =>
            {
                var name = NameOf(tool);
                return name == "killermcp_update_status" || loaded.Contains(name);
            })];
        }
    }
}
