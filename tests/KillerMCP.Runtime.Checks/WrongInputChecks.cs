using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using KillerMCP.Features.Tools;
using KillerMCP.Services.Mcp;

/// <summary>
/// Calls every built-in tool with wrong and odd input that its schema lets through. Whatever a tool can't use has to be
/// answered with what is wrong with it, never with the message for a fault in KillerMCP itself.
/// </summary>
internal static class WrongInputChecks
{
    // These reach the network, open a browser, or write a file where they are told to. Their own checks cover them.
    private static readonly HashSet<string> LeftOut = new(StringComparer.Ordinal)
    {
        "lookup_domain_dns", "lookup_domain_rdap", "compare_dns_resolvers", "lookup_ip_address", "test_internet_speed", "lookup_cve", "search_gifs", "list_killer_scripts", "open_browser_companion_local",
        "decode_file_base64_local", "write_text_file_local",
        // These read and change the settings of the AI apps on this computer. AiAppChecks calls them with every file redirected.
        "killermcp_list_ai_apps", "killermcp_connect_ai_app",
    };

    // Hashing a password and making a key take their time by design, so these get every sixth case.
    private static readonly HashSet<string> SlowOnPurpose = new(StringComparer.Ordinal) { "bcrypt_private", "crypt_text_private", "generate_rsa_keypair_private" };

    private static readonly string[] OddTexts =
    [
        "(?=a)b", "(a)\\1",
        "", " ", "\0", "\r\n", "!!!not-base64!!!", "01012", "-42", "FF", "ff", "0", "1e400", "99999999999999999999", "99 99 * * *", "@daily", "[unclosed", "(?<", "{", "<a>", "{\"a\":", "a: [", "= 1",
        "2026-02-30", "192.0.2.50", "300.1.1.1", "192.0.2.0/33", "192.0.2.0/99999999999", "::1", "zz:zz:zz", "http://", "http://[", "mailto:", "MMMMMM", "IIII", "ünïcode 日本語 🎸", "\uD800", "../../x", "../..", "null", "true", "#ggg", "%", "%zz", "&#99999999;",
    ];
    private static readonly double[] OddNumbers = [0, 1, -1, 0.5, 1e-300, 1e300, int.MaxValue, int.MinValue, long.MaxValue];

