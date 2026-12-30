using System.Text.Json;
using System.Text.RegularExpressions;
using KillerMCP.Models;
using KillerTools.Engine.Network;
using KillerTools.Engine.Numbers;
using KillerTools.Engine.Security;
using KillerTools.Engine.SystemTools;
using KillerTools.Engine.Text;
using KillerTools.Engine.Web;

namespace KillerMCP.Features.Tools;

/// <summary>
/// The answers for input that fits a tool's schema but can't be used. The engine refuses it with an exception, and each
/// tool here turns that into what is wrong and what it takes. Any other exception is still KillerMCP's own fault.
/// </summary>
internal static partial class BuiltInTools
{
    private static T Try<T>(Func<T> work, string problem)
    {
        try { return work(); }
        catch (Exception exception) when (exception is FormatException or ArgumentException or OverflowException) { throw new ToolCallException(problem); }
    }

    /// <summary>For the engine's own refusals that already say what is wrong and what it takes.</summary>
    private static T Explained<T>(Func<T> work)
    {
        try { return work(); }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            // .NET adds the name of the engine's parameter, which says nothing here.
            var at = exception.Message.LastIndexOf(" (Parameter '", StringComparison.Ordinal);
            throw new ToolCallException(at < 0 ? exception.Message : exception.Message[..at]);
        }
    }

    private static object SpfRecord(JsonElement arguments)
    {
        var record = Explained(() => EmailRecords.BuildSpf(StringArray(arguments, "providers"), StringArray(arguments, "ipAddresses"), OptionalString(arguments, "enforcement", "-all")));
        var lookupCount = EmailRecords.CountSpfLookups(record);
        // What the included records look up counts too, and only a DNS query can tell how much that is.
        return lookupCount == 0 ? new { record, lookupCount } : new { record, lookupCount, note = $"This record needs {lookupCount} DNS lookup{(lookupCount == 1 ? "" : "s")}, plus those inside the records it includes. Receivers fail it when all of them together are more than 10." };
    }

    private static object DmarcRecord(JsonElement arguments) => new
    {
        record = Explained(() => EmailRecords.BuildDmarc(OptionalString(arguments, "policy", "reject"), OptionalString(arguments, "subdomainPolicy", ""), OptionalInteger(arguments, "percentage", 100),
            StringArray(arguments, "ruaEmails"), StringArray(arguments, "rufEmails"), OptionalString(arguments, "adkim", ""), OptionalString(arguments, "aspf", ""))),
    };

    private static string Text(JsonElement arguments, string name) => arguments.GetProperty(name).GetString()!;

    /// <summary>The query of a search that has nothing to look for when it's blank.</summary>
    private static string Words(JsonElement arguments) =>
        Query(arguments).Trim() is { Length: > 0 } words ? words : throw new ToolCallException("query is blank. Give a word, a name or a number to look for.");

    private static object DecodeBase64(JsonElement arguments) => new
    {
        text = Try(() => Base64Text.Decode(Text(arguments, "encoded"), OptionalBoolean(arguments, "urlSafe")),
            "encoded isn't valid Base64 text. Set urlSafe to true when it uses - and _ in place of + and /."),
    };

    private static object AsciiBinaryToText(JsonElement arguments) => new
    {
        text = Try(() => AsciiBinary.Decode(Text(arguments, "binary")), "binary must be groups of eight binary digits, 0 and 1, such as 01001000 01101001."),
    };

    private static object AsciiText(JsonElement arguments)
    {
        var font = OptionalString(arguments, "font", "Standard");
        if (!AsciiArt.FontNames().Contains(font, StringComparer.OrdinalIgnoreCase))
            throw new ToolCallException("There is no font by that name. Standard, Slant, Big, Small, Banner, Block and Doom are some of the fonts it has.");
        try { return new { art = AsciiArt.Draw(Text(arguments, "text"), font, OptionalInteger(arguments, "width", 80)) }; }
        catch (InvalidOperationException) { throw new ToolCallException("The finished art is too large. Use shorter text or a smaller font."); }
    }

    private static object RomanToArabic(JsonElement arguments) =>
        Text(arguments, "roman") is { Length: > 0 } roman && RomanNumerals.ToArabic(roman) is { } number
            ? new { number }
            : throw new ToolCallException("roman isn't a valid Roman numeral. It takes the letters in their usual order, such as MMXXVI, from I to MMMCMXCIX.");

    private static object IntegerBase(JsonElement arguments)
    {
        var fromBase = arguments.GetProperty("fromBase").GetInt32();
        return new
        {
            value = Try(() => IntegerBases.Convert(Text(arguments, "value"), fromBase, arguments.GetProperty("toBase").GetInt32()),
                $"value has a character that isn't a digit in base {fromBase}. It takes whole numbers from 0 up, without a minus sign, a prefix or spaces."),
        };
    }

    private static object DateAndTime(JsonElement arguments)
    {
        var format = Text(arguments, "inputFormat");
        return Try(() => DateTimeConverter.Convert(Text(arguments, "value"), format), $"value isn't a date that exists in the format {format}. An example is " + format switch
        {
            "iso9075" => "2026-03-01 14:30:00.",
            "rfc7231" or "utc" => "Sun, 01 Mar 2026 14:30:00 GMT.",
            "unix_seconds" => "1772375400.",
            "timestamp_ms" => "1772375400000.",
            "mongo_object_id" => "69a44d680000000000000000.",
            "excel" => "46082.604166666664.",
            _ => "2026-03-01T14:30:00Z.",
        });
    }

    private static object Ipv4Range(JsonElement arguments)
    {
        const string invalid = "startIp and endIp must both be IPv4 addresses, such as 192.0.2.10.";
        string start = Text(arguments, "startIp"), end = Text(arguments, "endIp");
        // Each address on its own first, so what is left to refuse is their order.
        Try(() => Ipv4Tools.CoverRange(start, start), invalid);
        Try(() => Ipv4Tools.CoverRange(end, end), invalid);
        return Try(() => Ipv4Tools.CoverRange(start, end), "startIp comes after endIp. Swap the two addresses.");
    }

    private static object Url(JsonElement arguments) =>
        Try(() => UrlParser.Parse(Text(arguments, "url")), "url isn't a complete address. It needs its scheme, such as https://example.com/page.");

    private static object UserAgent(JsonElement arguments) =>
        Try(() => UserAgentParser.Parse(Text(arguments, "userAgent")), "userAgent is blank. Give the whole user agent text that a browser sends.");

    private static object RegexTest(JsonElement arguments)
    {
        try
        {
            return SafeRegex.Test(Text(arguments, "pattern"), Text(arguments, "text"), OptionalBoolean(arguments, "global", true),
                OptionalBoolean(arguments, "ignoreCase"), OptionalBoolean(arguments, "multiline"), OptionalBoolean(arguments, "dotAll"));
        }
        catch (RegexParseException exception)
        {
            // The message repeats the whole pattern before it says what is wrong.
            var marker = $"at offset {exception.Offset}. ";
            var at = exception.Message.LastIndexOf(marker, StringComparison.Ordinal);
            throw new ToolCallException($"The pattern isn't valid at position {exception.Offset}. {(at < 0 ? "" : exception.Message[(at + marker.Length)..])}".TrimEnd());
        }
        catch (NotSupportedException)
        {
            throw new ToolCallException("The pattern is too large, or uses something this RE2 style tester doesn't have. Lookarounds, backreferences, atomic groups and conditions aren't supported.");
        }
        catch (RegexMatchTimeoutException) { throw new ToolCallException("The pattern took too long on this text. Try a simpler pattern or less text."); }
    }

    /// <summary>JSON has no infinity, so a password past what a number can hold gets the largest one.</summary>
    private static object AnalyzePassword(JsonElement arguments)
    {
        var result = PasswordStrength.Analyze(Text(arguments, "password"));
        return double.IsFinite(result.SecondsToCrack) ? result
            : result with { SecondsToCrack = double.MaxValue, CrackDurationFormatted = "Longer than can be calculated" };
    }
}
