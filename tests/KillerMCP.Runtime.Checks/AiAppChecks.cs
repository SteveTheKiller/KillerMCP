using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

/// <summary>
/// The two tools for the other AI apps on this computer, called through the real host and the real configurator beside
/// it. Every settings file is redirected, so nobody's own apps are read or changed.
/// </summary>
internal static class AiAppChecks
{
    public static async Task RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "killermcp-ai-apps-" + Guid.NewGuid().ToString("N"));
        try
        {
            var alone = CopyHost(Path.Combine(root, "alone"), withConfigurator: false);
            var installed = CopyHost(Path.Combine(root, "installed"), withConfigurator: true);
            await ToolsAsync(installed, Path.Combine(root, "apps"));
            Offers(Path.GetDirectoryName(installed)!);

            await CancelledAsync(CopyHost(Path.Combine(root, "slow"), withConfigurator: false), Path.Combine(root, "cancelled"));

            // Without the configurator the answer says what is missing, not that something failed.
            await using var host = Start(alone, Path.Combine(root, "none"));
            var (text, error) = await host.CallAsync("killermcp_list_ai_apps", new { });
            Check(error && text.Contains("KillerMCP.Configure", StringComparison.Ordinal) && !text.Contains("unexpectedly", StringComparison.Ordinal), text);
        }
        finally { try { Directory.Delete(root, true); } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { } }
        Console.WriteLine("PASS: AI app tools.");
    }

    /// <summary>Stands in for a configurator that takes a while. It says when it starts, and again when it is done.</summary>
    public static bool Serve(string[] args)
    {
        if (Environment.GetEnvironmentVariable("KILLERMCP_FAKE_CONFIGURE") is not { Length: > 0 } folder || args.Length == 0 || args[0].StartsWith('-')) return false;
        File.WriteAllText(Path.Combine(folder, args[0] + ".started"), "");
        Thread.Sleep(2000);
        File.WriteAllText(Path.Combine(folder, args[0] + ".done"), "");
        return true;
    }

    // A change to an app's settings that has begun is finished, also when the client no longer waits for it. A look isn't.
    private static async Task CancelledAsync(string executable, string folder)
    {
        File.Copy(Environment.ProcessPath!, Path.Combine(Path.GetDirectoryName(executable)!, OperatingSystem.IsWindows() ? "KillerMCP.Configure.exe" : "KillerMCP.Configure"));
        Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CONFIGURE", folder);
        try
        {
            await using var host = Start(executable, folder);
            foreach (var (name, arguments, command, finishes) in new (string, object, string, bool)[] { ("killermcp_connect_ai_app", new { app = "Cursor", action = "connect" }, "connect", true), ("killermcp_list_ai_apps", new { }, "status", false) })
            {
                host.Begin(name, arguments);
                for (var wait = 0; !File.Exists(Path.Combine(folder, command + ".started")); wait++)
                {
                    Check(wait < 200, command + " never started.");
                    await Task.Delay(100);
                }
                host.CancelLast();
                await Task.Delay(4000);
                Check(File.Exists(Path.Combine(folder, command + ".done")) == finishes, $"After a cancel, {command} finished: {!finishes}");
            }
        }
        finally { Environment.SetEnvironmentVariable("KILLERMCP_FAKE_CONFIGURE", null); }
    }

    // Only an installed KillerMCP asks about a new app, and a test host never does with the real user's choices.
    private static void Offers(string folder)
    {
        string? nothing(string name) => null;
        string? testHost(string name) => name == "KILLERMCP_UPDATE_CACHE" ? "update.json" : null;
        Check(!KillerMCP.AiAppOffer.CanAsk(folder, nothing), "It asked without the window.");
        var notifier = Path.Combine(folder, "KillerMCP.Notify.exe");
        File.WriteAllText(notifier, "stand-in");
        Check(KillerMCP.AiAppOffer.CanAsk(folder, nothing) == OperatingSystem.IsWindows(), "An installed KillerMCP did not ask.");
        Check(!KillerMCP.AiAppOffer.CanAsk(folder, testHost), "A test host asked.");
        if (OperatingSystem.IsWindows()) Check(KillerMCP.AiAppOffer.CanAsk(folder, name => testHost(name) ?? "ai-apps.json"), "A test host with its own choices did not ask.");
        File.Delete(notifier);
    }

    private static async Task ToolsAsync(string executable, string folder)
    {
        await using var host = Start(executable, folder);
        var cursor = Path.Combine(folder, "CURSOR.json");

        var (listed, error) = await host.CallAsync("killermcp_list_ai_apps", new { });
        Check(!error, listed);
        var apps = JsonNode.Parse(listed)!["apps"]!.AsArray();
        // The names the connect tool takes are the ones the configurator knows.
        var schema = JsonSerializer.Serialize(KillerMCP.Features.Tools.BuiltInTools.Definitions.Single(tool => KillerMCP.Services.Mcp.ToolSession.NameOf(tool) == "killermcp_connect_ai_app"));
        Check(apps.Count == 8 && apps.All(app => schema.Contains("\"" + app!["name"]!.GetValue<string>() + "\"", StringComparison.Ordinal)), listed);
        Check(State(apps, "Cursor") == "notConnected" && State(apps, "Codex") == "notInstalled", listed);

        // Where an app keeps its settings is only told when the user has to change them by hand.
        Check(!listed.Contains(folder, StringComparison.OrdinalIgnoreCase) && !listed.Contains("CURSOR.json", StringComparison.Ordinal), listed);

        // The read-only runner refuses the tool that writes, and nothing is written.
        var (refused, refusedError) = await host.CallAsync("killermcp_run_readonly", new { name = "killermcp_connect_ai_app", arguments = new { app = "Cursor", action = "connect" } });
        Check(refusedError && !File.Exists(cursor), refused);

        var (connected, connectError) = await host.CallAsync("killermcp_connect_ai_app", new { app = "Cursor", action = "connect" });
        Check(!connectError && connected.Contains("Restart Cursor", StringComparison.Ordinal), connected);
        var command = JsonNode.Parse(File.ReadAllText(cursor))!["mcpServers"]!["killermcp"]!["command"]!.GetValue<string>();
        Check(string.Equals(command, executable, StringComparison.OrdinalIgnoreCase), command);

        var (declined, declineError) = await host.CallAsync("killermcp_connect_ai_app", new { app = "Windsurf", action = "never" });
        Check(!declineError && declined.Contains("Windsurf", StringComparison.Ordinal), declined);
        (listed, _) = await host.CallAsync("killermcp_list_ai_apps", new { });
        apps = JsonNode.Parse(listed)!["apps"]!.AsArray();
        Check(State(apps, "Cursor") == "connected", listed);
        Check(!apps.Single(app => app!["name"]!.GetValue<string>() == "Windsurf")!["offer"]!.GetValue<bool>(), listed);

        var (removed, removeError) = await host.CallAsync("killermcp_connect_ai_app", new { app = "Cursor", action = "disconnect" });
        Check(!removeError && !File.ReadAllText(cursor).Contains("killermcp", StringComparison.Ordinal), removed);

        // Only a supported app can be named, and one that isn't here says so in plain words.
        foreach (var name in new[] { "Notepad", "--json", cursor })
        {
            var (wrong, wrongError) = await host.CallAsync("killermcp_connect_ai_app", new { app = name, action = "connect" });
            Check(wrongError && wrong.Contains("Cursor", StringComparison.Ordinal), wrong);
        }
        var (missing, missingError) = await host.CallAsync("killermcp_connect_ai_app", new { app = "Codex", action = "connect" });
        Check(missingError && missing == "Codex was not found on this computer.", missing);
    }

    private static string State(JsonArray apps, string name) => apps.Single(app => app!["name"]!.GetValue<string>() == name)!["state"]!.GetValue<string>();

    private static void Check(bool good, string answer, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!good) throw new InvalidOperationException($"AiAppChecks line {line}: {answer}");
    }

    private static string CopyHost(string folder, bool withConfigurator)
    {
        Directory.CreateDirectory(folder);
        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory).Where(file => !Path.GetFileName(file).StartsWith("KillerMCP.Configure", StringComparison.Ordinal)))
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        if (withConfigurator)
        {
            // bin/<configuration>/net10.0 of this project, and the same folder of the configurator's.
            var output = new DirectoryInfo(AppContext.BaseDirectory);
            var source = Path.Combine(output.Parent!.Parent!.Parent!.Parent!.Parent!.FullName, "Configuration", "bin", output.Parent.Name, output.Name);
            foreach (var file in Directory.EnumerateFiles(source, "KillerMCP.Configure*")) File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        }
        return Path.Combine(folder, OperatingSystem.IsWindows() ? "KillerMCP.exe" : "KillerMCP");
    }

    private static Host Start(string executable, string folder)
    {
        Directory.CreateDirectory(folder);
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        info.Environment.Remove("KILLERMCP_ALL_TOOLS");
        info.Environment["KILLERMCP_UPDATE_API"] = "http://127.0.0.1:9/latest";
        info.Environment["KILLERMCP_UPDATE_CACHE"] = Path.Combine(folder, "update.json");
        info.Environment["KILLERMCP_STATE_DIR"] = Path.Combine(folder, "state");
        info.Environment["KILLERMCP_TOOL_CALL_LOG"] = Path.Combine(folder, "calls.jsonl");
        info.Environment["PATH"] = string.Empty;
        info.Environment["CODEX_CLI_PATH"] = Path.Combine(folder, "no-codex");
        info.Environment["KILLERMCP_TEST_AI_APPS"] = Path.Combine(folder, "choices", "ai-apps.json");
        foreach (var client in new[] { "CLAUDE", "CURSOR", "COPILOT", "GEMINI", "ANTIGRAVITY", "WINDSURF", "CLAUDE_DESKTOP" })
            info.Environment[$"KILLERMCP_TEST_{client}_CONFIG"] = Path.Combine(folder, client + ".json");
        foreach (var app in new[] { "KILLERPDF", "KILLERNOTES", "KILLERSHELL", "KILLERSCAN", "KILLERSHOT", "KILLENDAR", "KILLERBENCH" })
            info.Environment[app + "_CLI"] = Path.Combine(folder, "missing.exe");
        var process = Process.Start(info)!;
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();
        return new Host(process);
    }

    private sealed class Host(Process process) : IAsyncDisposable
    {
        private int nextId;

        public void Begin(string name, object arguments) => Send(new { jsonrpc = "2.0", id = ++nextId, method = "tools/call", @params = new { name, arguments } });

        public void CancelLast() => Send(new { jsonrpc = "2.0", method = "notifications/cancelled", @params = new { requestId = nextId } });

        private void Send(object message)
        {
            process.StandardInput.WriteLine(JsonSerializer.Serialize(message));
            process.StandardInput.Flush();
        }

        public async Task<(string Text, bool Error)> CallAsync(string name, object arguments)
        {
            Begin(name, arguments);
            var id = nextId;
            while (true)
            {
                var line = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(60)) ?? throw new InvalidOperationException("KillerMCP closed during " + name);
                var message = JsonDocument.Parse(line).RootElement;
                if (!message.TryGetProperty("id", out var reply) || reply.ValueKind != JsonValueKind.Number || reply.GetInt32() != id) continue;
                if (message.TryGetProperty("error", out var error)) return (error.GetProperty("message").GetString()!, true);
                var result = message.GetProperty("result");
                return (result.GetProperty("content")[0].GetProperty("text").GetString()!, result.TryGetProperty("isError", out var failed) && failed.GetBoolean());
            }
        }

        public ValueTask DisposeAsync()
        {
            try { process.StandardInput.Close(); } catch (IOException) { }
            if (!process.WaitForExit(10_000)) process.Kill(true);
            process.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
