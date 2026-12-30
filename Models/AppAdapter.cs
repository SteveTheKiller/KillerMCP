using System.Text.Json;
using System.Text.Json.Nodes;

namespace KillerMCP;

public sealed record RuntimeTool(ToolSafety Safety, string Name, string Description, JsonObject InputSchema)
{
    public ToolSafety Safety { get; } = Safety ?? throw new ArgumentNullException(nameof(Safety));
}
public sealed record AppCallResult(string Text, bool IsError = false);
public sealed record AppAdapter(RuntimeTool Tool, Func<JsonElement, CancellationToken, Task<AppCallResult>> CallAsync)
{
    // Every app's errors pass here, so no adapter has to translate the options in them itself.
    public Func<JsonElement, CancellationToken, Task<AppCallResult>> CallAsync { get; } = async (input, token) =>
    {
        var result = await CallAsync(input, token).ConfigureAwait(false);
        return result.IsError ? result with { Text = AdapterHelpers.ParameterNames(result.Text, Tool.InputSchema) } : result;
    };
}
