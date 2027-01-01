using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KillerFamily.AiApps;

/// <summary>A client's settings file has comments, which rewriting would drop, so it was left unchanged.</summary>
public sealed class CommentedSettingsException(string message, ClientStep step) : IOException(message)
{
    public ClientStep Step => step;
}

/// <summary>Writes one Killer app's entry into the settings file of an AI app, and takes it out again.</summary>
public sealed class ClientRegistration(McpServerEntry entry)
{
    internal sealed record Change(string Path);
    private const int Attempts = 3;
    private const long MaxSettingsBytes = 16 * 1024 * 1024;
    // The settings belong to other apps, so text in their entries is written back as it was instead of escaped.
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    // An entry the user pastes has the path's own letters too, on one line, because every message is one line.
    private static readonly JsonSerializerOptions OneLine = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // Tests use this to change a settings file between reading it and replacing it.
    internal static Action<string>? BeforeReplace { get; set; }
    internal static Action<string>? BeforePublish { get; set; }

    /// <summary>The entry's name in one AI app's settings.</summary>
    internal string ServerName(string clientName) => entry.NamesInApps.TryGetValue(clientName, out var name) ? name : entry.Name;

    internal (string Message, Change? Change) Register(string configurationPath, string clientName, string executablePath, bool includeStdioType, string serverName)
    {
        for (var attempt = 1; ; attempt++)
        {
            var (root, message, original) = Plan(configurationPath, clientName, executablePath, includeStdioType, serverName);
            if (root is null) return (message, null);
            if (Write(configurationPath, Text(root), original, out var change)) return (message, change);
            if (attempt == Attempts) throw new IOException(KeptChanging(clientName, configurationPath));
        }
    }

    /// <summary>Throws the same errors Register would, without writing anything, so setup can
    /// check every client before it changes any.</summary>
    internal void Check(string configurationPath, string clientName, string executablePath, bool includeStdioType, string serverName) =>
        Plan(configurationPath, clientName, executablePath, includeStdioType, serverName);

    /// <summary>Where one client stands, without changing anything, with the reason when it cannot simply be connected.</summary>
    internal (string State, string? Note, ClientStep? Step) Inspect(string configurationPath, string clientName, string executablePath, bool includeStdioType, string serverName)
    {
        try
        {
            ValidateArguments(configurationPath, clientName, executablePath);
            var root = ReadRoot(configurationPath, clientName, out var commented, out _);
            var servers = ReadServers(root, clientName);
            var listed = servers.ContainsKey(serverName) || servers.ContainsKey(entry.Name);
            try
            {
                if (Plan(root, commented, configurationPath, clientName, executablePath, includeStdioType, serverName).Root is null) return (ClientConfiguration.Connected, null, null);
                return listed ? (ClientConfiguration.NeedsAttention, OlderConnection(clientName), null) : (ClientConfiguration.NotConnected, null, null);
            }
            catch (CommentedSettingsException exception) when (!listed) { return (ClientConfiguration.NotConnected, exception.Message, exception.Step); }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            return (ClientConfiguration.NeedsAttention, exception.Message, ClientStep.Of(exception));
        }
    }

    internal string OlderConnection(string clientName) => $"{clientName} still starts an older {entry.DisplayName}. Connect it again to update the entry.";

    // Returns the settings to write, or null when the client already has the right connection, with the
    // file text they were planned from.
    private (JsonObject? Root, string Message, string? Original) Plan(string configurationPath, string clientName, string executablePath, bool includeStdioType, string serverName)
    {
        ValidateArguments(configurationPath, clientName, executablePath);
        var root = ReadRoot(configurationPath, clientName, out var commented, out var original);
        var (planned, message) = Plan(root, commented, configurationPath, clientName, executablePath, includeStdioType, serverName);
        return (planned, message, original);
    }

