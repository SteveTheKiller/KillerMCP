using System.Diagnostics;
using System.Text.Json;

namespace KillerMCP.Configuration;

public static partial class ClientConfiguration
{
    private const string WarningPrefix = "Warning: ";
    private static readonly string[] SettingsOverrides = ["KILLERMCP_TEST_CLAUDE_CONFIG", "KILLERMCP_TEST_CURSOR_CONFIG", "KILLERMCP_TEST_COPILOT_CONFIG",
        "KILLERMCP_TEST_GEMINI_CONFIG", "KILLERMCP_TEST_ANTIGRAVITY_CONFIG", "KILLERMCP_TEST_WINDSURF_CONFIG", "KILLERMCP_TEST_CLAUDE_DESKTOP_CONFIG"];

    public static IReadOnlyList<string> RegisterAll(string executablePath, IReadOnlyDictionary<string, string?>? environment = null) => Configure(executablePath, remove: false, update: false, environment);
    /// <summary>Refreshes the apps that have KillerMCP. An app without it waits for the user, who didn't start this.</summary>
    public static IReadOnlyList<string> UpdateAll(string executablePath, IReadOnlyDictionary<string, string?>? environment = null) => Configure(executablePath, remove: false, update: true, environment);
    public static IReadOnlyList<string> RemoveAll(string executablePath, IReadOnlyDictionary<string, string?>? environment = null) => Configure(executablePath, remove: true, update: false, environment);

