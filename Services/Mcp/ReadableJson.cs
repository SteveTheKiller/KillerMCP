using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KillerMCP.Services.Mcp;

/// <summary>
/// JSON an agent reads as text. The default encoder writes accents, emoji and even + as escape codes, which is
/// meant for JSON placed inside a web page. Nothing here is, so only what JSON itself requires is escaped.
/// </summary>
internal static partial class ReadableJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// An app's result with its escape codes written as the characters they stand for. Values, order and number
    /// formatting stay as the app wrote them. Text that is not JSON is left alone.
    /// </summary>
    public static string Unescape(string text)
    {
        if (!text.Contains("\\u", StringComparison.Ordinal)) return text;
        try
        {
            using var document = JsonDocument.Parse(text);
            return Serialize(document.RootElement, Options);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException) { return text; }
    }

    /// <summary>Serializes a value, with emoji and other characters beyond U+FFFF written out. .NET's encoders always escape those.</summary>
    public static string Serialize(object value, JsonSerializerOptions options) =>
        Escapes().Replace(JsonSerializer.Serialize(value, options), match => match.Groups[1].Success
            ? new string([(char)Convert.ToUInt16(match.Groups[1].Value, 16), (char)Convert.ToUInt16(match.Groups[2].Value, 16)])
            : match.Value);

    // The second half matches every other escape, so the \\ in an escaped backslash never starts a pair.
    [GeneratedRegex(@"\\(?:u([dD][89abAB][0-9a-fA-F]{2})\\u([dD][c-fC-F][0-9a-fA-F]{2})|.)")]
    private static partial Regex Escapes();
}
