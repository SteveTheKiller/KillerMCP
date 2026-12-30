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
        ["compare_dns_resolvers"] = [("domain", "name")],
        ["lookup_ip_address"] = [("ip", "address")],
    };

    /// <summary>
    /// Writes values the way the schema does where the meaning is beyond doubt: a fixed word in another case, a number where
    /// the words are numbers, and a list of tags. Everything else stays as it came, for the schema to judge.
    /// </summary>
    public static JsonElement Fit(JsonElement arguments, JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object || !schema.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object) return arguments;
        var fitted = new JsonObject();
        var changed = false;
        foreach (var argument in arguments.EnumerateObject())
        {
            var value = properties.TryGetProperty(argument.Name, out var expected) ? Fitting(argument, expected) : null;
            changed |= value is not null;
            if (!fitted.TryAdd(argument.Name, value is null ? JsonNode.Parse(argument.Value.GetRawText()) : value)) return arguments;
        }
        return changed ? JsonSerializer.SerializeToElement(fitted) : arguments;
    }

    private static string? Fitting(JsonProperty argument, JsonElement expected)
    {
        if (expected.ValueKind != JsonValueKind.Object || !expected.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != "string") return null;
        if (expected.TryGetProperty("enum", out var words) && words.ValueKind == JsonValueKind.Array)
        {
            if (argument.Value.ValueKind == JsonValueKind.Number) return argument.Value.GetRawText();
            if (argument.Value.ValueKind != JsonValueKind.String) return null;
            var given = argument.Value.GetString();
            var same = words.EnumerateArray().Where(word => word.ValueKind == JsonValueKind.String).Select(word => word.GetString()!)
                .Where(word => word.Equals(given, StringComparison.OrdinalIgnoreCase)).ToArray();
            return same.Length == 1 && same[0] != given ? same[0] : null;
        }
        // A tag with a comma of its own would turn into two, so such a list is refused.
        return argument.Name == "tags" && argument.Value.ValueKind == JsonValueKind.Array
            && argument.Value.EnumerateArray().All(tag => tag.ValueKind == JsonValueKind.String && !tag.GetString()!.Contains(',', StringComparison.Ordinal))
            ? string.Join(", ", argument.Value.EnumerateArray().Select(tag => tag.GetString())) : null;
    }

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