    private (JsonObject? Root, string Message) Plan(JsonObject root, bool commented, string configurationPath, string clientName, string executablePath, bool includeStdioType, string serverName)
    {
        var servers = ReadServers(root, clientName);
        if (commented)
        {
            if (servers.TryGetPropertyValue(serverName, out var current) && Matches(current, executablePath, includeStdioType) && (serverName == entry.Name || !servers.ContainsKey(entry.Name)))
                return (null, $"{clientName} already has the correct {entry.DisplayName} connection.");
            // One that is there already, under either name, has to go, because two of one name don't work.
            var old = servers.ContainsKey(serverName) ? serverName : servers.ContainsKey(entry.Name) ? entry.Name : null;
            var added = Registration(executablePath, includeStdioType);
            throw new CommentedSettingsException($"{clientName} settings at {configurationPath} contain comments, so {entry.DisplayName} left them unchanged. Add this entry inside \"mcpServers\": \"{serverName}\": {added.ToJsonString(OneLine)}",
                new("comments", old is null ? "add" : "replace") { Settings = configurationPath, EntryName = old ?? serverName, Entry = $"\"{serverName}\": {added.ToJsonString(Json)}" });
        }
        if (serverName != entry.Name && servers.TryGetPropertyValue(entry.Name, out var oldEntry))
        {
            if (!Matches(oldEntry, executablePath, includeStdioType) && !MatchesOlder(oldEntry, executablePath, includeStdioType))
                throw new InvalidOperationException($"{clientName} has a different {entry.Name} connection. Its settings were left unchanged.");
            var upgraded = Upgrade(oldEntry!, executablePath);
            if (servers.ContainsKey(serverName) && !JsonNode.DeepEquals(servers[serverName], upgraded))
                throw new InvalidOperationException($"{clientName} has a different {serverName} connection. Its settings were left unchanged.");
            servers.Remove(entry.Name);
            servers[serverName] = upgraded;
            return (root, $"{entry.DisplayName} was renamed in {clientName}.");
        }
        if (servers.TryGetPropertyValue(serverName, out var existing))
        {
            if (Matches(existing, executablePath, includeStdioType))
            {
                return (null, $"{clientName} already has the correct {entry.DisplayName} connection.");
            }
            if (!MatchesOlder(existing, executablePath, includeStdioType)) throw new InvalidOperationException($"{clientName} already has a different {entry.Name} connection. Its settings were left unchanged.");
            servers[serverName] = Upgrade(existing!, executablePath);
            return (root, $"{entry.DisplayName} was upgraded in {clientName}.");
        }

        servers[serverName] = Registration(executablePath, includeStdioType);
        return (root, $"{entry.DisplayName} was added to {clientName}.");
    }

    internal bool Remove(string configurationPath, string clientName, string executablePath, bool includeStdioType, string serverName)
    {
        ValidateArguments(configurationPath, clientName, executablePath);
        RefuseInterruptedUpdate(configurationPath);
        for (var attempt = 1; ; attempt++)
        {
            if (!File.Exists(configurationPath))
            {
                return false;
            }

            var root = ReadRoot(configurationPath, clientName, out var commented, out var original);
            var servers = ReadServers(root, clientName);
            // An older version wrote it under the other name, and both can be there.
            var listed = new[] { serverName, entry.Name }.Distinct(StringComparer.Ordinal).Where(servers.ContainsKey).ToArray();
            if (listed.Length == 0)
            {
                return false;
            }

            var own = listed.Where(name => Matches(servers[name], executablePath, includeStdioType)).ToArray();
            if (own.Length == 0)
            {
                throw new InvalidOperationException($"{clientName} has a different {entry.Name} connection. It was left unchanged.");
            }

            if (commented) throw new CommentedSettingsException($"{clientName} settings at {configurationPath} contain comments, so {entry.DisplayName} left them unchanged.",
                new("comments", "remove") { Settings = configurationPath, EntryName = own[0] });
            foreach (var name in own) servers.Remove(name);
            if (Write(configurationPath, Text(root), original, out _)) return true;
            if (attempt == Attempts) throw new IOException(KeptChanging(clientName, configurationPath));
        }
    }

