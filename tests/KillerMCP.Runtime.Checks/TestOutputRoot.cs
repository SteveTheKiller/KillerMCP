using System.Text.Json;
using KillerMCP;

// Checks that take an owned root from the environment list it the way a user lists a folder in
// output-folders.json, inside test-only settings folders, so the real settings are never touched.
internal static class TestOutputRoot
{
    public static IDisposable Allow(string root)
    {
        var state = Path.Combine(root, "mcp-state");
        Directory.CreateDirectory(state);
        File.WriteAllText(Path.Combine(state, "output-folders.json"), JsonSerializer.Serialize(new { folders = new[] { Path.GetFullPath(root) } }));
        return KillerBenchSettings.UseTestFolders(state, Path.Combine(root, "bench-state"));
    }
}
