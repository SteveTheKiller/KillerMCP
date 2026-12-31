using System.Text.Json;
using System.Text.Json.Nodes;
using KillerMCP.Features.Tools;
using KillerTools.Engine.Network;
using static KillerMCP.AdapterHelpers;

namespace KillerMCP;

public static partial class KillerScanAdapter
{
    private const string SpeedTest = "test_internet_speed";

    /// <summary>KillerMCP's own speed test, with a KillerScan that can keep the result in its History.</summary>
    private static RuntimeTool SpeedTestTool() => new(ToolSafety.AdditiveOpenWorld, SpeedTest, BuiltInTools.SpeedTestDescription + " The result is saved in KillerScan's History unless saveToHistory is false.",
        Schema(new JsonObject { ["saveToHistory"] = Boolean(true), ["location"] = Text(MaximumOptionLength) }));

    private static async Task<AppCallResult> TestSpeed(string path, HttpClient? client, JsonElement input, CancellationToken token)
    {
        if (!ObjectWith(input, "saveToHistory", "location")) return Error("This tool takes only saveToHistory and location");
        var location = new List<string>();
        if (HistoryLocation(input, location) is { } refused) return Error(refused);
        var started = DateTimeOffset.Now;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = (InternetSpeedResult)await BuiltInTools.CallAsync(SpeedTest, JsonDocument.Parse("{}").RootElement, token, client).ConfigureAwait(false);
        var answer = JsonSerializer.SerializeToNode(result, JsonSerializerOptions.Web)!.AsObject();
        if (!input.TryGetProperty("saveToHistory", out var save) || save.GetBoolean()) answer["history"] = await SaveSpeedTest(path, result, started, clock.Elapsed, location, token).ConfigureAwait(false);
        return Ok(answer.ToJsonString());
    }

    // The test took half a minute, so a problem with History is told and never costs the result.
    private static async Task<JsonObject> SaveSpeedTest(string path, InternetSpeedResult result, DateTimeOffset started, TimeSpan elapsed, List<string> location, CancellationToken token)
    {
        static JsonObject NotSaved(string reason) => new() { ["saved"] = false, ["reason"] = reason };
        var file = Path.Combine(Path.GetTempPath(), "KillerMCP-speed-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            // The names are the ones KillerScan's own speed test prints.
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(new
            {
                startedAt = started.ToString("o"), endpoint = result.Server, downloadMbps = result.Download.Mbps, uploadMbps = result.Upload.Mbps,
                idleLatencyMs = result.Latency, jitterMs = result.Jitter, downloadLoadedLatencyMs = result.Download.LoadedLatency, uploadLoadedLatencyMs = result.Upload.LoadedLatency,
                elapsedSeconds = elapsed.TotalSeconds, downloadStreams = 2, uploadStreams = 2, completed = !result.Download.EndedEarly && !result.Upload.EndedEarly, source = "KillerMCP",
            }), token).ConfigureAwait(false);
            var response = await Run(path, ["/speedtest", "/record", file, .. location, "/json"], 30, 65_536, token).ConfigureAwait(false);
            if (response.ExitCode != 0) return NotSaved(ParameterNames(FailureText("KillerScan", response), SpeedTestTool().InputSchema));
            var saved = new JsonObject { ["saved"] = true };
            using var entry = JsonDocument.Parse(response.StandardOutput);
            if (entry.RootElement.ValueKind == JsonValueKind.Object && entry.RootElement.TryGetProperty("location", out var name) && name.ValueKind == JsonValueKind.String) saved["location"] = name.GetString();
            return saved;
        }
        catch (JsonException) { return new JsonObject { ["saved"] = true }; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TimeoutException or InvalidOperationException) { return NotSaved("KillerScan's History could not be reached."); }
        finally
        {
            try { File.Delete(file); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { /* The temp folder is cleaned by the system. */ }
        }
    }
}
