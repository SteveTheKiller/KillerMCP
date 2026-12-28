using System.Text.Json;
using KillerMCP.Services.Mcp;

/// <summary>What an agent is told about wrong arguments: every problem at once, and what the tool takes.</summary>
internal static class ToolArgumentChecks
{
    public static void Run()
    {
        var failures = new List<string>();
        void Expect(string name, object arguments, string expected)
        {
            var result = JsonSerializer.SerializeToElement(ToolRegistry.Call(JsonSerializer.SerializeToElement(new { name, arguments }), JsonSerializerOptions.Default));
            var text = result.GetProperty("content")[0].GetProperty("text").GetString();
            if (text != expected) failures.Add($"{name}: expected\n  {expected}\ngot\n  {text}");
        }

        Expect("calculate_nd_exposure", new { }, "Invalid arguments: baseSeconds is required; stops is required. Accepted inputs: baseSeconds (number, required), stops (number, required)");
        Expect("encode_base64", new { txt = "a", urlSafe = 1 }, "Invalid arguments: text is required; txt is not a known property; urlSafe must be a boolean. Accepted inputs: text (string, required), urlSafe (boolean)");
        // A wrong value says what is wrong with it, and needs no list.
        Expect("format_yaml", new { text = "a: 1", indentSize = 1 }, "Invalid arguments: indentSize must be at least 2");
        if (failures.Count > 0) throw new InvalidOperationException(string.Join("\n", failures));
        Console.WriteLine("PASS: a refused call names every wrong argument and what the tool takes.");
    }
}
