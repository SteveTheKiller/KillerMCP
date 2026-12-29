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
        // A tool takes the name its siblings use for the same thing, but not both names at once.
        var vendor = JsonSerializer.Serialize(ToolRegistry.Call(JsonSerializer.SerializeToElement(new { name = "lookup_mac_vendor", arguments = new { mac = "00:00:5E:00:53:01" } }), JsonSerializerOptions.Default));
        if (vendor.Contains("isError", StringComparison.Ordinal)) failures.Add("lookup_mac_vendor must also take mac: " + vendor);
        Expect("lookup_mac_vendor", new { mac = "00:00:5E:00:53:01", macAddress = "00:00:5E:00:53:01" }, "Invalid arguments: mac is not a known property. Accepted inputs: macAddress (string, required)");
        var search = ToolAliases.Apply("killershell_search_files", JsonSerializer.SerializeToElement(new { path = "C:\\Folder", pattern = "*.log", limit = 5 })).GetRawText();
        if (search != """{"root":"C:\\Folder","name":"*.log","limit":5}""") failures.Add("killershell_search_files must also take path and pattern: " + search);
        // What is meant without doubt is taken: capital letters in colors and addresses, fixed words in any case, and a number among them.
        foreach (var (name, arguments) in new (string, object)[]
        {
            ("generate_svg_placeholder", new { width = 40, height = 8, bgColor = "#1B4D3E", fgColor = "#FFFFFF" }),
            ("generate_qr_code", new { mode = "Text", text = "a", foreground = "#1B4D3E", background = "#FFFFFF" }),
            ("generate_ipv6_ula", new { macAddress = "00:00:5E:AA:BB:CC", timestampMs = 1700000000000 }),
            ("generate_rsa_keypair_private", new { bits = 2048 }),
            ("bip39_private", new { language = "english" }),
        })
        {
            var answer = JsonSerializer.Serialize(ToolRegistry.Call(JsonSerializer.SerializeToElement(new { name, arguments }), JsonSerializerOptions.Default));
            if (answer.Contains("isError", StringComparison.Ordinal)) failures.Add($"{name} must take {JsonSerializer.Serialize(arguments)}: {answer}");
        }
        Expect("generate_rsa_keypair_private", new { bits = 1024 }, "Invalid arguments: bits must be one of \"2048\", \"3072\", \"4096\"");
        var fit = JsonSerializer.SerializeToElement(new { type = "object", properties = new { tags = new { type = "string" }, title = new { type = "string" }, kind = new { type = "string", @enum = new[] { "a", "A" } } } });
        string Fitted(object arguments) => ToolAliases.Fit(JsonSerializer.SerializeToElement(arguments), fit).GetRawText();
        foreach (var (given, expected) in new[]
        {
            (Fitted(new { tags = new[] { "lan", "work" } }), """{"tags":"lan, work"}"""),
            (Fitted(new { tags = new[] { "lan, work" } }), """{"tags":["lan, work"]}"""),
            (Fitted(new { title = new[] { "a" } }), """{"title":["a"]}"""),
            (Fitted(new { kind = "A" }), """{"kind":"A"}"""),
        })
            if (given != expected) failures.Add($"expected {expected}, got {given}");
        using (var twice = JsonDocument.Parse("""{"tags":["a"],"tags":["b"]}"""))
            if (ToolAliases.Fit(twice.RootElement, fit).GetRawText() != twice.RootElement.GetRawText()) failures.Add("An argument given twice must stay as it came.");
        if (failures.Count > 0) throw new InvalidOperationException(string.Join("\n", failures));
        Console.WriteLine("PASS: a refused call names every wrong argument and what the tool takes.");
    }
}
