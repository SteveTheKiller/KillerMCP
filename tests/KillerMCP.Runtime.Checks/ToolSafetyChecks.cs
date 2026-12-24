using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using KillerMCP;
using KillerMCP.Features.Tools;
using KillerMCP.Services.Mcp;

// Every tool says what it can do to the user's things where it is defined. These checks fail when one does not.
internal static class ToolSafetyChecks
{
    public static void Run()
    {
        var failures = new List<string>();

        // App tools appear only with the right app, version and system, so no list of them is ever complete. What holds
        // for all of them is that code cannot build one without naming its safety.
        foreach (var constructor in typeof(RuntimeTool).GetConstructors())
            if (!constructor.GetParameters().Any(TakesSafety)) failures.Add("RuntimeTool can be built without a ToolSafety.");
        foreach (var method in typeof(RuntimeTool).Assembly.GetTypes().SelectMany(type => type.GetMembers(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)).OfType<MethodBase>())
        {
            var parameters = method.GetParameters();
            if (parameters.Any(parameter => TakesSafety(parameter) && parameter.HasDefaultValue))
                failures.Add($"{method.DeclaringType}.{method.Name} has a default ToolSafety, so a tool can be added without one.");
            // A helper that takes a tool's name and description but not its safety is deciding the safety for its callers.
            if (Named(parameters, "name") && Named(parameters, "description") && !parameters.Any(TakesSafety))
                failures.Add($"{method.DeclaringType}.{method.Name} builds a tool and does not ask for its ToolSafety.");
        }
        try
        {
            _ = new RuntimeTool(null!, "review_unmarked", "Fixture", new JsonObject());
            failures.Add("A tool with a null ToolSafety was accepted.");
        }
        catch (ArgumentNullException) { }

        object[] builtIn = [.. BuiltInTools.Definitions, .. ToolSession.DiscoveryDefinitions];
        if (builtIn.Length < 90) failures.Add($"Only {builtIn.Length} built-in tools were checked.");
        foreach (var tool in builtIn)
        {
            var name = ToolSession.NameOf(tool);
            if (!JsonSerializer.SerializeToElement(tool).TryGetProperty("annotations", out var hints)) { failures.Add(name + " has no annotations."); continue; }
            if (!hints.EnumerateObject().Select(hint => hint.Name).SequenceEqual(["readOnlyHint", "destructiveHint", "openWorldHint"])
                || hints.EnumerateObject().Any(hint => hint.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)))
                failures.Add($"{name} does not state all three hints: {hints}");
            else if (hints.GetProperty("readOnlyHint").GetBoolean() && hints.GetProperty("destructiveHint").GetBoolean())
                failures.Add(name + " is marked both read-only and destructive.");
        }

        // The read-only runner goes by what the listed tool declares, and refuses one that declares nothing.
        if (ReadOnlyRunnerRefusal(new { name = "review_tool", description = "Fixture", annotations = ToolSafety.ReadOnly.Annotations }) is { } refused)
            failures.Add("The read-only runner refused a read-only tool: " + refused);
        foreach (var safety in new[] { ToolSafety.Additive, ToolSafety.AdditiveOpenWorld, ToolSafety.Destructive, ToolSafety.DestructiveOpenWorld })
            if (ReadOnlyRunnerRefusal(new { name = "review_tool", description = "Fixture", annotations = safety.Annotations }) is null)
                failures.Add("The read-only runner accepted a tool that writes: " + JsonSerializer.Serialize(safety.Annotations));
        if (ReadOnlyRunnerRefusal(new { name = "review_tool", description = "Fixture" }) is null)
            failures.Add("The read-only runner accepted a tool without annotations.");

        if (failures.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
        Console.WriteLine($"PASS: every tool declares its safety where it is defined ({builtIn.Length} built-in tools checked).");
    }

    /// <summary>The annotations a client gets for an app tool.</summary>
    public static JsonElement Hints(AppAdapter adapter) => JsonSerializer.SerializeToElement(adapter.Tool.Safety.Annotations);

    /// <summary>The annotations a client gets for a built-in or discovery tool.</summary>
    public static JsonElement Hints(string builtIn) => JsonSerializer.SerializeToElement(
        BuiltInTools.Definitions.Concat(ToolSession.DiscoveryDefinitions).Single(tool => ToolSession.NameOf(tool) == builtIn)).GetProperty("annotations");

    private static string? ReadOnlyRunnerRefusal(object tool) =>
        ToolSession.RunnerTarget("killermcp_run_readonly", JsonSerializer.SerializeToElement(new { name = "review_tool" }), [tool], out _);

    private static bool TakesSafety(ParameterInfo parameter) =>
        (parameter.ParameterType.IsByRef ? parameter.ParameterType.GetElementType() : parameter.ParameterType) == typeof(ToolSafety);

    private static bool Named(ParameterInfo[] parameters, string name) =>
        parameters.Any(parameter => parameter.ParameterType == typeof(string) && string.Equals(parameter.Name, name, StringComparison.OrdinalIgnoreCase));
}
