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
            case "/history": Console.Write("[" + string.Join(',', Enumerable.Range(1, 60).Select(number => $$"""{"number":{{number}}}""")) + "]"); break;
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
            async Task Runs(object input, int expected)
            {
                var result = await tools["killerscan_list_history"].CallAsync(JsonSerializer.SerializeToElement(input), CancellationToken.None);
                using var list = JsonDocument.Parse(result.Text);
                if (list.RootElement.GetArrayLength() != expected || list.RootElement[0].GetProperty("number").GetInt32() != 1)
                    throw new InvalidOperationException($"The history list must have its newest {expected} runs: {result.Text}");
            }

            await Expect("killerscan_mac_vendor", new { mac = "02:00:5E:00:00:01" }, """{"mac":"02:00:5E:00:00:01","vendor":"(Randomized)","known":false}""");
            await Expect("killerscan_mac_vendor", new { mac = "00:00:5E:00:53:01" }, """{"mac":"00:00:5E:00:53:01","vendor":"Unknown","known":false}""");
            await Expect("killerscan_ping", new { target = "192.0.2.10" }, """{"target":"192.0.2.10","sent":1,"replies":[{"sequence":1,"address":"192.0.2.10","success":true,"latencyMs":3}]}""");
            await Expect("killerscan_probe_host", new { target = "192.168.50.20" }, """[{"ipAddress":"192.168.50.20","openPorts":[80],"recognition":{"deviceName":"Example_Name"},"ttl":null}]""");
            await Runs(new { }, 50);
            await Runs(new { limit = 2 }, 2);
            await Runs(new { limit = 500 }, 60);
            var watch = ToolAliases.Apply("killerscan_watch_hosts", JsonSerializer.SerializeToElement(new { intervalSeconds = 2 })).GetRawText();
            if (watch != """{"interval":2}""") throw new InvalidOperationException("killerscan_watch_hosts must also take the name its answer uses: " + watch);
            Console.WriteLine("PASS KillerScan answers have one spelling, a short history list and KillerScan's own word for a made-up MAC address");
        }
        finally { Environment.SetEnvironmentVariable(Variable, null); }
    }
}
