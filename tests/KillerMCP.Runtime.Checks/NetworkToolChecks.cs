using System.Net;
using System.Text.Json;
using KillerMCP.Models;
using KillerMCP;
using KillerMCP.Features.Tools;
using KillerMCP.Services.Mcp;

/// <summary>The network tools whose answers come from other servers. Every answer here is a made-up one.</summary>
internal static class NetworkToolChecks
{
    public static async Task RunAsync()
    {
        var failures = new List<string>();
        async Task<string> Call(string name, object arguments, Func<Uri, (int Status, string Text)> answer)
        {
            using var client = new HttpClient(new Server(answer));
            try { return JsonSerializer.Serialize(await BuiltInTools.CallAsync(name, JsonSerializer.SerializeToElement(arguments), CancellationToken.None, client), new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
            catch (ToolCallException exception) { return "refused: " + exception.Message; }
        }
        void Expect(string what, string answer, params string[] parts)
        {
            foreach (var part in parts) if (!answer.Contains(part, StringComparison.Ordinal)) failures.Add($"{what} must have {part}: {answer}");
        }

        const string own = """{"address":"203.0.113.7","asn":64500,"provider":"Example Net","city":null,"region":null,"country":"US"}""";
        Expect("Own address", await Call("lookup_ip_address", new { }, uri => uri.AbsoluteUri == "https://killertools.net/api/my-ip" ? (200, own) : (500, "")), "\"address\":\"203.0.113.7\"", "\"provider\":\"Example Net\"", "\"city\":null");
        (int, string) Registry(Uri uri) => uri.Host == "data.iana.org" ? (200, """{"services":[[["8.0.0.0/8"],["https://rdap.arin.net/registry/"]]]}""")
            : uri.AbsoluteUri.EndsWith("/8.8.8.8", StringComparison.Ordinal) ? (200, """{"name":"GOGL","startAddress":"8.8.8.0","endAddress":"8.8.8.255"}""") : (404, "");
        Expect("Typed address", await Call("lookup_ip_address", new { address = "8.8.8.8" }, Registry), "\"registry\":\"ARIN\"", "\"network\":\"GOGL\"");
        Expect("Private address", await Call("lookup_ip_address", new { address = "10.0.0.1" }, _ => (500, "")), "\"special\":\"private\"");
        Expect("Unknown address", await Call("lookup_ip_address", new { address = "8.1.1.1" }, Registry), "refused: The registry has no record of 8.1.1.1.");
        Expect("Not an address", await Call("lookup_ip_address", new { address = "010.0.0.1" }, Registry), "refused: address isn't an IPv4 or IPv6 address");
        Expect("Own address without the server", await Call("lookup_ip_address", new { }, _ => (503, "")), "refused: ");

        Expect("Resolvers", await Call("compare_dns_resolvers", new { name = "example.com" }, _ => (200, """{"Status":0,"Answer":[{"name":"example.com","type":1,"TTL":60,"data":"192.0.2.1"}]}""")), "\"agree\":true", "\"name\":\"Cloudflare\"", "\"name\":\"Google\"");
        Expect("A name too long for the resolvers", await Call("compare_dns_resolvers", new { name = new string('a', 45) + ".example.com" }, _ => (200, "")), "refused: DNS name labels");

        // GitHub's finished answer isn't lost with a database that never answers. The engine gives each of its requests 15 seconds.
        using (var client = new HttpClient(new SilentDatabase()) { Timeout = TimeSpan.FromSeconds(15) })
        {
            string slow;
            try { slow = JsonSerializer.Serialize(await BuiltInTools.CallAsync("lookup_cve", JsonSerializer.SerializeToElement(new { query = "silent-database" }), CancellationToken.None, client)); }
            catch (ToolCallException exception) { slow = "refused: " + exception.Message; }
            Expect("A CVE search without the database", slow, "GHSA-aaaa-bbbb-cccc", "\"unavailable\"");
        }

        Expect("A pause", await Call("test_internet_speed", new { }, _ => (429, "")), "refused: The speed server asks for a pause.");
        var tools = BuiltInTools.Definitions.ToDictionary(ToolSession.NameOf, tool => JsonSerializer.SerializeToElement(tool));
        // It changes nothing, but an agent shouldn't use up to 200 MB of data through the runner for harmless tools.
        if (tools["test_internet_speed"].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean()) failures.Add("The speed test must not count as read-only.");
        Expect("Speed test description", tools["test_internet_speed"].GetProperty("description").GetString()!, "200 MB", "30 seconds");

        await CheckHistoryAsync(failures);

        if (failures.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
        Console.WriteLine("PASS: IP lookup, the DNS comparison and the speed test answer and refuse as described.");
    }

    // KillerScan saves the result in its History. This program stands in for it.
    private static async Task CheckHistoryAsync(List<string> failures)
    {
        var log = Path.Combine(Path.GetTempPath(), "killermcp-speed-" + Guid.NewGuid().ToString("N") + ".txt");
        using var client = new HttpClient(new FastLine());
        void Set(string name, string? value) => Environment.SetEnvironmentVariable("KILLERMCP_FAKE_SCAN" + name, value);
        async Task<AppAdapter?> Tool() => (await KillerScanAdapter.CreateAsync(Environment.ProcessPath, client)).SingleOrDefault(adapter => adapter.Tool.Name == "test_internet_speed");
        async Task<JsonElement> Test(AppAdapter tool, object arguments)
        {
            var answer = await tool.CallAsync(JsonSerializer.SerializeToElement(arguments), CancellationToken.None);
            if (answer.IsError) failures.Add("The speed test failed: " + answer.Text);
            return JsonDocument.Parse(answer.IsError ? "{}" : answer.Text).RootElement;
        }
        try
        {
            Set("", "1");
            Set("_ARGS_LOG", log);
            Set("_HELP_STYLE", "history");
            if (await Tool() is not null) failures.Add("A KillerScan that can't take a result must not change the speed test.");
            Set("_HELP_STYLE", "record");
            if (await Tool() is not { } tool) { failures.Add("A KillerScan that takes a result must add the History options."); return; }

            var saved = await Test(tool, new { });
            if (!saved.TryGetProperty("history", out var history) || !history.GetProperty("saved").GetBoolean() || history.GetProperty("location").GetString() != "Main Office") failures.Add("A test is saved unless told otherwise: " + saved);
            if (saved.GetProperty("download").GetProperty("mbps").GetDouble() <= 0 || saved.GetProperty("server").GetString() != "https://speed.cloudflare.com") failures.Add("The result stays as it is: " + saved);
            var sent = File.ReadAllText(log).Split('\n', 2);
            var record = JsonDocument.Parse(sent[1]).RootElement;
            if (sent[0] != "/json") failures.Add("Without a Location KillerScan picks: " + sent[0]);
            var names = string.Join(' ', record.EnumerateObject().Select(property => property.Name));
            if (names != "startedAt endpoint downloadMbps uploadMbps idleLatencyMs jitterMs downloadLoadedLatencyMs uploadLoadedLatencyMs elapsedSeconds downloadStreams uploadStreams completed source") failures.Add("KillerScan gets: " + names);
            if (record.GetProperty("source").GetString() != "KillerMCP" || record.GetProperty("completed").GetBoolean() || !DateTimeOffset.TryParse(record.GetProperty("startedAt").GetString(), out var started) || DateTimeOffset.Now - started > TimeSpan.FromMinutes(1)) failures.Add("The record is wrong: " + record);

            await Test(tool, new { location = "Main Office" });
            if (!File.ReadAllText(log).StartsWith("/location Main Office /json\n", StringComparison.Ordinal)) failures.Add("The Location goes along: " + File.ReadAllText(log));

            File.Delete(log);
            if ((await Test(tool, new { saveToHistory = false })).TryGetProperty("history", out _) || File.Exists(log)) failures.Add("saveToHistory false saves nothing.");

            // A result that can't be saved is still a result.
            Set("_EXIT", "2");
            var kept = await Test(tool, new { location = "Nowhere" });
            if (!kept.TryGetProperty("download", out _) || kept.GetProperty("history").GetProperty("saved").GetBoolean() || !kept.GetProperty("history").GetProperty("reason").GetString()!.Contains("Nowhere", StringComparison.Ordinal)) failures.Add("The answer says why nothing was saved: " + kept);

            // Neither does a KillerScan that is gone by the time the test ends.
            var gone = Path.Combine(AppContext.BaseDirectory, "KillerScan-gone-" + Guid.NewGuid().ToString("N") + Path.GetExtension(Environment.ProcessPath!));
            File.Copy(Environment.ProcessPath!, gone);
            var orphan = (await KillerScanAdapter.CreateAsync(gone, client)).Single(adapter => adapter.Tool.Name == "test_internet_speed");
            File.Delete(gone);
            try { if ((await Test(orphan, new { })) is var alone && (!alone.TryGetProperty("download", out _) || alone.GetProperty("history").GetProperty("saved").GetBoolean())) failures.Add("The result without KillerScan: " + alone); }
            catch (InvalidOperationException exception) { failures.Add("The result was lost with KillerScan: " + exception.Message); }

            // KillerScan names its own command line option, which an agent doesn't have.
            Set("_EXIT", "3");
            var reason = (await Test(tool, new { })).GetProperty("history").GetProperty("reason").GetString()!;
            if (!reason.EndsWith("or name a Place with the location parameter.", StringComparison.Ordinal)) failures.Add("The reason names the tool's parameter: " + reason);
            foreach (var (said, expected) in new[]
            {
                ("Add /place to pick one.", "Add the location parameter to pick one."),
                ("Leave out /adapter to scan it.", "Leave out the adapter parameter to scan it."),
                ("Use /place and /adapter.", "Use location and adapter."),
                ("No such folder: /place/adapter or C:/place, and /json is no parameter.", "No such folder: /place/adapter or C:/place, and /json is no parameter."),
            })
            {
                var schema = new System.Text.Json.Nodes.JsonObject { ["properties"] = new System.Text.Json.Nodes.JsonObject { ["location"] = "", ["adapter"] = "" } };
                var told = AdapterHelpers.ParameterNames(said, schema);
                if (told != expected) failures.Add($"'{said}' became '{told}'");
            }
        }
        finally
        {
            foreach (var name in new[] { "", "_ARGS_LOG", "_HELP_STYLE", "_EXIT" }) Set(name, null);
            File.Delete(log);
        }
    }

    private sealed class FastLine : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null) await request.Content.CopyToAsync(Stream.Null, cancellationToken);
            var query = request.RequestUri!.Query;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[query.Length == 0 ? 0 : int.Parse(query["?bytes=".Length..])]) };
        }
    }

    private sealed class SilentDatabase : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.Host != "api.github.com") await Task.Delay(Timeout.Infinite, cancellationToken);
            var text = request.RequestUri.AbsolutePath == "/advisories" ? """[{"ghsa_id":"GHSA-aaaa-bbbb-cccc","summary":"Made up","severity":"high"}]""" : """{"items":[]}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text) };
        }
    }

    private sealed class Server(Func<Uri, (int Status, string Text)> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var (status, text) = answer(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(text) });
        }
    }
}
