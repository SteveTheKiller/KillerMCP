using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace KillerFamily.AiApps;

// Codex changes its own settings, so everything goes through its codex mcp commands.
public sealed partial class ClientConfiguration
{
    private string CodexRemoveCommand => "codex mcp remove " + entry.Name;

    private string CodexAddCommand(string executablePath) => "codex " + string.Join(' ', AddToCodex(executablePath).Select(part => part == executablePath ? "\"" + part + "\"" : part));

    private string[] AddToCodex(string executablePath) =>
        ["mcp", "add", entry.Name, .. entry.CodexEnvironment.SelectMany(variable => new[] { "--env", variable.Key + "=" + variable.Value }), "--", executablePath, .. entry.Arguments];

    private CommandResult AskCodex(string codex) => Run(codex, ["mcp", "get", entry.Name, "--json"]);

    private void CheckCodex(string codex, string executablePath)
    {
        var existing = AskCodex(codex);
        if (existing.ExitCode == 0)
        {
            if (MatchesCodex(existing.StandardOutput, executablePath) || MatchesOlderCodex(existing.StandardOutput, executablePath)) return;
            throw new InvalidOperationException($"Codex already has a different {entry.Name} connection. Its settings were left unchanged.");
        }
        if (!existing.StandardError.Contains("No MCP server named", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Codex could not read its MCP configuration: " + existing.StandardError.Trim());
    }

    private string RegisterCodex(string codex, string executablePath, IReadOnlyDictionary<string, string?> values)
    {
        var existing = AskCodex(codex);
        if (existing.ExitCode == 0)
        {
            if (MatchesCodex(existing.StandardOutput, executablePath)) return $"Codex already has the correct {entry.DisplayName} connection.";
            if (!MatchesOlderCodex(existing.StandardOutput, executablePath)) throw new InvalidOperationException($"Codex already has a different {entry.Name} connection. Its settings were left unchanged.");
            // Codex add replaces an existing entry in one settings update.
            // Never remove the old connection before its replacement is ready.
            if (HasCustomCodexSettings(existing.StandardOutput))
                return $"{WarningPrefix}Codex has customized {entry.DisplayName} settings. Edit its {entry.Name} connection manually, keeping those settings, changing command to \"{executablePath}\" and "
                    + (entry.Arguments.Count == 0 ? "clearing args." : "args to " + JsonSerializer.Serialize(entry.Arguments) + ".");
            Exception? failure = null;
            try
            {
                var upgraded = Run(codex, AddToCodex(executablePath));
                if (upgraded.ExitCode != 0) failure = new InvalidOperationException(upgraded.StandardError.Trim());
            }
            catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or IOException) { failure = exception; }
            var upgradedState = AskCodex(codex);
            if (upgradedState.ExitCode != 0 || !MatchesCodex(upgradedState.StandardOutput, executablePath))
            {
                var status = upgradedState.ExitCode == 0 && MatchesOlderCodex(upgradedState.StandardOutput, executablePath)
                    ? "The previous Codex connection is still configured." : $"Inspect the current connection with codex mcp get {entry.Name}.";
                throw new InvalidOperationException($"Codex did not save the native {entry.DisplayName} connection. " + status, failure);
            }
            SaveCodexTimeout(values);
            return $"{entry.DisplayName} was upgraded in Codex.";
        }
        if (!existing.StandardError.Contains("No MCP server named", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Codex could not read its MCP configuration: " + existing.StandardError.Trim());
        var added = Run(codex, AddToCodex(executablePath));
        if (added.ExitCode != 0) throw new InvalidOperationException($"Codex could not add the {entry.DisplayName} connection: " + added.StandardError.Trim());
        var saved = AskCodex(codex);
        if (saved.ExitCode != 0 || !MatchesCodex(saved.StandardOutput, executablePath)) throw new InvalidOperationException($"Codex did not save the expected {entry.DisplayName} connection.");
        SaveCodexTimeout(values);
        return $"{entry.DisplayName} was added to Codex.";
    }

    private static string CodexSettings(IReadOnlyDictionary<string, string?> values) =>
        Path.Combine(Value(values, "CODEX_HOME") ?? Path.Combine(Folders(values).Profile, ".codex"), "config.toml");

    // Codex has no command for this setting, so the line goes into the table that Codex has just written.
    private void SaveCodexTimeout(IReadOnlyDictionary<string, string?> values)
    {
        if (entry.CodexToolTimeoutSeconds is not { } seconds) return;
        try
        {
            registration.ChangeText(CodexSettings(values), "Codex", text =>
            {
                var lines = text.Split('\n').ToList();
                var header = lines.FindIndex(line => line.Trim() == $"[mcp_servers.{entry.Name}]");
                if (header < 0) throw new InvalidDataException($"its {entry.Name} entry was not found.");
                if (lines.Skip(header + 1).TakeWhile(line => !line.TrimStart().StartsWith('[')).Any(line => line.TrimStart().StartsWith("tool_timeout_sec", StringComparison.Ordinal))) return null;
                lines.Insert(header + 1, $"tool_timeout_sec = {seconds}" + (lines[header].EndsWith('\r') ? "\r" : string.Empty));
                return string.Join('\n', lines);
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new InvalidOperationException($"{entry.DisplayName} was added to Codex, but not how long Codex waits for an answer: {exception.Message}", exception);
        }
    }

    private string RemoveCodex(string codex, string executablePath)
    {
        var existing = AskCodex(codex);
        if (existing.ExitCode != 0)
        {
            if (existing.StandardError.Contains("No MCP server named", StringComparison.OrdinalIgnoreCase)) return $"Codex has no {entry.DisplayName} connection.";
            throw new InvalidOperationException("Codex could not read its MCP configuration: " + existing.StandardError.Trim());
        }
        if (!MatchesCodex(existing.StandardOutput, executablePath)) throw new InvalidOperationException($"Codex has a different {entry.Name} connection. It was left unchanged.");
        var removed = Run(codex, ["mcp", "remove", entry.Name]);
        if (removed.ExitCode != 0) throw new InvalidOperationException($"Codex could not remove its {entry.DisplayName} connection: " + removed.StandardError.Trim());
        return $"{entry.DisplayName} was removed from Codex.";
    }

    // Anything beyond what the entry itself sets. Replacing it would lose what the user set.
    private bool HasCustomCodexSettings(string json)
    {
        using var document = JsonDocument.Parse(json);
        foreach (var field in document.RootElement.EnumerateObject())
        {
            if (field.Name == "transport") continue;
            if (field.Name == "name" && field.Value.ToString() == entry.Name) continue;
            if (field.Name == "enabled" && field.Value.ValueKind == JsonValueKind.True) continue;
            if (field.Name == "tool_timeout_sec" && field.Value.ValueKind == JsonValueKind.Number && field.Value.GetDouble() == entry.CodexToolTimeoutSeconds) continue;
            if (field.Value.ValueKind != JsonValueKind.Null) return true;
        }
        return document.RootElement.GetProperty("transport").EnumerateObject().Any(field =>
            field.Name is not ("type" or "command" or "args") && field.Value.ValueKind != JsonValueKind.Null
            && !(field.Name == "env_vars" && field.Value.ValueKind == JsonValueKind.Array && field.Value.GetArrayLength() == 0)
            && !(field.Name == "env" && field.Value.ValueKind == JsonValueKind.Object && field.Value.EnumerateObject().All(variable =>
                entry.CodexEnvironment.TryGetValue(variable.Name, out var own) && variable.Value.ToString() == own)));
    }

    private bool MatchesCodex(string json, string executablePath) => ReadCodex(json) is { } found
        && SafePathEquals(found.Command, executablePath) && found.Arguments.SequenceEqual(entry.Arguments, StringComparer.Ordinal);

    private bool MatchesOlderCodex(string json, string executablePath)
    {
        try { return entry.IsOlder is { } older && ReadCodex(json) is { } found && older(executablePath, found.Command, found.Arguments); }
        catch { return false; }
    }

    private static bool SafePathEquals(string left, string right)
    {
        try { return ClientRegistration.PathEquals(left, right); }
        catch { return false; }
    }

    private static (string Command, string[] Arguments)? ReadCodex(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var transport = document.RootElement.GetProperty("transport");
            return transport.GetProperty("type").GetString() == "stdio"
                ? (transport.GetProperty("command").GetString()!, [.. transport.GetProperty("args").EnumerateArray().Select(value => value.GetString()!)]) : null;
        }
        catch { return null; }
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

    private static CommandResult Run(string executable, IEnumerable<string> arguments)
    {
        // Codex writes UTF-8. Without saying so, a path with a letter such as ü would be read in the console's code page.
        using var process = new Process { StartInfo = new ProcessStartInfo { FileName = executable, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8 } };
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

    private sealed record CommandResult(int ExitCode, string StandardOutput, string StandardError);
}
