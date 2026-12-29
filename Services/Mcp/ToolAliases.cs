using System.Text.Json;
using System.Text.Json.Nodes;

namespace KillerMCP.Services.Mcp;

/// <summary>
/// Related tools name the same thing differently, such as path and root, so a tool also takes the name its siblings
/// use. The schema shows one name, and everything after this sees only that one.
/// </summary>
internal static class ToolAliases
{
    private static readonly Dictionary<string, (string Alias, string Name)[]> Aliases = new(StringComparer.Ordinal)
    {
        ["killershell_search_files"] = [("path", "root"), ("pattern", "name")],
        ["killershell_list_directory"] = [("root", "path")],
        ["killershell_storage_report"] = [("root", "path")],
        ["killershell_export_directory_pdf"] = [("root", "path")],
        ["killershell_save_directory_note"] = [("root", "path")],
        ["lookup_mac_vendor"] = [("mac", "macAddress")],
        ["generate_ipv6_ula"] = [("mac", "macAddress")],
        ["killerscan_mac_vendor"] = [("macAddress", "mac")],
        ["killerscan_watch_hosts"] = [("intervalSeconds", "interval")],
        ["lookup_domain_dns"] = [("domain", "name")],
        ["lookup_domain_rdap"] = [("name", "domain")],
    };

    /// <summary>The arguments under the names the schema has. When both names are given, the wrong one stays and is refused.</summary>
    public static JsonElement Apply(string tool, JsonElement arguments)
    {
        if (!Aliases.TryGetValue(tool, out var aliases)
            || !aliases.Any(pair => arguments.TryGetProperty(pair.Alias, out _) && !arguments.TryGetProperty(pair.Name, out _))) return arguments;
        var renamed = new JsonObject();
        foreach (var argument in arguments.EnumerateObject())
        {
            var name = aliases.FirstOrDefault(pair => pair.Alias == argument.Name).Name;
            renamed[name is null || arguments.TryGetProperty(name, out _) ? argument.Name : name] = JsonNode.Parse(argument.Value.GetRawText());
        }
        return JsonSerializer.SerializeToElement(renamed);
    }
}
