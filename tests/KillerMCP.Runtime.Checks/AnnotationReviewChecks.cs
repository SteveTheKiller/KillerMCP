using System.Text.Json;
using KillerMCP;

// A screen capture or recording takes in whatever other apps show, so clients must treat what comes back
// as outside content. The capture tools say so through openWorldHint.
internal static class AnnotationReviewChecks
{
    public static void Run()
    {
        var failures = new List<string>();
        foreach (var name in new[] { "killershot_capture_monitor", "killershot_capture_all", "killershot_capture_window", "killershot_capture_region", "killershot_record" })
        {
            using var hints = JsonDocument.Parse(JsonSerializer.Serialize(ToolSafety.For(name)));
            if (!hints.RootElement.GetProperty("openWorldHint").GetBoolean()) failures.Add(name + " is not annotated as open-world.");
            if (hints.RootElement.GetProperty("readOnlyHint").GetBoolean()) failures.Add(name + " is annotated read-only although it saves a capture.");
        }
        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
        Console.WriteLine("PASS: screen capture and recording tools are annotated as open-world.");
    }
}
