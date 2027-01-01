using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KillerFamily.AiApps;

/// <summary>
/// Finds the AI apps on this computer and writes one Killer app's MCP server into their settings. The caller makes sure
/// that it runs in the user's own account and without administrator rights, because the settings are in the user's folder.
/// </summary>
public sealed partial class ClientConfiguration(McpServerEntry entry)
{
    private const string WarningPrefix = "Warning: ";
    private readonly McpServerEntry entry = entry;
    private readonly ClientRegistration registration = new(entry);

    /// <summary>The variables that point a test run at settings files of its own. Codex has CODEX_CLI_PATH.</summary>
    public IReadOnlyList<string> SettingsOverrides { get; } =
        [.. new[] { "CLAUDE", "CURSOR", "COPILOT", "GEMINI", "ANTIGRAVITY", "WINDSURF", "CLAUDE_DESKTOP" }.Select(app => Override(entry, app))];

    private static string Override(McpServerEntry entry, string app) => entry.TestVariables + app + "_CONFIG";

    public IReadOnlyList<string> RegisterAll(string executablePath, IReadOnlyDictionary<string, string?>? environment = null) => Configure(executablePath, remove: false, update: false, environment);
    /// <summary>Refreshes the apps that have the entry. An app without it waits for the user, who didn't start this.</summary>
    public IReadOnlyList<string> UpdateAll(string executablePath, IReadOnlyDictionary<string, string?>? environment = null) => Configure(executablePath, remove: false, update: true, environment);
    public IReadOnlyList<string> RemoveAll(string executablePath, IReadOnlyDictionary<string, string?>? environment = null) => Configure(executablePath, remove: true, update: false, environment);

