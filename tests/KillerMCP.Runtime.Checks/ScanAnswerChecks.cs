using System.Text.Json;
using KillerMCP;
using KillerMCP.Services.Mcp;

/// <summary>Checks how KillerScan's answers reach an agent: one spelling of the names, a short history list, and its own words for a made-up MAC address.</summary>
internal static class ScanAnswerChecks
{
    private const string Variable = "KILLERMCP_SCAN_ANSWER_FIXTURE";

    /// <summary>Stands in for KillerScan, with the names it really uses.</summary>
    public static bool Serve(string[] args)
    {
        if (Environment.GetEnvironmentVariable(Variable) != "1" || args.Length == 0 || args[0].StartsWith("--review", StringComparison.Ordinal)) return false;
        switch (args[0])
        {
            case "/help": Console.Write("killerscan vendor <MAC>\nkillerscan vendor 00:11:22:33:44:55 /json\nkillerscan history [run]\n/ping <target> /watch <targets> /probe <IPv4>\n"); break;
            case "/ping": Console.Write("""{"target":"192.0.2.10","sent":1,"replies":[{"Sequence":1,"Address":"192.0.2.10","Success":true,"LatencyMs":3}]}"""); break;
            case "/probe": Console.Write("""[{"IpAddress":"192.168.50.20","OpenPorts":[80],"Recognition":{"DeviceName":"Example_Name"},"Ttl":null}]"""); break;
            // All scans first, then the speed tests, each newest first. KillerScan 2.0.2 and older has scans only, without a kind.
            // When it can't read the speed tests, it lists the scans, says so on its error output and still ends with 0.
            case "/history" when args.Contains("Damaged"):
                Console.Error.Write("Warning: the speed tests of \"Damaged\" are missing here, because they could not be read - the file is damaged.\r\n");
                Console.Write("""[{"number":1,"kind":"scan"},{"number":2,"kind":"scan"}]""");
                break;
            case "/history": Console.Write("[" + string.Join(',', Enumerable.Range(1, args.Contains("Older") ? 60 : 63).Select(number => args.Contains("Older") ? $$"""{"number":{{number}}}""" : $$"""{"number":{{number}},"kind":"{{(number > 60 ? "speedtest" : "scan")}}"}""")) + "]"); break;
            case "/vendor":
                Console.Write(args[1].StartsWith("02", StringComparison.Ordinal) ? """{"mac":"02:00:5E:00:00:01","vendor":"(Randomized)","known":false}""" : """{"mac":"00:00:5E:00:53:01","vendor":"","known":false}""");
                Environment.ExitCode = 3;
                break;
        }
        return true;
    }

    public static async Task RunAsync()
    {
        Environment.SetEnvironmentVariable(Variable, "1");
        try
        {
            var tools = (await KillerScanAdapter.CreateAsync(Environment.ProcessPath)).ToDictionary(item => item.Tool.Name);
            async Task Expect(string name, object input, string expected)
            {
                var result = await tools[name].CallAsync(JsonSerializer.SerializeToElement(input), CancellationToken.None);
                if (result.IsError || result.Text != expected) throw new InvalidOperationException($"{name}: expected\n  {expected}\ngot\n  {result.Text}");
            }
            async Task Runs(object input, params int[] expected)
            {
                var result = await tools["killerscan_list_history"].CallAsync(JsonSerializer.SerializeToElement(input), CancellationToken.None);
                using var list = JsonDocument.Parse(result.Text);
                if (!list.RootElement.EnumerateArray().Select(run => run.GetProperty("number").GetInt32()).SequenceEqual(expected))
                    throw new InvalidOperationException($"The history list must have the runs {string.Join(' ', expected)}: {result.Text}");
            }

            await Expect("killerscan_mac_vendor", new { mac = "02:00:5E:00:00:01" }, """{"mac":"02:00:5E:00:00:01","vendor":"(Randomized)","known":false}""");
            await Expect("killerscan_mac_vendor", new { mac = "00:00:5E:00:53:01" }, """{"mac":"00:00:5E:00:53:01","vendor":"Unknown","known":false}""");
            await Expect("killerscan_ping", new { target = "192.0.2.10" }, """{"target":"192.0.2.10","sent":1,"replies":[{"sequence":1,"address":"192.0.2.10","success":true,"latencyMs":3}]}""");
            await Expect("killerscan_probe_host", new { target = "192.168.50.20" }, """[{"ipAddress":"192.168.50.20","openPorts":[80],"recognition":{"deviceName":"Example_Name"},"ttl":null}]""");
            // The limit counts scans and speed tests on their own, so many scans never push the speed tests out.
            await Runs(new { }, [.. Enumerable.Range(1, 50), 61, 62, 63]);
            await Runs(new { limit = 2 }, 1, 2, 61, 62);
            await Runs(new { limit = 500 }, [.. Enumerable.Range(1, 63)]);
            await Runs(new { location = "Older" }, [.. Enumerable.Range(1, 50)]);
            // Without the warning it would look as if there were no speed tests. It is there whatever the limit is.
            await Expect("killerscan_list_history", new { location = "Damaged", limit = 1 }, """[{"number":1,"kind":"scan"},{"kind":"warning","message":"the speed tests of \"Damaged\" are missing here, because they could not be read - the file is damaged."}]""");
            var watch = ToolAliases.Apply("killerscan_watch_hosts", JsonSerializer.SerializeToElement(new { intervalSeconds = 2 })).GetRawText();
            if (watch != """{"interval":2}""") throw new InvalidOperationException("killerscan_watch_hosts must also take the name its answer uses: " + watch);
            Console.WriteLine("PASS KillerScan answers have one spelling, a short history list and KillerScan's own word for a made-up MAC address");
        }
        finally { Environment.SetEnvironmentVariable(Variable, null); }
    }
}