    private static IReadOnlyList<string> Configure(string executablePath, bool remove, bool update, IReadOnlyDictionary<string, string?>? environment)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        if (!Path.IsPathFullyQualified(executablePath)) throw new ArgumentException("KillerMCP executable path must be absolute.");
        var values = environment ?? ReadEnvironment();
        var codex = FindCodex(values);
        var clients = JsonClients(values);
        var choices = Choices(values);
        IReadOnlyList<string> messages;
        if (remove)
        {
            messages = RemoveEverywhere(codex, WithOldAntigravityFile(clients, values), executablePath);
            choices.Clear();
        }
        else
        {
            var alone = LeftAlone(choices, codex, clients, executablePath);
            // Status saves each of these as new, so the user can still be asked.
            var undecided = update ? Status(executablePath, values).Where(app => app.State == NotConnected && !alone.Contains(app.Name)).Select(app => app.Name).ToHashSet(StringComparer.Ordinal) : [];
            bool Wanted(string name) => !alone.Contains(name) && !undecided.Contains(name);
            JsonClient[] wanted = [.. clients.Where(client => Wanted(client.Name))];
            messages = RegisterEverywhere(Wanted("Codex") ? codex : null, wanted, executablePath);
            var codexConnected = codex is not null && Wanted("Codex") && !messages.Any(message => message.StartsWith(WarningPrefix + "Codex", StringComparison.Ordinal));
            choices.Update(saved =>
            {
                foreach (var client in wanted.Where(client => JsonState(client, executablePath).State == Connected)) saved[client.Name] = ClientChoices.Connected;
                if (codexConnected) saved["Codex"] = ClientChoices.Connected;
            });
            messages = [.. messages, .. SupportedApps.Where(alone.Contains).Select(name => $"{name} was left alone, because you chose not to connect it."),
                .. SupportedApps.Where(undecided.Contains).Select(name => $"{name} was left alone, because nobody has chosen to connect it yet.")];
        }
        // Codex is installed, but not in a form KillerMCP can run, so the user makes the change.
        if (codex is null && CodexScript(values) is { } script)
            messages = [.. messages, WarningPrefix + UnusableCodex(script, remove ? "codex mcp remove killermcp" : "codex mcp add killermcp -- " + Quote(executablePath))];
        return messages;
    }

    private static string? CodexScript(IReadOnlyDictionary<string, string?> values) => OperatingSystem.IsWindows() ? FindOnPath("codex.cmd", values) : null;

    private static string UnusableCodex(string script, string command) =>
        $"Codex was found at {script}, but KillerMCP could not find the Codex program it starts, so Codex was left unchanged. Run: {command}";

    // Antigravity moved its settings to ~/.gemini/config. An entry written to the old file before that move
    // still starts KillerMCP if Antigravity falls back to it, so removing KillerMCP clears that file as well.
    private static IReadOnlyList<JsonClient> WithOldAntigravityFile(IReadOnlyList<JsonClient> clients, IReadOnlyDictionary<string, string?> values)
    {
        if (Value(values, "KILLERMCP_TEST_ANTIGRAVITY_CONFIG") is not null) return clients;
        var legacy = Path.GetFullPath(Path.Combine(Folders(values).Profile, ".gemini", "antigravity", "mcp_config.json"));
        return File.Exists(legacy) && !clients.Any(client => PathEquals(client.Path, legacy)) ? [.. clients, new JsonClient("Antigravity", legacy, false)] : clients;
    }

    private static string ServerName(JsonClient client) => client.Name == "Claude Desktop" ? "KillerMCP" : "killermcp";

    // Every client is checked before any is changed. After a later failure, completed settings
    // writes are preserved and reported for review, so rollback cannot overwrite another app's save.
    private static IReadOnlyList<string> RegisterEverywhere(string? codex, IReadOnlyList<JsonClient> clients, string executablePath)
    {
        var messages = new List<string>();
        var writable = new List<JsonClient>();
        foreach (var client in clients)
        {
            try
            {
                ClientRegistration.CheckJsonClient(client.Path, client.Name, executablePath, client.IncludeStdioType, ServerName(client));
                writable.Add(client);
            }
            catch (CommentedSettingsException exception)
            {
                // Comments would be lost on rewrite, so the user adds the entry and the other clients go ahead.
                messages.Add("Warning: " + exception.Message);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
            {
                // One client's broken, conflicting or interrupted settings, including repeated keys or an unusable command, skip that client only, so the
                // install and its security fixes still land for everything else.
                messages.Add($"Warning: {client.Name} was skipped. {exception.Message}");
            }
        }
        if (codex is not null) CheckCodex(codex, executablePath);
        var changed = new List<ClientRegistration.Change>();
        try
        {
            foreach (var client in writable)
            {
                var registered = ClientRegistration.RegisterTracked(client.Path, client.Name, executablePath, client.IncludeStdioType, ServerName(client));
                messages.Add(registered.Message);
                if (registered.Change is { } change) changed.Add(change);
            }
            if (codex is not null) messages.Add(RegisterCodex(codex, executablePath));
        }
        catch (Exception failure)
        {
            if (changed.Count > 0)
                throw new InvalidOperationException(failure.Message + " Registration rollback was not attempted because it could overwrite another app's settings. These settings files were updated before the failure: " + string.Join(", ", changed.Select(change => change.Path)) + ". Review their KillerMCP entries before connecting; setup may have restored or removed the installation.", failure);
            throw;
        }
        return messages;
    }

    // Uninstall removes KillerMCP from every client it can. A client it cannot change is reported
    // instead of stopping the rest.
    private static IReadOnlyList<string> RemoveEverywhere(string? codex, IReadOnlyList<JsonClient> clients, string executablePath)
    {
        var messages = new List<string>();
        if (codex is not null)
        {
            try { messages.Add(RemoveCodex(codex, executablePath)); }
            catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or IOException or System.ComponentModel.Win32Exception)
            {
                messages.Add("Warning: Codex was left unchanged. " + exception.Message + " Remove its killermcp server with: codex mcp remove killermcp");
            }
        }
        foreach (var client in clients)
        {
            try
            {
                if (ClientRegistration.RemoveJsonClient(client.Path, client.Name, executablePath, client.IncludeStdioType, ServerName(client))) messages.Add($"KillerMCP was removed from {client.Name}.");
            }
            catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                messages.Add($"Warning: {client.Name} was left unchanged. {exception.Message} Remove the {ServerName(client)} entry from {client.Path} if it is still there.");
            }
        }
        return messages;
    }

    private static void CheckCodex(string codex, string executablePath)
    {
        var existing = Run(codex, ["mcp", "get", "killermcp", "--json"]);
        if (existing.ExitCode == 0)
        {
            if (MatchesCodex(existing.StandardOutput, executablePath) || TryReadLegacyCodex(existing.StandardOutput, executablePath, out _, out _)) return;
            throw new InvalidOperationException("Codex already has a different killermcp connection. Its settings were left unchanged.");
        }
        if (!existing.StandardError.Contains("No MCP server named", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Codex could not read its MCP configuration: " + existing.StandardError.Trim());
    }

    public static IReadOnlyList<JsonClient> JsonClients(IReadOnlyDictionary<string, string?>? environment = null) =>
        [.. Candidates(environment ?? ReadEnvironment()).Where(candidate => candidate.Installed).Select(candidate => candidate.Client)];

    // Certain is false when only something the app shares with another one was found, such as VS Code for GitHub Copilot.
    // Setup connects such an app anyway, but nothing is offered under its name.
    private sealed record Candidate(JsonClient Client, bool Installed, bool Certain);

    // Every client KillerMCP can write settings for, found or not.
    private static List<Candidate> Candidates(IReadOnlyDictionary<string, string?> values)
    {
        var (profile, roaming, local) = Folders(values);
        var programFiles = Value(values, "ProgramFiles") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        // Linux has no Program Files, so that path is empty there and would name a file in the current folder.
        bool HasProgram(params string[] parts) => OperatingSystem.IsWindows() && File.Exists(Path.Combine(parts));
        var clients = new List<Candidate>();
        Add(clients, values, "KILLERMCP_TEST_CLAUDE_CONFIG", "Claude Code", Path.Combine(profile, ".claude.json"),
            FindExecutable("CLAUDE_CLI_PATH", OperatingSystem.IsWindows() ? "claude.exe" : "claude", values) is not null || File.Exists(Path.Combine(profile, ".claude.json")), true);
        Add(clients, values, "KILLERMCP_TEST_CURSOR_CONFIG", "Cursor", Path.Combine(profile, ".cursor", "mcp.json"),
            FindOnPath(OperatingSystem.IsWindows() ? "cursor.exe" : "cursor", values) is not null || Directory.Exists(Path.Combine(profile, ".cursor")) || HasProgram(local, "Programs", "Cursor", "Cursor.exe") || HasProgram(programFiles, "Cursor", "Cursor.exe"));
        Add(clients, values, "KILLERMCP_TEST_COPILOT_CONFIG", "GitHub Copilot", Path.Combine(profile, ".copilot", "mcp-config.json"),
            FindOnPath(OperatingSystem.IsWindows() ? "copilot.exe" : "copilot", values) is not null || FindOnPath(OperatingSystem.IsWindows() ? "code.exe" : "code", values) is not null || Directory.Exists(Path.Combine(profile, ".copilot")),
            certain: FindOnPath(OperatingSystem.IsWindows() ? "copilot.exe" : "copilot", values) is not null || Directory.Exists(Path.Combine(profile, ".copilot")));
        Add(clients, values, "KILLERMCP_TEST_GEMINI_CONFIG", "Gemini CLI", Path.Combine(profile, ".gemini", "settings.json"),
            FindOnPath(OperatingSystem.IsWindows() ? "gemini.exe" : "gemini", values) is not null || Directory.Exists(Path.Combine(profile, ".gemini")),
            // Antigravity keeps its files in ~/.gemini too, and npm installs Gemini CLI as gemini.cmd.
            certain: File.Exists(Path.Combine(profile, ".gemini", "settings.json")) || FindOnPath(OperatingSystem.IsWindows() ? "gemini.exe" : "gemini", values) is not null
                || OperatingSystem.IsWindows() && FindOnPath("gemini.cmd", values) is not null);
        string antigravityConfigDirectory = Path.Combine(profile, ".gemini", "config");
        string antigravityConfig = Path.Combine(antigravityConfigDirectory, "mcp_config.json");
        string antigravityDataDirectory = Path.Combine(profile, ".gemini", "antigravity");
        string legacyAntigravityConfig = Path.Combine(antigravityDataDirectory, "mcp_config.json");
        string selectedAntigravityConfig = !File.Exists(antigravityConfig) && !Directory.Exists(antigravityConfigDirectory) && File.Exists(legacyAntigravityConfig)
            ? legacyAntigravityConfig : antigravityConfig;
        bool antigravityInstalled = FindOnPath(OperatingSystem.IsWindows() ? "agy.exe" : "agy", values) is not null
            || FindOnPath(OperatingSystem.IsWindows() ? "antigravity.exe" : "antigravity", values) is not null
            || Directory.Exists(antigravityConfigDirectory)
            || Directory.Exists(antigravityDataDirectory)
            || Directory.Exists(Path.Combine(profile, ".gemini", "antigravity-cli"))
            || HasProgram(local, "agy", "bin", "agy.exe")
            || HasProgram(local, "Programs", "Antigravity", "Antigravity.exe")
            || HasProgram(programFiles, "Antigravity", "Antigravity.exe")
            || (!OperatingSystem.IsWindows() && File.Exists(Path.Combine(profile, ".local", "bin", "agy")));
        Add(clients, values, "KILLERMCP_TEST_ANTIGRAVITY_CONFIG", "Antigravity", selectedAntigravityConfig, antigravityInstalled);
        Add(clients, values, "KILLERMCP_TEST_WINDSURF_CONFIG", "Windsurf", Path.Combine(profile, ".codeium", "windsurf", "mcp_config.json"),
            FindOnPath(OperatingSystem.IsWindows() ? "windsurf.exe" : "windsurf", values) is not null || Directory.Exists(Path.Combine(profile, ".codeium", "windsurf")) || HasProgram(local, "Programs", "Windsurf", "Windsurf.exe"));
        string ordinaryClaudeDirectory = Path.Combine(roaming, "Claude");
        string ordinaryClaudeConfig = Path.Combine(ordinaryClaudeDirectory, "claude_desktop_config.json");
        string? packagedClaudeConfig = FindPackagedClaudeConfig(local);
        string claudeConfig = packagedClaudeConfig is not null && (File.Exists(packagedClaudeConfig) || !Directory.Exists(ordinaryClaudeDirectory))
            ? packagedClaudeConfig : ordinaryClaudeConfig;
        Add(clients, values, "KILLERMCP_TEST_CLAUDE_DESKTOP_CONFIG", "Claude Desktop", claudeConfig,
            Directory.Exists(ordinaryClaudeDirectory) || HasProgram(local, "Programs", "Claude", "Claude.exe") || HasProgram(local, "AnthropicClaude", "claude.exe") || HasProgram(programFiles, "Claude", "Claude.exe") || packagedClaudeConfig is not null);
        return clients;
    }

    private static string? FindPackagedClaudeConfig(string local)
    {
        try
        {
            string packages = Path.Combine(local, "Packages");
            if (!Directory.Exists(packages)) return null;
            string[] configurations = Directory.EnumerateDirectories(packages, "Claude_*", SearchOption.TopDirectoryOnly)
                .Select(directory => Path.Combine(directory, "LocalCache", "Roaming", "Claude", "claude_desktop_config.json"))
                .ToArray();
            return configurations.FirstOrDefault(File.Exists) ?? configurations.FirstOrDefault();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static string RegisterCodex(string codex, string executablePath)
    {
        var existing = Run(codex, ["mcp", "get", "killermcp", "--json"]);
        if (existing.ExitCode == 0)
        {
            if (MatchesCodex(existing.StandardOutput, executablePath)) return "Codex already has the correct KillerMCP connection.";
            if (!TryReadLegacyCodex(existing.StandardOutput, executablePath, out _, out _)) throw new InvalidOperationException("Codex already has a different killermcp connection. Its settings were left unchanged.");
            // Codex add replaces an existing entry in one settings update.
            // Never remove the old connection before its replacement is ready.
            if (HasCustomCodexSettings(existing.StandardOutput))
                return "Warning: Codex has customized KillerMCP settings. Edit its killermcp connection manually, keeping those settings, changing command to " + Quote(executablePath) + " and clearing args.";
            Exception? failure = null;
            try
            {
                var upgraded = Run(codex, ["mcp", "add", "killermcp", "--", executablePath]);
                if (upgraded.ExitCode != 0) failure = new InvalidOperationException(upgraded.StandardError.Trim());
            }
            catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or IOException) { failure = exception; }
            var upgradedState = Run(codex, ["mcp", "get", "killermcp", "--json"]);
            if (upgradedState.ExitCode != 0 || !MatchesCodex(upgradedState.StandardOutput, executablePath))
            {
                var status = upgradedState.ExitCode == 0 && TryReadLegacyCodex(upgradedState.StandardOutput, executablePath, out _, out _)
                    ? "The previous Codex connection is still configured." : "Inspect the current connection with codex mcp get killermcp.";
                throw new InvalidOperationException("Codex did not save the native KillerMCP connection. " + status, failure);
            }
            return "KillerMCP was upgraded in Codex.";
        }
        if (!existing.StandardError.Contains("No MCP server named", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Codex could not read its MCP configuration: " + existing.StandardError.Trim());
        var added = Run(codex, ["mcp", "add", "killermcp", "--", executablePath]);
        if (added.ExitCode != 0) throw new InvalidOperationException("Codex could not add the KillerMCP connection: " + added.StandardError.Trim());
        var saved = Run(codex, ["mcp", "get", "killermcp", "--json"]);
        if (saved.ExitCode != 0 || !MatchesCodex(saved.StandardOutput, executablePath)) throw new InvalidOperationException("Codex did not save the expected KillerMCP connection.");
        return "KillerMCP was added to Codex.";
    }

    private static string RemoveCodex(string codex, string executablePath)
    {
        var existing = Run(codex, ["mcp", "get", "killermcp", "--json"]);
        if (existing.ExitCode != 0)
        {
            if (existing.StandardError.Contains("No MCP server named", StringComparison.OrdinalIgnoreCase)) return "Codex has no KillerMCP connection.";
            throw new InvalidOperationException("Codex could not read its MCP configuration: " + existing.StandardError.Trim());
        }
        if (!MatchesCodex(existing.StandardOutput, executablePath)) throw new InvalidOperationException("Codex has a different killermcp connection. It was left unchanged.");
        var removed = Run(codex, ["mcp", "remove", "killermcp"]);
        if (removed.ExitCode != 0) throw new InvalidOperationException("Codex could not remove its KillerMCP connection: " + removed.StandardError.Trim());
        return "KillerMCP was removed from Codex.";
    }

    private static bool HasCustomCodexSettings(string json)
    {
        using var document = JsonDocument.Parse(json);
        foreach (var field in document.RootElement.EnumerateObject())
        {
            if (field.Name == "transport") continue;
            if (field.Name == "name" && field.Value.ToString() == "killermcp") continue;
            if (field.Name == "enabled" && field.Value.ValueKind == JsonValueKind.True) continue;
            if (field.Value.ValueKind != JsonValueKind.Null) return true;
        }
        return document.RootElement.GetProperty("transport").EnumerateObject().Any(field =>
            field.Name is not ("type" or "command" or "args") && field.Value.ValueKind != JsonValueKind.Null
            && !(field.Name == "env_vars" && field.Value.ValueKind == JsonValueKind.Array && field.Value.GetArrayLength() == 0));
    }

    private static bool MatchesCodex(string json, string executablePath)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var transport = document.RootElement.GetProperty("transport");
            return transport.GetProperty("type").GetString() == "stdio" && PathEquals(transport.GetProperty("command").GetString()!, executablePath) && transport.GetProperty("args").GetArrayLength() == 0;
        }
        catch { return false; }
    }

    private static bool TryReadLegacyCodex(string json, string executablePath, out string command, out string[] arguments)
    {
        command = string.Empty;
        arguments = [];
        try
        {
            using var document = JsonDocument.Parse(json);
            var transport = document.RootElement.GetProperty("transport");
            var directory = Path.GetDirectoryName(executablePath)!;
            command = transport.GetProperty("command").GetString()!;
            arguments = transport.GetProperty("args").EnumerateArray().Select(value => value.GetString()!).ToArray();
            return transport.GetProperty("type").GetString() == "stdio"
                && PathEquals(command, Path.Combine(directory, OperatingSystem.IsWindows() ? "node.exe" : "node"))
                && arguments.Length == 1
                && PathEquals(arguments[0], Path.Combine(directory, "killermcp.mjs"));
        }
        catch { command = string.Empty; arguments = []; return false; }
    }

    private static void Add(List<Candidate> clients, IReadOnlyDictionary<string, string?> environment, string overrideName, string name, string normalPath, bool installed, bool includeStdioType = false, bool certain = true)
    {
        var overridePath = Value(environment, overrideName);
        clients.Add(new(new JsonClient(name, Path.GetFullPath(overridePath ?? normalPath), includeStdioType), installed || overridePath is not null, certain || overridePath is not null));
    }

    private static string? FindExecutable(string overrideName, string executable, IReadOnlyDictionary<string, string?> environment)
    {
        var configured = Value(environment, overrideName);
        return !string.IsNullOrWhiteSpace(configured) && File.Exists(configured) ? Path.GetFullPath(configured) : FindOnPath(executable, environment);
    }

    internal static string? FindCodex(IReadOnlyDictionary<string, string?> environment)
    {
        var configured = Value(environment, "CODEX_CLI_PATH");
        if (!string.IsNullOrWhiteSpace(configured)) return File.Exists(configured) ? Path.GetFullPath(configured) : null;
        var found = FindOnPath(OperatingSystem.IsWindows() ? "codex.exe" : "codex", environment);
        if (found is not null || !OperatingSystem.IsWindows()) return found;
        if (FindOnPath("codex.cmd", environment) is { } script && NpmCodex(script) is { } bundled) return bundled;
        var local = Value(environment, "LOCALAPPDATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var root = Path.Combine(local, "OpenAI", "Codex", "bin");
        try
        {
            return Directory.Exists(root)
                ? Directory.GetFiles(root, "codex.exe", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
                : null;
        }
        catch { return null; }
    }

    // npm installs Codex as codex.cmd, which starts the program bundled in its package with the same
    // arguments, so that program is run directly instead of through cmd.exe. The package can carry a
    // program for each Windows architecture in a folder named for its target, so only the one for this
    // PC is used; npm gives every file the same date, so dates cannot tell them apart.
    private static string? NpmCodex(string script)
    {
        var package = Path.Combine(Path.GetDirectoryName(script)!, "node_modules", "@openai", "codex");
        var target = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64
            ? "aarch64-pc-windows-msvc"
            : "x86_64-pc-windows-msvc";
        try
        {
            if (!Directory.Exists(package)) return null;
            var expected = Path.Combine(package, "vendor", target, "codex", "codex.exe");
            if (File.Exists(expected)) return expected;
            var marker = Path.DirectorySeparatorChar + target + Path.DirectorySeparatorChar;
            return Directory.GetFiles(package, "codex.exe", SearchOption.AllDirectories)
                .Where(path => path.Contains(marker, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string Quote(string value) => "\"" + value + "\"";

    private static string? FindOnPath(string executable, IReadOnlyDictionary<string, string?> environment)
    {
        foreach (var directory in (Value(environment, "PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try { var path = Path.Combine(directory.Trim('"'), executable); if (File.Exists(path)) return Path.GetFullPath(path); }
            catch { }
        }
        return null;
    }

    private static CommandResult Run(string executable, IEnumerable<string> arguments)
    {
        using var process = new Process { StartInfo = new ProcessStartInfo { FileName = executable, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } };
        foreach (var argument in arguments) process.StartInfo.ArgumentList.Add(argument);
        try
        {
            if (!process.Start()) return new CommandResult(1, string.Empty, "Process did not start.");
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new InvalidOperationException($"Codex could not be started from {executable}: {exception.Message}", exception);
        }
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var output = ReadCommandOutputAsync(process.StandardOutput, deadline.Token);
        var error = ReadCommandOutputAsync(process.StandardError, deadline.Token);
        try
        {
            Task.WhenAll(process.WaitForExitAsync(deadline.Token), output, error)
                .WaitAsync(deadline.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            try { if (!process.HasExited) process.Kill(true); }
            catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            throw new TimeoutException("Client configuration command timed out.");
        }
        return new CommandResult(process.ExitCode, output.Result, error.Result);
    }

    private static async Task<string> ReadCommandOutputAsync(StreamReader reader, CancellationToken token)
    {
        const int limit = 131072;
        var text = new System.Text.StringBuilder();
        var buffer = new char[4096];
        while (await reader.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false) is var count && count != 0)
        {
            if (text.Length < limit) text.Append(buffer, 0, System.Math.Min(count, limit - text.Length));
        }
        if (text.Length == limit) throw new InvalidOperationException("Client configuration command returned too much text.");
        return text.ToString();
    }

    // Variable names ignore case on Windows only. On Linux http_proxy and HTTP_PROXY can both be set.
    private static IReadOnlyDictionary<string, string?> ReadEnvironment() => Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
        .ToDictionary(item => (string)item.Key, item => item.Value?.ToString(), OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    // The folders clients keep their settings in. Linux takes them from HOME and the XDG variables, which must be
    // absolute, and never from the Windows variables that WSL can share with it.
    private static (string Profile, string Roaming, string Local) Folders(IReadOnlyDictionary<string, string?> values)
    {
        if (OperatingSystem.IsWindows())
            return (Value(values, "USERPROFILE") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Value(values, "APPDATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
                Value(values, "LOCALAPPDATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify));
        string? Absolute(string name) => Value(values, name) is { } path && Path.IsPathFullyQualified(path) ? path : null;
        var home = Absolute("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);
        return (home, Absolute("XDG_CONFIG_HOME") ?? Path.Combine(home, ".config"), Absolute("XDG_DATA_HOME") ?? Path.Combine(home, ".local", "share"));
    }

    // A variable set to nothing counts as unset, so it never turns a settings path into one relative to the current folder.
    private static string? Value(IReadOnlyDictionary<string, string?> values, string name)
    {
        var value = values.TryGetValue(name, out var exact) || !OperatingSystem.IsWindows() ? exact
            : values.FirstOrDefault(item => item.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
    private static bool PathEquals(string left, string right) => string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    private sealed record CommandResult(int ExitCode, string StandardOutput, string StandardError);
}

public sealed record JsonClient(string Name, string Path, bool IncludeStdioType);