    /// <summary>Changes a settings file that is not JSON, with the same care. The change gets the file's text and gives back
    /// the new one, or null to leave the file alone.</summary>
    internal void ChangeText(string configurationPath, string clientName, Func<string, string?> change)
    {
        for (var attempt = 1; ; attempt++)
        {
            RefuseInterruptedUpdate(configurationPath);
            var original = File.ReadAllText(configurationPath);
            if (change(original) is not { } changed || Write(configurationPath, changed, original, out _)) return;
            if (attempt == Attempts) throw new IOException(KeptChanging(clientName, configurationPath));
        }
    }

    private string KeptChanging(string clientName, string configurationPath) =>
        $"{clientName} kept changing {configurationPath} while {entry.DisplayName} was updating it. Close {clientName} and run setup again.";

    /// <summary>The entry starts this program, the way this version writes it.</summary>
    internal bool Matches(JsonNode? value, string executablePath, bool includeStdioType) =>
        ReadEntry(value, includeStdioType) is { } found && PathEquals(found.Command, executablePath) && found.Arguments.SequenceEqual(entry.Arguments, StringComparer.Ordinal);

    /// <summary>An older version of the same Killer app wrote the entry.</summary>
    internal bool MatchesOlder(JsonNode? value, string executablePath, bool includeStdioType) =>
        entry.IsOlder is { } older && ReadEntry(value, includeStdioType) is { } found && older(executablePath, found.Command, found.Arguments);

    // Killer apps write only command, args and type. An entry with cwd or anything else was changed by someone else, so it
    // is a different connection rather than one to keep or carry into an upgrade. An empty env says nothing.
    private static (string Command, IReadOnlyList<string> Arguments)? ReadEntry(JsonNode? value, bool includeStdioType)
    {
        if (value is not JsonObject registration
            || registration["command"]?.GetValue<string>() is not string command
            || registration.Any(property => property.Key is not ("command" or "args" or "type") && !(property.Key == "env" && property.Value is JsonObject { Count: 0 }))
            || (includeStdioType && registration["type"]?.GetValue<string>() != "stdio"))
        {
            return null;
        }
        // An app that writes the entry itself can leave args out when there are none.
        if (registration["args"] is not { } args) return (command, []);
        if (args is not JsonArray list) return null;
        var arguments = list.Select(argument => argument is JsonValue text && text.TryGetValue<string>(out var word) ? word : null).ToArray();
        return arguments.Contains(null) ? null : (command, arguments!);
    }

    private JsonArray EntryArguments() => new([.. entry.Arguments.Select(argument => (JsonNode)argument)]);

    private JsonObject Registration(string executablePath, bool includeStdioType)
    {
        var registration = new JsonObject { ["command"] = executablePath, ["args"] = EntryArguments() };
        if (includeStdioType) registration["type"] = "stdio";
        return registration;
    }

    private JsonObject Upgrade(JsonNode existing, string executablePath)
    {
        var registration = existing.DeepClone().AsObject();
        registration["command"] = executablePath;
        registration["args"] = EntryArguments();
        return registration;
    }

    private static string Text(JsonObject root) => root.ToJsonString(Json) + Environment.NewLine;

