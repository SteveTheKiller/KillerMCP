using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace KillerMCP;

/// <summary>What every app adapter needs to describe a tool, check its arguments and answer. An adapter keeps
/// a helper of its own only where it does something different.</summary>
internal static partial class AdapterHelpers
{
    // ------------------------------------------------------------------------------------------
    // Paths and answers
    // ------------------------------------------------------------------------------------------

    internal static bool IsFile(string? path)
    {
        try { return !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) && File.Exists(path); }
        catch { return false; }
    }

    /// <summary>Cuts text an app or Windows wrote. Messages stop at 1024 characters; a tool that returns more says so.</summary>
    internal static string Limit(string text, int maximum = 1024) => text.Length <= maximum ? text : text[..maximum];

    internal static AppCallResult Ok(string text) => new(text);
    internal static AppCallResult Error(string text) => new(text, true);

    /// <summary>What the app said went wrong, or that its command failed when it said nothing.</summary>
    internal static string FailureText(string app, ProcessResult response) => Limit(string.IsNullOrWhiteSpace(response.StandardError) ? app + " command failed" : response.StandardError.Trim());
    internal static AppCallResult ProcessError(string app, ProcessResult response) => Error(FailureText(app, response));

    /// <summary>
    /// An app tells people which command line option to use. An agent has the tool's parameters instead, so an option
    /// that is one of them comes back under that name. Usage text, such as [--password &lt;p&gt;], stays as the app wrote it.
    /// </summary>
    internal static string ParameterNames(string text, JsonObject? schema)
    {
        if (schema?["properties"] is not JsonObject properties) return text;
        string? Parameter(string option)
        {
            var name = option switch
            {
                "--out" => "output",
                "--content-file" => "content",
                "--no-sanitize" => "keepHidden",
                "/place" => "location",
                _ => JsonNamingPolicy.CamelCase.ConvertName(string.Concat(option.TrimStart('-', '/').Split('-').Select(word => char.ToUpperInvariant(word[0]) + word[1..]))),
            };
            return properties.ContainsKey(name) ? name : null;
        }
        var several = OptionPattern().Matches(text).Select(option => Parameter(option.Value)).Where(name => name is not null).Distinct().Count() > 1;
        return OptionPattern().Replace(text, option => Parameter(option.Value) is not { } name ? option.Value : several || name == "output" ? name : $"the {name} parameter");
    }

    // KillerScan writes its options with a slash. They are listed, because any other word after a slash can be a path.
    [GeneratedRegex(@"(?<![\w\[-])--[a-z]+(?:-[a-z]+)*(?![\w-]|\.\w| <)|(?<![\w\[/\\.:~-])/(?:place|location|adapter|skip|limit|timeout|ports|count|interval|max-hops|max-seconds)(?![\w/\\-]|\.\w| <)", RegexOptions.CultureInvariant)] private static partial Regex OptionPattern();

    /// <summary>Offers a tool only when the installed app's help lists the command behind it.</summary>
    internal static void Add(ProcessResult help, string marker, List<AppAdapter> adapters, RuntimeTool tool, Func<JsonElement, CancellationToken, Task<AppCallResult>> call)
    {
        if (help.StandardOutput.Contains(marker, StringComparison.Ordinal)) adapters.Add(new AppAdapter(tool, call));
    }

    // ------------------------------------------------------------------------------------------
    // Arguments
    // ------------------------------------------------------------------------------------------

    /// <summary>An object with no argument the tool does not know.</summary>
    internal static bool ObjectWith(JsonElement input, params string[] allowed) =>
        input.ValueKind == JsonValueKind.Object && input.EnumerateObject().All(property => allowed.Contains(property.Name, StringComparer.Ordinal));

    /// <summary>Text that is present, not blank and not longer than the maximum.</summary>
    internal static bool RequiredString(JsonElement input, string name, int maximum, out string? value)
    {
        value = null;
        if (!input.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.String) return false;
        value = element.GetString();
        return !string.IsNullOrWhiteSpace(value) && value.Length <= maximum;
    }

    internal static bool RequiredInteger(JsonElement input, string name, int minimum, int maximum, out int value)
    {
        value = 0;
        return input.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.Number
            && element.TryGetInt32(out value) && value >= minimum && value <= maximum;
    }

    /// <summary>True when the argument is left out, which gives the fallback, or is a whole number in range.</summary>
    internal static bool OptionalInteger(JsonElement input, string name, int minimum, int maximum, int fallback, out int value)
    {
        value = fallback;
        return !input.TryGetProperty(name, out _) || RequiredInteger(input, name, minimum, maximum, out value);
    }

    /// <summary>True when the argument is left out, which gives false, or is true or false.</summary>
    internal static bool OptionalBoolean(JsonElement input, string name, out bool value)
    {
        value = false;
        if (!input.TryGetProperty(name, out var element)) return true;
        if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
        value = element.GetBoolean();
        return true;
    }

    // These read arguments that already passed the checks, as the text an app's command line takes.
    internal static string String(JsonElement input, string name) => input.GetProperty(name).GetString()!;
    internal static string Number(JsonElement input, string name, int fallback = 0) => input.TryGetProperty(name, out var value) ? value.GetRawText() : fallback.ToString(System.Globalization.CultureInfo.InvariantCulture);
    internal static string Number(JsonElement input, string name, double fallback) => input.TryGetProperty(name, out var value) ? value.GetRawText() : fallback.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------------------------------
    // Schemas
    // ------------------------------------------------------------------------------------------

    internal static JsonObject Schema(JsonObject properties, params string[] required)
    {
        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false };
        if (required.Length > 0) schema["required"] = Values(required);
        return schema;
    }

    internal static JsonObject EmptySchema() => Schema([]);

    internal static JsonObject Text(int maximum, int minimum = 1) => new() { ["type"] = "string", ["minLength"] = minimum, ["maxLength"] = maximum };
    internal static JsonObject PathValue(string description) => new() { ["type"] = "string", ["minLength"] = 3, ["maxLength"] = 1024, ["description"] = description };
    internal static JsonObject Boolean(bool fallback) => new() { ["type"] = "boolean", ["default"] = fallback };
    internal static JsonObject Enum(params string[] values) => new() { ["type"] = "string", ["enum"] = Values(values) };
    internal static JsonObject Enum(params int[] values) => new() { ["type"] = "integer", ["enum"] = new JsonArray(values.Select(value => (JsonNode)JsonValue.Create(value)).ToArray()) };
    internal static JsonObject EnumWithDefault(string[] values, string fallback) => new() { ["type"] = "string", ["enum"] = Values(values), ["default"] = fallback };

    internal static JsonObject Integer(int minimum, int maximum, int? fallback = null)
    {
        var value = new JsonObject { ["type"] = "integer", ["minimum"] = minimum, ["maximum"] = maximum };
        if (fallback.HasValue) value["default"] = fallback.Value;
        return value;
    }

    private static JsonArray Values(string[] values) => new(values.Select(value => (JsonNode)JsonValue.Create(value)!).ToArray());
}