    /// <summary>The calls people really made, and what each one has to say.</summary>
    private static readonly (string Tool, object Arguments, string Says)[] Reported =
    [
        ("convert_date_time", new { inputFormat = "iso8601", value = "2026-02-30" }, "date"),
        ("convert_integer_base", new { value = "-42", fromBase = 10, toBase = 16 }, "digit"),
        ("convert_integer_base", new { value = "8", fromBase = 8, toBase = 2 }, "digit"),
        ("decode_base64", new { encoded = "!!!not-base64!!!" }, "base64"),
        ("ascii_binary_to_text", new { binary = "01012" }, "binary"),
        ("expand_ipv4_range", new { startIp = "192.0.2.50", endIp = "192.0.2.10" }, "swap"),
        ("test_regex", new { pattern = "[unclosed", text = "a" }, "pattern"),
        ("roman_to_arabic", new { roman = "IIII" }, "roman"),
        ("test_regex", new { pattern = "(?=a)b", text = "b" }, "lookarounds"),
        // A dot stops at the end of a line unless dotAll is set, so this finds both lines.
        ("test_regex", new { pattern = "^error:\\s+(.+)$", text = "ok\nERROR: disk full\nerror: timeout", ignoreCase = true, multiline = true }, "\"ERROR: disk full\""),
        ("test_regex", new { pattern = "a.b", text = "a\nb", dotAll = true }, "\"a\\nb\""),
        // The limit is for one sentence, which people took for the whole text.
        ("generate_lorem_ipsum", new { wordCount = 25 }, "wordCount must be at most 20. It counts the words in each sentence"),
        ("generate_lorem_ipsum", new { wordCount = 20, sentencePerParagraph = 10, paragraphCount = 10 }, "Lorem ipsum"),
        ("draw_ascii_text", new { text = "a", font = "No such font" }, "font"),
        // What the refusals tell people to use has to work.
        ("draw_ascii_text", new { text = "a", font = "Slant" }, "\"art\""),
        ("draw_ascii_text", new { text = "a", font = "Big" }, "\"art\""),
        ("draw_ascii_text", new { text = "a", font = "Small" }, "\"art\""),
        ("draw_ascii_text", new { text = "a", font = "Banner" }, "\"art\""),
        ("draw_ascii_text", new { text = "a", font = "Block" }, "\"art\""),
        ("draw_ascii_text", new { text = "a", font = "Doom" }, "\"art\""),
        ("convert_date_time", new { inputFormat = "iso8601", value = "2026-03-01T14:30:00Z" }, "1772375400000"),
        ("convert_date_time", new { inputFormat = "iso9075", value = "2026-03-01 14:30:00" }, "2026-03-01"),
        ("convert_date_time", new { inputFormat = "rfc7231", value = "Sun, 01 Mar 2026 14:30:00 GMT" }, "1772375400000"),
        ("convert_date_time", new { inputFormat = "mongo_object_id", value = "69a44d680000000000000000" }, "1772375400000"),
        ("convert_date_time", new { inputFormat = "excel", value = "46082.604166666664" }, "1772375400000"),
        ("ascii_binary_to_text", new { binary = "01001000 01101001" }, "Hi"),
        ("text_to_ascii_binary", new { text = "\u00e9" }, "11000011 10101001"),
        ("evaluate_math", new { expression = "17 % 5" }, "{\"value\":2}"),
        ("evaluate_math", new { expression = "2^-3" }, "0.125"),
        ("convert_yaml", new { text = "defaults: &def\n  timeout: 30\nservice:\n  <<: *def\n  name: api\n", to = "json" }, "api"),
        ("format_yaml", new { text = "a: &a {x: 1}\nb: *a" }, "but not formatted"),
        ("convert_yaml", new { text = "a: *missing", to = "json" }, "has no anchor"),
        ("generate_spf_record", new { providers = new[] { "Google", "mx" } }, "\"lookupCount\":2"),
        ("generate_spf_record", new { providers = Enumerable.Range(1, 12).Select(number => $"include:s{number}.example.com") }, "SPF allows 10 DNS lookups"),
        ("parse_email_headers", new { headers = "Received: from mail.example.org ([2001:db8::1]) by mx.example.com; Tue, 29 Dec 2026 10:00:05 EST" }, "2001:db8::1"),
        ("generate_spf_record", new { providers = new[] { "Microsoft 365" }, ipAddresses = new[] { "203.0.113.5" } }, "v=spf1 include:spf.protection.outlook.com ip4:203.0.113.5 -all"),
        ("generate_spf_record", new { providers = new[] { "No such service" } }, "is not a mail service"),
        ("generate_spf_record", new { ipAddresses = new[] { "300.1.1.1" } }, "is not an IP address"),
        ("generate_dmarc_record", new { ruaEmails = new[] { "not an address" } }, "is not an email address"),
        ("generate_meta_tags", new { fields = new { unknown = "a" } }, "It takes"),
        ("analyze_password_private", new { password = "Secret123!" }, "wellKnown"),
        ("roman_to_arabic", new { roman = "mmxxvi" }, "2026"),
        ("convert_temperature", new { value = -300, scale = "celsius" }, "Nothing is colder than absolute zero, which is -273.15 on the celsius scale."),
        ("convert_temperature", new { value = -273.15, scale = "celsius" }, "\"kelvin\":0"),
        // bcrypt stops reading after 72 bytes, so a longer value comes back with a warning and a shorter one without.
        ("bcrypt_private", new { value = new string('a', 80), action = "hash", rounds = 4 }, "bcrypt reads only the first 72 bytes, and this value has 80."),
        ("bcrypt_private", new { value = new string('a', 80), action = "compare", hash = BcryptHash }, "bcrypt reads only the first 72 bytes, and this value has 80."),
        ("bcrypt_private", new { value = new string('a', 72), action = "compare", hash = BcryptHash }, "{\"matches\":false}"),
        ("generate_meta_tags", new { type = "article", fields = new Dictionary<string, string> { ["article:author"] = "Ops" } }, "property=\\u0022article:author"),
        ("convert_json", new { text = "{\"at\":\"12:30:45\"}", to = "yaml" }, "at: \\u002212:30:45\\u0022"),
    ];
    private const string BcryptHash = "$2a$04$abcdefghijklmnopqrstuuKGQeXj/1sQqQ5dDQnmCzdBoSg3PlMS6";

