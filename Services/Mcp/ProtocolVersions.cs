using System.Text.Json;
using System.Text.Json.Nodes;
using KillerMCP.Models;

namespace KillerMCP.Services.Mcp;

/// <summary>
/// The two ways a client can talk to this server. Older clients agree on a version once, with initialize.
/// From 2026-07-28 there is no handshake: every request names its version in params._meta and is answered on
/// its own. One process serves both, so each request says which rules it follows.
/// </summary>
internal static class ProtocolVersions
{
    private const string Key = "io.modelcontextprotocol/";
    private const string Current = "2026-07-28";
    private const int MissingField = -32602;
    private const int UnsupportedVersion = -32022;
    // The tool list is settled once the installed apps have answered, and the notice in the instructions
    // changes only when an update appears.
    private const int FreshMilliseconds = 5 * 60 * 1000;

    /// <summary>Versions agreed through initialize, newest first.</summary>
    private static readonly string[] Handshake = ["2025-11-25", "2025-06-18"];
    internal static readonly string[] Supported = [Current, .. Handshake];

    /// <summary>The version to answer initialize with: the client's own when it is supported, otherwise the newest.</summary>
    public static string Agree(JsonElement request)
    {
        var asked = request.TryGetProperty("params", out var parameters) && parameters.ValueKind == JsonValueKind.Object
            && parameters.TryGetProperty("protocolVersion", out var version) && version.ValueKind == JsonValueKind.String ? version.GetString() : null;
        return Array.Find(Handshake, known => known == asked) ?? Handshake[0];
    }

    /// <summary>
    /// True when the request carries its own version and must be answered by the 2026-07-28 rules. A version this
    /// server does not know, or a request without a field those rules require, is refused before anything runs.
    /// </summary>
    public static bool IsStandalone(JsonElement request, string? method)
    {
        JsonElement version = default, meta = default;
        var named = request.TryGetProperty("params", out var parameters) && parameters.ValueKind == JsonValueKind.Object
            && parameters.TryGetProperty("_meta", out meta) && meta.ValueKind == JsonValueKind.Object
            && meta.TryGetProperty(Key + "protocolVersion", out version);
        if (!named)
            return method == "server/discover" ? throw new McpRequestException(MissingField, $"params._meta needs {Key}protocolVersion.") : false;
        if (version.ValueKind != JsonValueKind.String) throw new McpRequestException(MissingField, $"{Key}protocolVersion must be a string.");
        var asked = version.GetString()!;
        if (Handshake.Contains(asked, StringComparer.Ordinal)) return false;
        if (asked != Current) throw new McpRequestException(UnsupportedVersion, "Unsupported protocol version", new { supported = Supported, requested = asked });
        if (!meta.TryGetProperty(Key + "clientCapabilities", out var capabilities) || capabilities.ValueKind != JsonValueKind.Object)
            throw new McpRequestException(MissingField, $"params._meta needs {Key}clientCapabilities.");
        return true;
    }

    /// <summary>The _meta of a notice sent on a subscriptions/listen request, which names that request.</summary>
    public static Dictionary<string, JsonElement> Subscription(JsonElement id) => new() { [Key + "subscriptionId"] = id };

    /// <summary>Adds what 2026-07-28 requires on a result. Lists and discovery also say how long they stay fresh.</summary>
    public static object Complete(object result, object server, bool cacheable, JsonSerializerOptions json, int? freshMilliseconds = null)
    {
        var complete = JsonSerializer.SerializeToNode(result, json)!.AsObject();
        complete["resultType"] = "complete";
        complete["_meta"] = new JsonObject { [Key + "serverInfo"] = JsonSerializer.SerializeToNode(server, json) };
        if (!cacheable) return complete;
        complete["ttlMs"] = freshMilliseconds ?? FreshMilliseconds;
        // The answer depends on this computer's installed apps, so it is never shared between users.
        complete["cacheScope"] = "private";
        return complete;
    }
}
