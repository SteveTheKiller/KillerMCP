using System.Text.Json;
using System.Text.Json.Nodes;
using KillerMCP;
using KillerMCP.Features.Tools;
using KillerMCP.Models;
using KillerMCP.Services.Mcp;

// Progressive tool discovery checks (vertical slices: catalog grouping, dynamic loading, fallback runners).
internal static class ProgressiveDiscoveryChecks
{
    public static async Task RunAsync()
    {
        CatalogAndGroupingChecks();
        await Task.CompletedTask;
        Console.WriteLine("PASS: progressive tool discovery checks.");
    }

    private static void CatalogAndGroupingChecks()
    {
        var failures = new List<string>();
        var expectedBuiltInGroups = new[]
        {
            "windows", "network", "conversion", "web", "text",
            "crypto", "development", "photography", "images_and_videos",
        };

        // Every built-in tool must belong to either the core discovery set or one of the 9 killertools.net categories.
        var builtInNames = BuiltInTools.Definitions
            .Select(tool => (string)tool.GetType().GetProperty("name")!.GetValue(tool)!)
            .ToArray();
        foreach (var name in builtInNames)
        {
            if (ToolGroups.IsCore(name)) continue;
            var groups = ToolGroups.GroupsFor(name);
            if (groups.Count == 0) failures.Add("Built-in tool has no group: " + name);
            foreach (var group in groups)
                if (!expectedBuiltInGroups.Contains(group, StringComparer.Ordinal))
                    failures.Add($"Built-in tool {name} mapped to unexpected group {group}.");
        }

        // open_browser_companion_local must be included when either web or images_and_videos is loaded.
        var companionGroups = ToolGroups.GroupsFor("open_browser_companion_local");
        if (!companionGroups.Contains("web", StringComparer.Ordinal) || !companionGroups.Contains("images_and_videos", StringComparer.Ordinal))
            failures.Add("open_browser_companion_local must belong to both web and images_and_videos.");

        // With no adapters installed, only the 9 killertools.net categories appear (no uninstalled app groups).
        var emptySummary = ToolGroups.AvailableGroups(builtInNames, []);
        var emptyIds = emptySummary.Select(group => group.Id).ToArray();
        if (!expectedBuiltInGroups.SequenceEqual(emptyIds, StringComparer.Ordinal))
            failures.Add("Expected exact 9 killertools.net categories without apps, got: " + string.Join(", ", emptyIds));

        // With adapters installed, their app groups and workflows appear; uninstalled apps stay hidden.
        var sampleAdapters = new[]
        {
            "killerpdf_merge", "killernotes_search", "killer_create_pdf", "killernotes_export_pdf", "killerbench_save_scan_note",
        };
        var withApps = ToolGroups.AvailableGroups(builtInNames, sampleAdapters);
        var withAppIds = withApps.Select(group => group.Id).ToArray();
        foreach (var present in new[] { "killerpdf", "killernotes", "workflows" })
            if (!withAppIds.Contains(present, StringComparer.Ordinal)) failures.Add("Missing installed group: " + present);
        foreach (var absent in new[] { "killerscan", "killershell", "killendar", "killerbench", "killershot" })
            if (withAppIds.Contains(absent, StringComparer.Ordinal)) failures.Add("Uninstalled app group leaked: " + absent);

        // Workflow tools map to workflows, not their source app group.
        foreach (var workflow in new[] { "killer_create_pdf", "killernotes_export_pdf", "killerbench_save_scan_note", "killerpdf_save_text_as_note" })
            if (!ToolGroups.GroupsFor(workflow).SequenceEqual(["workflows"], StringComparer.Ordinal))
                failures.Add("Workflow tool mapped outside workflows: " + workflow);

        // Every discovery and runner core tool has exact ToolSafety annotations.
        AssertSafety("killermcp_list_groups", readOnly: true, destructive: false, openWorld: false, failures);
        AssertSafety("killermcp_find_tools", readOnly: true, destructive: false, openWorld: false, failures);
        AssertSafety("killermcp_load_tools", readOnly: true, destructive: false, openWorld: false, failures);
        AssertSafety("killermcp_run_readonly", readOnly: true, destructive: false, openWorld: true, failures);
        AssertSafety("killermcp_run_tool", readOnly: false, destructive: true, openWorld: true, failures);
        AssertSafety("killermcp_update_status", readOnly: true, destructive: false, openWorld: true, failures);

        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
    }

    private static void AssertSafety(string name, bool readOnly, bool destructive, bool openWorld, List<string> failures)
    {
        var safety = JsonSerializer.SerializeToElement(ToolSafety.For(name));
        if (safety.GetProperty("readOnlyHint").GetBoolean() != readOnly
            || safety.GetProperty("destructiveHint").GetBoolean() != destructive
            || safety.GetProperty("openWorldHint").GetBoolean() != openWorld)
            failures.Add($"Unexpected ToolSafety for {name}: {safety.GetRawText()}");
    }
}