    // An empty file is an empty object and trailing commas are accepted. A file that parses only when
    // comments are skipped is reported as commented, so callers never write it back without them.
    private JsonObject ReadRoot(string path, string clientName, out bool commented, out string? original)
    {
        RefuseInterruptedUpdate(path);
        commented = false;
        original = null;
        if (!File.Exists(path)) return new JsonObject();
        if (new FileInfo(path).Length > MaxSettingsBytes) throw new InvalidDataException($"{clientName} MCP configuration at {path} is too large to be a settings file.");
        var text = File.ReadAllText(path);
        original = text;
        if (string.IsNullOrWhiteSpace(text)) return new JsonObject();
        try
        {
            return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true }) as JsonObject
                ?? throw new InvalidDataException($"{clientName} MCP configuration is invalid.");
        }
        catch (JsonException)
        {
        }
        try
        {
            var root = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) as JsonObject
                ?? throw new InvalidDataException($"{clientName} MCP configuration is invalid.");
            commented = true;
            return root;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"{clientName} MCP configuration is invalid.", exception);
        }
    }

    private string RecoveryPath(string target) => target + "." + entry.Name + "-recovery";

    private void RefuseInterruptedUpdate(string path)
    {
        var recovery = RecoveryPath(TargetPath(path));
        if (File.Exists(recovery)) throw new IOException("An interrupted settings update needs review. Recovery copy: " + recovery);
    }

    private static JsonObject ReadServers(JsonObject root, string clientName)
    {
        if (!root.TryGetPropertyValue("mcpServers", out var value) || value is null)
        {
            var servers = new JsonObject();
            root["mcpServers"] = servers;
            return servers;
        }

        return value as JsonObject
            ?? throw new InvalidDataException($"{clientName} MCP server configuration is invalid.");
    }

    // Hold the settings file exclusively from comparison through publication. A durable recovery copy
    // protects an existing file if the process or machine stops during the write.
    private bool Write(string path, string text, string? original, out Change? change)
    {
        change = null;
        var target = TargetPath(path);
        var directory = Path.GetDirectoryName(target)
            ?? throw new InvalidOperationException("The MCP configuration directory is unavailable.");
        CreatePrivateFolder(directory);
        var temporary = target + ".tmp-" + Guid.NewGuid().ToString("N");
        var recovery = RecoveryPath(target);
        if (File.Exists(recovery)) throw new IOException("An interrupted settings update needs review. Recovery copy: " + recovery);
        try
        {
            using (var staged = CreatePrivate(temporary)) staged.Write(new UTF8Encoding(false).GetBytes(text));
            BeforeReplace?.Invoke(target);
            // The client can create or delete its settings after they were read, which is a change like any other.
            FileStream opened;
            try { opened = original is null ? CreatePrivate(target) : new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) when (original is null == File.Exists(target)) { return false; }
            using var held = opened;
            byte[] previous = new byte[held.Length];
            held.ReadExactly(previous);
            string? current = null;
            if (original is not null)
            {
                using var reader = new StreamReader(new MemoryStream(previous), Encoding.UTF8, true);
                current = reader.ReadToEnd();
            }
            if (!string.Equals(current, original, StringComparison.Ordinal)) return false;
            if (original is not null)
            {
                using var backup = CreatePrivate(recovery);
                backup.Write(previous);
                backup.Flush(true);
            }
            BeforePublish?.Invoke(target);
            try
            {
                held.Position = 0;
                var written = File.ReadAllBytes(temporary);
                held.Write(written);
                held.SetLength(written.Length);
                held.Flush(true);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                throw new IOException("Settings update failed. Review " + target + (original is null ? "." : "; recovery copy: " + recovery), failure);
            }
            if (original is not null) File.Delete(recovery);
            change = new Change(path);
            return true;
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    // Client settings can hold sign-in details. Windows profiles are private already; on Linux a new file is
    // open to every account unless it is created for its owner alone.
    internal static FileStream CreatePrivate(string path)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(path, options);
    }

    // Every folder made on the way to a new settings file is closed to other accounts too.
    internal static void CreatePrivateFolder(string path)
    {
        if (Directory.Exists(path)) return;
        if (OperatingSystem.IsWindows()) { Directory.CreateDirectory(path); return; }
        if (Path.GetDirectoryName(path) is { } parent) CreatePrivateFolder(parent);
        Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    internal static string TargetPath(string path)
    {
        var fullPath = Path.GetFullPath(path);
        try
        {
            return File.Exists(fullPath) && new FileInfo(fullPath).ResolveLinkTarget(returnFinalTarget: true) is { } target ? target.FullName : fullPath;
        }
        catch (IOException)
        {
            return fullPath;
        }
    }

    private static void ValidateArguments(string configurationPath, string clientName, string executablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configurationPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientName);
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        if (!Path.IsPathFullyQualified(configurationPath) || !Path.IsPathFullyQualified(executablePath))
        {
            throw new ArgumentException("Client configuration and executable paths must be absolute.");
        }
    }

    internal static bool PathEquals(string left, string right) => string.Equals(
        Path.GetFullPath(left),
        Path.GetFullPath(right),
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