    /// <summary>A log that can't be written, because a file stands where its folder belongs, costs a call no time. It has to
    /// come before any other call, since the log's place is read once.</summary>
    public static void RunBlockedLog()
    {
        var blocked = Path.Combine(Path.GetTempPath(), "KillerMCP-blocked-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(blocked, "");
        var error = Console.Error;
        Environment.SetEnvironmentVariable("KILLERMCP_TOOL_CALL_LOG", Path.Combine(blocked, "calls.jsonl"));
        Console.SetError(TextWriter.Null);
        try
        {
            Answer("encode_base64", JsonNode.Parse("{\"text\":\"a\"}")!);
            var clock = Stopwatch.StartNew();
            for (var call = 0; call < 5; call++) Answer("encode_base64", JsonNode.Parse("{\"text\":\"a\"}")!);
            if (clock.ElapsedMilliseconds > 500) throw new InvalidOperationException($"Five calls took {clock.ElapsedMilliseconds} ms because the log can't be written.");
        }
        finally
        {
            Console.SetError(error);
            Environment.SetEnvironmentVariable("KILLERMCP_TOOL_CALL_LOG", null);
            // This process keeps the log's place, and without the file in the way it would make a folder there.
            AppDomain.CurrentDomain.ProcessExit += (_, _) => File.Delete(blocked);
        }
        Console.WriteLine("PASS: a log that can't be written doesn't slow the tools down.");
    }

    public static void Run()
    {
        var failures =new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        int calls = 0, tools = 0;
        // The details of each fault go to standard error, which is where this check reads the reason from.
        var error = Console.Error;
        using var log = new StringWriter();
        Console.SetError(log);
        try
        {
            foreach (var definition in BuiltInTools.Definitions)
            {
                var tool = JsonSerializer.SerializeToElement(definition);
                var name = tool.GetProperty("name").GetString()!;
                if (LeftOut.Contains(name)) continue;
                tools++;
                var cases = Cases(tool.GetProperty("inputSchema"));
                foreach (var arguments in SlowOnPurpose.Contains(name) ? cases.Where((_, index) => index % 6 == 0) : cases)
                {
                    calls++;
                    if (Answer(name, arguments) is not ToolRegistry.UnexpectedFailure) continue;
                    var reason = log.ToString().Split('\n').Last(line => line.Contains(" failed: ", StringComparison.Ordinal)).Trim();
                    if (!failures.TryGetValue(name, out var list)) failures[name] = list = [];
                    list.Add($"{Short(arguments.ToJsonString())}  {Short(reason)}");
                }
            }
            foreach (var (name, arguments, says) in Reported)
            {
                calls++;
                var text = Answer(name, JsonSerializer.SerializeToNode(arguments)!);
                if (text != ToolRegistry.UnexpectedFailure && text.Contains(says, StringComparison.OrdinalIgnoreCase)) continue;
                if (!failures.TryGetValue(name, out var list)) failures[name] = list = [];
                list.Insert(0, $"{JsonSerializer.Serialize(arguments)} should say \"{says}\" and says: {text}");
            }
        }
        finally { Console.SetError(error); }
        if (failures.Count > 0)
            throw new InvalidOperationException($"{failures.Count} of {tools} tools answer wrong input badly:\n"
                + string.Join("\n", failures.Select(tool => $"{tool.Key} ({tool.Value.Count})\n  " + string.Join("\n  ", tool.Value.Take(3)))));
        Console.WriteLine($"PASS: {calls} calls with wrong and odd input to {tools} tools, and each one says what is wrong.");
    }

    private static string Answer(string name, JsonNode arguments)
    {
        var result = JsonSerializer.SerializeToElement(ToolRegistry.Call(JsonSerializer.SerializeToElement(new { name, arguments }), JsonSerializerOptions.Default));
        return result.GetProperty("content")[0].GetProperty("text").GetString()!;
    }

    // Every property in turn gets every odd value its type allows, and the others something ordinary. What the schema
    // refuses is refused before the tool runs, which is an answer too.
    private static IEnumerable<JsonNode> Cases(JsonElement schema)
    {
        var properties = schema.TryGetProperty("properties", out var declared) ? declared.EnumerateObject().ToArray() : [];
        HashSet<string?> required = schema.TryGetProperty("required", out var names) ? names.EnumerateArray().Select(name => name.GetString()).ToHashSet() : [];
        JsonObject Usual() => new(properties.Where(property => required.Contains(property.Name)).Select(property => KeyValuePair.Create(property.Name, Ordinary(property.Value))));
        yield return Usual();
        foreach (var property in properties)
            foreach (var value in Odd(property.Value))
            {
                var arguments = Usual();
                arguments[property.Name] = value;
                yield return arguments;
            }
        // The same odd text everywhere at once, for tools that compare or combine two inputs.
        foreach (var text in OddTexts)
        {
            var arguments = Usual();
            foreach (var property in properties)
                if (required.Contains(property.Name) && Type(property.Value) == "string" && !property.Value.TryGetProperty("enum", out _)) arguments[property.Name] = text;
            yield return arguments;
        }
    }

    private static string? Type(JsonElement schema) => !schema.TryGetProperty("type", out var type) ? null : type.ValueKind == JsonValueKind.String ? type.GetString() : type[0].GetString();
    private static double Limit(JsonElement schema, string name, double otherwise) => schema.TryGetProperty(name, out var limit) && limit.ValueKind == JsonValueKind.Number ? limit.GetDouble() : otherwise;

    private static JsonNode? Ordinary(JsonElement schema)
    {
        if (schema.TryGetProperty("enum", out var choices)) return JsonNode.Parse(choices[0].GetRawText());
        return Type(schema) switch
        {
            "boolean" => true,
            "integer" => (long)Limit(schema, "minimum", 1),
            "number" => Math.Max(1, Limit(schema, "minimum", 1)),
            "array" => new JsonArray(),
            "object" => new JsonObject(schema.TryGetProperty("properties", out var properties)
                ? properties.EnumerateObject().Select(property => KeyValuePair.Create(property.Name, Ordinary(property.Value))) : []),
            _ => "12",
        };
    }

    private static IEnumerable<JsonNode?> Odd(JsonElement schema)
    {
        if (schema.TryGetProperty("enum", out var choices))
        {
            foreach (var choice in choices.EnumerateArray()) yield return JsonNode.Parse(choice.GetRawText());
            yield break;
        }
        switch (Type(schema))
        {
            case "boolean": yield return true; yield return false; break;
            case "integer":
                foreach (var number in OddNumbers.Where(number => number == Math.Floor(number) && Math.Abs(number) < 1e18)) yield return (long)number;
                yield return (long)Limit(schema, "maximum", 100);
                break;
            case "number":
                foreach (var number in OddNumbers) yield return number;
                yield return Limit(schema, "maximum", 100);
                break;
            case "array":
                foreach (var item in schema.TryGetProperty("items", out var items) ? Odd(items) : OddTexts.Select(text => (JsonNode?)text)) yield return new JsonArray(item);
                break;
            case "object":
                foreach (var text in OddTexts) yield return new JsonObject { [text] = text };
                foreach (var value in new JsonNode[] { true, false, "x" }) yield return new JsonObject { ["Name"] = value };
                break;
            default:
                foreach (var text in OddTexts) yield return text;
                yield return new string('9', (int)Math.Min(4096, Limit(schema, "maxLength", 4096)));
                yield return new string('(', (int)Math.Min(4096, Limit(schema, "maxLength", 4096)));
                break;
        }
    }

    private static string Short(string text) => text.Length <= 190 ? text : text[..190] + "...";
}