    private IReadOnlyList<string> Configure(string executablePath, bool remove, bool update, IReadOnlyDictionary<string, string?>? environment)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        if (!Path.IsPathFullyQualified(executablePath)) throw new ArgumentException(entry.DisplayName + " executable path must be absolute.");
        var values = environment ?? ReadEnvironment();
        var codex = FindCodex(values);
        var clients = JsonClients(values);
        var choices = Choices(values);
        IReadOnlyList<string> messages;
        if (remove)
        {
            messages = RemoveEverywhere(codex, WithOtherFiles(clients, values), executablePath);
            choices.Clear();
        }
        else
        {
            var alone = LeftAlone(choices, codex, clients, executablePath, values);
            // Status saves each of these as new, so the user can still be asked.
            var undecided = update ? Status(executablePath, values).Where(app => app.State == NotConnected && !alone.Contains(app.Name) && !Moved(app.Name, values, executablePath)).Select(app => app.Name).ToHashSet(StringComparer.Ordinal) : [];
            bool Wanted(string name) => !alone.Contains(name) && !undecided.Contains(name);
            JsonClient[] wanted = [.. clients.Where(client => Wanted(client.Name))];
            messages = RegisterEverywhere(Wanted("Codex") ? codex : null, wanted, executablePath, values);
            var codexConnected = codex is not null && Wanted("Codex") && !messages.Any(message => message.StartsWith(WarningPrefix + "Codex", StringComparison.Ordinal));
            choices.Update(saved =>
            {
                foreach (var client in wanted.Where(client => JsonState(client, executablePath).State == Connected)) saved[client.Name] = ClientChoices.ConnectedIn(client.Path);
                if (codexConnected) saved["Codex"] = ClientChoices.Connected;
            });
            messages = [.. messages, .. SupportedApps.Where(alone.Contains).Select(name => $"{name} was left alone, because you chose not to connect it."),
                .. SupportedApps.Where(undecided.Contains).Select(name => $"{name} was left alone, because nobody has chosen to connect it yet.")];
        }
        // Codex is installed, but not in a form that can be run from here, so the user makes the change.
        if (codex is null && CodexScript(values) is { } script)
            messages = [.. messages, WarningPrefix + UnusableCodex(script, remove ? CodexRemoveCommand : CodexAddCommand(executablePath))];
        return messages;
    }

    private static string? CodexScript(IReadOnlyDictionary<string, string?> values) => OperatingSystem.IsWindows() ? FindOnPath("codex.cmd", values) : null;

    private string UnusableCodex(string script, string command) =>
        $"Codex was found at {script}, but {entry.DisplayName} could not find the Codex program it starts, so Codex was left unchanged. Run: {command}";

    // Antigravity moved its settings to ~/.gemini/config. An entry written to the old file before that move
    // still starts the program if Antigravity falls back to it, so removing the entry clears that file as well.
    private IReadOnlyList<JsonClient> WithOldAntigravityFile(IReadOnlyList<JsonClient> clients, IReadOnlyDictionary<string, string?> values)
    {
        if (Value(values, Override(entry, "ANTIGRAVITY")) is not null) return clients;
        var legacy = Path.GetFullPath(Path.Combine(Folders(values).Profile, ".gemini", "antigravity", "mcp_config.json"));
        return File.Exists(legacy) && !clients.Any(client => ClientRegistration.PathEquals(client.Path, legacy)) ? [.. clients, new JsonClient("Antigravity", legacy, false)] : clients;
    }

    // Every file that an entry has to be taken out of. Claude Desktop's own setup and the Store's keep a settings file each. Only one
    // is used at a time, and the entry in the other would still start the program when that one is used again.
    private IReadOnlyList<JsonClient> WithOtherFiles(IReadOnlyList<JsonClient> clients, IReadOnlyDictionary<string, string?> values)
    {
        var all = WithOldAntigravityFile(clients, values);
        if (Value(values, Override(entry, "CLAUDE_DESKTOP")) is not null) return all;
        var (_, roaming, local) = Folders(values);
        var others = PackagedClaudeConfigs(local).Prepend(Path.Combine(roaming, "Claude", "claude_desktop_config.json")).Select(Path.GetFullPath)
            .Where(path => File.Exists(path) && !all.Any(client => ClientRegistration.PathEquals(client.Path, path)));
        return [.. all, .. others.Select(path => new JsonClient("Claude Desktop", path, false))];
    }

    // Every client is checked before any is changed. After a later failure, completed settings
    // writes are preserved and reported for review, so rollback cannot overwrite another app's save.
    private IReadOnlyList<string> RegisterEverywhere(string? codex, IReadOnlyList<JsonClient> clients, string executablePath, IReadOnlyDictionary<string, string?> values)
    {
        var messages = new List<string>();
        var writable = new List<JsonClient>();
        foreach (var client in clients)
        {
            try
            {
                registration.Check(client.Path, client.Name, executablePath, client.IncludeStdioType, registration.ServerName(client.Name));
                writable.Add(client);
            }
            catch (CommentedSettingsException exception)
            {
                // Comments would be lost on rewrite, so the user adds the entry and the other clients go ahead.
                messages.Add(WarningPrefix + exception.Message);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
            {
                // One client's broken, conflicting or interrupted settings, including repeated keys or an unusable command, skip that client only, so the
                // install and its security fixes still land for everything else.
                messages.Add($"{WarningPrefix}{client.Name} was skipped. {exception.Message}");
            }
        }
        if (codex is not null) CheckCodex(codex, executablePath);
        var changed = new List<ClientRegistration.Change>();
        try
        {
            foreach (var client in writable)
            {
                var registered = registration.Register(client.Path, client.Name, executablePath, client.IncludeStdioType, registration.ServerName(client.Name));
                messages.Add(registered.Message);
                if (registered.Change is { } change) changed.Add(change);
            }
            if (codex is not null) messages.Add(RegisterCodex(codex, executablePath, values));
        }
        catch (Exception failure)
        {
            if (changed.Count > 0)
                throw new InvalidOperationException(failure.Message + " Registration rollback was not attempted because it could overwrite another app's settings. These settings files were updated before the failure: " + string.Join(", ", changed.Select(change => change.Path)) + $". Review their {entry.DisplayName} entries before connecting; setup may have restored or removed the installation.", failure);
            throw;
        }
        return messages;
    }

    // Uninstall removes the entry from every client it can. A client it cannot change is reported
    // instead of stopping the rest.
    private IReadOnlyList<string> RemoveEverywhere(string? codex, IReadOnlyList<JsonClient> clients, string executablePath)
    {
        var messages = new List<string>();
        if (codex is not null)
        {
            try { messages.Add(RemoveCodex(codex, executablePath)); }
            catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or IOException or System.ComponentModel.Win32Exception)
            {
                messages.Add($"{WarningPrefix}Codex was left unchanged. {exception.Message} Remove its {entry.Name} server with: {CodexRemoveCommand}");
            }
        }
        foreach (var client in clients)
        {
            var serverName = registration.ServerName(client.Name);
            try
            {
                if (registration.Remove(client.Path, client.Name, executablePath, client.IncludeStdioType, serverName)) messages.Add($"{entry.DisplayName} was removed from {client.Name}.");
            }
            catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                messages.Add($"{WarningPrefix}{client.Name} was left unchanged. {exception.Message} Remove the {(exception as CommentedSettingsException)?.Step.EntryName ?? serverName} entry from {client.Path} if it is still there.");
            }
        }
        return messages;
    }

    public IReadOnlyList<JsonClient> JsonClients(IReadOnlyDictionary<string, string?>? environment = null) =>
        [.. Candidates(environment ?? ReadEnvironment()).Where(candidate => candidate.Installed).Select(candidate => candidate.Client)];

    // Certain is false when only something the app shares with another one was found, such as VS Code for GitHub Copilot.
    // Setup connects such an app anyway, but nothing is offered under its name.
    private sealed record Candidate(JsonClient Client, bool Installed, bool Certain);

    // Every client settings can be written for, found or not.
    private List<Candidate> Candidates(IReadOnlyDictionary<string, string?> values)
    {
        var (profile, roaming, local) = Folders(values);
        var programFiles = Value(values, "ProgramFiles") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        // Linux has no Program Files, so that path is empty there and would name a file in the current folder.
        bool HasProgram(params string[] parts) => OperatingSystem.IsWindows() && File.Exists(Path.Combine(parts));
        var clients = new List<Candidate>();
        void Add(string variable, string name, string normalPath, bool installed, bool includeStdioType = false, bool certain = true)
        {
            var redirected = Value(values, Override(entry, variable));
            clients.Add(new(new JsonClient(name, Path.GetFullPath(redirected ?? normalPath), includeStdioType), installed || redirected is not null, certain || redirected is not null));
        }
        Add("CLAUDE", "Claude Code", Path.Combine(profile, ".claude.json"),
            FindExecutable("CLAUDE_CLI_PATH", OperatingSystem.IsWindows() ? "claude.exe" : "claude", values) is not null || File.Exists(Path.Combine(profile, ".claude.json")), true);
        Add("CURSOR", "Cursor", Path.Combine(profile, ".cursor", "mcp.json"),
            FindOnPath(OperatingSystem.IsWindows() ? "cursor.exe" : "cursor", values) is not null || Directory.Exists(Path.Combine(profile, ".cursor")) || HasProgram(local, "Programs", "Cursor", "Cursor.exe") || HasProgram(programFiles, "Cursor", "Cursor.exe"));
        Add("COPILOT", "GitHub Copilot", Path.Combine(profile, ".copilot", "mcp-config.json"),
            FindOnPath(OperatingSystem.IsWindows() ? "copilot.exe" : "copilot", values) is not null || FindOnPath(OperatingSystem.IsWindows() ? "code.exe" : "code", values) is not null || Directory.Exists(Path.Combine(profile, ".copilot")),
            certain: FindOnPath(OperatingSystem.IsWindows() ? "copilot.exe" : "copilot", values) is not null || Directory.Exists(Path.Combine(profile, ".copilot")));
        Add("GEMINI", "Gemini CLI", Path.Combine(profile, ".gemini", "settings.json"),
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
        Add("ANTIGRAVITY", "Antigravity", selectedAntigravityConfig, antigravityInstalled);
        Add("WINDSURF", "Windsurf", Path.Combine(profile, ".codeium", "windsurf", "mcp_config.json"),
            FindOnPath(OperatingSystem.IsWindows() ? "windsurf.exe" : "windsurf", values) is not null || Directory.Exists(Path.Combine(profile, ".codeium", "windsurf")) || HasProgram(local, "Programs", "Windsurf", "Windsurf.exe"));
        string ordinaryClaudeDirectory = Path.Combine(roaming, "Claude");
        string ordinaryClaudeConfig = Path.Combine(ordinaryClaudeDirectory, "claude_desktop_config.json");
        string? packagedClaudeConfig = FindPackagedClaudeConfig(local);
        string claudeConfig = packagedClaudeConfig is not null && (File.Exists(packagedClaudeConfig) || !Directory.Exists(ordinaryClaudeDirectory))
            ? packagedClaudeConfig : ordinaryClaudeConfig;
        Add("CLAUDE_DESKTOP", "Claude Desktop", claudeConfig,
            Directory.Exists(ordinaryClaudeDirectory) || HasProgram(local, "Programs", "Claude", "Claude.exe") || HasProgram(local, "AnthropicClaude", "claude.exe") || HasProgram(programFiles, "Claude", "Claude.exe") || packagedClaudeConfig is not null);
        return clients;
    }

    private static string? FindPackagedClaudeConfig(string local)
    {
        string[] configurations = PackagedClaudeConfigs(local);
        return configurations.FirstOrDefault(File.Exists) ?? configurations.FirstOrDefault();
    }

    private static string[] PackagedClaudeConfigs(string local)
    {
        try
        {
            string packages = Path.Combine(local, "Packages");
            if (!Directory.Exists(packages)) return [];
            return Directory.EnumerateDirectories(packages, "Claude_*", SearchOption.TopDirectoryOnly)
                .Select(directory => Path.Combine(directory, "LocalCache", "Roaming", "Claude", "claude_desktop_config.json"))
                .ToArray();
        }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    private static string? FindExecutable(string overrideName, string executable, IReadOnlyDictionary<string, string?> environment)
    {
        var configured = Value(environment, overrideName);
        return !string.IsNullOrWhiteSpace(configured) && File.Exists(configured) ? Path.GetFullPath(configured) : FindOnPath(executable, environment);
    }

    private static string? FindOnPath(string executable, IReadOnlyDictionary<string, string?> environment)
    {
        foreach (var directory in (Value(environment, "PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try { var path = Path.Combine(directory.Trim('"'), executable); if (File.Exists(path)) return Path.GetFullPath(path); }
            catch { }
        }
        return null;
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
}

public sealed record JsonClient(string Name, string Path, bool IncludeStdioType);
