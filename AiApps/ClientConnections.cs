using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KillerFamily.AiApps;

/// <param name="State">connected, notConnected, notInstalled or needsAttention.</param>
/// <param name="Offer">True for an installed app without the Killer app's entry that the user has not decided about.</param>
/// <param name="Note">Why the app needs attention, or what stands in the way of connecting it.</param>
/// <param name="Step">What the user has to do, when the Killer app can't do it. The note says the same in one sentence.</param>
public sealed record ClientStatus(string Name, string State, bool Offer, string? Note, ClientStep? Step = null);

/// <summary>What the user has to do in one AI app, in parts, so a window can lay it out in its own words.</summary>
/// <param name="Reason">comments: the settings file has comments, which a change would drop. codexNotFound: Codex is installed in a
/// form that can't be started. customized: the user's own Codex settings would be lost.</param>
/// <param name="Action">add, replace or remove the entry in the settings file, run the command, or edit the connection as the note says.</param>
public sealed record ClientStep(string Reason, string Action)
{
    /// <summary>The settings file to change.</summary>
    public string? Settings { get; init; }
    /// <summary>The entry to add under "mcpServers", or the one to replace or remove there.</summary>
    public string? EntryName { get; init; }
    /// <summary>What to paste inside "mcpServers", on several lines, with the path's own letters.</summary>
    public string? Entry { get; init; }
    /// <summary>What to run in a terminal.</summary>
    public string? Command { get; init; }

    /// <summary>What a refused change leaves to the user, or null when there is nothing the user can do about it.</summary>
    public static ClientStep? Of(Exception refusal) => (refusal as CommentedSettingsException)?.Step ?? (refusal as ClientStepException)?.Step;
}

/// <summary>One app can't be changed from here, and the user can do it.</summary>
public sealed class ClientStepException(string message, ClientStep step) : InvalidOperationException(message)
{
    public ClientStep Step => step;
}

public sealed partial class ClientConfiguration
{
    internal const string Connected = "connected", NotConnected = "notConnected", NotInstalled = "notInstalled", NeedsAttention = "needsAttention";

    /// <summary>Every AI app that can be connected, in the order they are shown.</summary>
    public static readonly IReadOnlyList<string> SupportedApps =
        ["Claude Code", "Claude Desktop", "Codex", "Cursor", "GitHub Copilot", "Gemini CLI", "Antigravity", "Windsurf"];

    /// <summary>Where every supported app stands. Changes no app's settings.</summary>
    public IReadOnlyList<ClientStatus> Status(string executablePath, IReadOnlyDictionary<string, string?>? environment = null)
    {
        var values = environment ?? ReadEnvironment();
        var candidates = Candidates(values);
        var found = SupportedApps.Select(name =>
        {
            if (name == "Codex")
            {
                var codex = FindCodex(values);
                if (codex is null && CodexScript(values) is { } script)
                {
                    var unusable = CodexStep(script, CodexAddCommand(executablePath));
                    return (Name: name, State: NeedsAttention, Note: unusable.Message, Step: unusable.Step, Certain: true, Path: (string?)null);
                }
                var (codexState, codexNote) = codex is not null ? CodexState(codex, executablePath) : (NotInstalled, null);
                return (Name: name, State: codexState, Note: codexNote, Step: (ClientStep?)null, Certain: true, Path: (string?)null);
            }
            var candidate = candidates.Single(item => item.Client.Name == name);
            var (state, note, step) = candidate.Installed ? JsonState(candidate.Client, executablePath) : (NotInstalled, null, null);
            return (Name: name, State: state, Note: note, Step: step, Certain: candidate.Certain, Path: candidate.Client.Path);
        }).ToArray();
        var choices = Choices(values).Update(saved =>
        {
            foreach (var app in found)
            {
                // An app that is gone is new again when it comes back.
                if (app.State == NotInstalled) saved.Remove(app.Name);
                else if (app.State == Connected) saved[app.Name] = ClientChoices.ConnectedIn(app.Path);
                else if (app.State != NotConnected || Moved(app.Name, values, executablePath)) continue;
                else
                {
                    // An app that uses another settings file now, such as Claude Desktop from the Store, is new too.
                    var choice = saved.GetValueOrDefault(app.Name);
                    if (ClientChoices.ConnectedElsewhere(choice, app.Path)) saved.Remove(app.Name);
                    else if (ClientChoices.IsConnected(choice)) saved[app.Name] = ClientChoices.Declined;
                    if (app.Certain) saved.TryAdd(app.Name, ClientChoices.New);
                }
            }
        });
        // Only a choice that was saved is offered, so a no can be remembered as well.
        return [.. found.Select(app => new ClientStatus(app.Name, app.State,
            app.State == NotConnected && app.Certain && ClientChoices.IsNew(choices?.GetValueOrDefault(app.Name)), app.Note, app.Step))];
    }

    /// <summary>The app whose offer window should open now, or null. Naming it counts as asking, so of several hosts that
    /// look at the same moment only one shows it, and an app nobody answered for comes up again after a day.</summary>
    public string? NextOffer(string executablePath, IReadOnlyDictionary<string, string?>? environment = null, DateTimeOffset? now = null)
    {
        var values = environment ?? ReadEnvironment();
        var moment = now ?? DateTimeOffset.UtcNow;
        var missing = NotFound(values);
        var choices = Choices(values);
        var saved = choices.Update(all => { foreach (var name in missing) all.Remove(name); });
        if (saved is null || saved.Values.Any(choice => ClientChoices.AskedRecently(choice, moment))) return null;
        // Every host asks this when it starts. The full look starts Codex, so it waits for an app that has something to decide.
        // Reading the other apps' settings costs little, and one that can't be asked about would call for the full look every time.
        var candidates = Candidates(values);
        bool Open(string name)
        {
            var choice = saved.GetValueOrDefault(name);
            bool decided = choice is not null && !ClientChoices.IsNew(choice);
            if (name == "Codex") return !decided;
            var (client, _, certain) = candidates.Single(item => item.Client.Name == name);
            if (decided && !ClientChoices.ConnectedElsewhere(choice, client.Path)) return false;
            var state = JsonState(client, executablePath).State;
            return state == Connected || state == NotConnected && certain && !Moved(name, values, executablePath);
        }
        if (!SupportedApps.Except(missing).Any(Open)) return null;
        if (Status(executablePath, values).FirstOrDefault(app => app.Offer) is not { } next) return null;
        bool mine = false;
        var asked = choices.Update(all =>
        {
            if (!ClientChoices.IsNew(all.GetValueOrDefault(next.Name)) || all.Values.Any(choice => ClientChoices.AskedRecently(choice, moment))) return;
            all[next.Name] = ClientChoices.AskedAt(moment);
            mine = true;
        });
        return mine && asked is not null ? next.Name : null;
    }

    /// <summary>The supported apps that are not on this computer. Starts nothing, so setup can say it at no cost.</summary>
    public IReadOnlyList<string> NotFound(IReadOnlyDictionary<string, string?>? environment = null)
    {
        var values = environment ?? ReadEnvironment();
        var installed = JsonClients(values).Select(client => client.Name).ToHashSet(StringComparer.Ordinal);
        if (FindCodex(values) is not null || CodexScript(values) is not null) installed.Add("Codex");
        return [.. SupportedApps.Where(name => !installed.Contains(name))];
    }

    /// <summary>Connects one app because the user asked for it, and says what to do next.</summary>
    public string Connect(string executablePath, string app, IReadOnlyDictionary<string, string?>? environment = null)
    {
        var values = environment ?? ReadEnvironment();
        var name = SupportedApp(app);
        string message;
        string? settings = null;
        bool changed;
        if (name == "Codex")
        {
            var codex = InstalledCodex(values, CodexAddCommand(executablePath));
            message = RegisterCodex(codex, executablePath, values);
            if (message.StartsWith(WarningPrefix, StringComparison.Ordinal)) throw new ClientStepException(message[WarningPrefix.Length..], new("customized", "edit") { Settings = CodexSettings(values), EntryName = entry.Name });
            changed = message.StartsWith(entry.DisplayName + " was ", StringComparison.Ordinal);
        }
        else
        {
            var client = InstalledClient(values, name);
            (message, var change) = registration.Register(client.Path, client.Name, executablePath, client.IncludeStdioType, registration.ServerName(client.Name));
            changed = change is not null;
            settings = client.Path;
        }
        Choices(values).Update(saved => saved[name] = ClientChoices.ConnectedIn(settings), replaceUnreadable: true);
        return changed ? $"{message} Restart {name} to use it." : message;
    }

    /// <summary>Takes the entry out of one app, which no update connects again.</summary>
    public string Disconnect(string executablePath, string app, IReadOnlyDictionary<string, string?>? environment = null)
    {
        var values = environment ?? ReadEnvironment();
        var name = SupportedApp(app);
        bool changed;
        if (name == "Codex") changed = RemoveCodex(InstalledCodex(values, CodexRemoveCommand), executablePath).StartsWith(entry.DisplayName + " was ", StringComparison.Ordinal);
        else
        {
            changed = false;
            System.Runtime.ExceptionServices.ExceptionDispatchInfo? refused = null;
            foreach (var client in WithOtherFiles([InstalledClient(values, name)], values).Where(client => client.Name == name))
            {
                try { changed |= registration.Remove(client.Path, client.Name, executablePath, client.IncludeStdioType, registration.ServerName(client.Name)); }
                // One file that can't be changed doesn't keep the entry in the other.
                catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    refused ??= System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception);
                }
            }
            refused?.Throw();
        }
        var remembered = Remember(values, name);
        return (changed ? $"{entry.DisplayName} was removed from {name}. Restart {name} to finish." : $"{name} has no {entry.DisplayName} connection.") + remembered;
    }

    /// <summary>Remembers that the user does not want this app connected. Throws when it can't, because the question would come back.</summary>
    public string Decline(string app, IReadOnlyDictionary<string, string?>? environment = null)
    {
        var name = SupportedApp(app);
        var problem = Remember(environment ?? ReadEnvironment(), name);
        return problem.Length > 0 ? throw new InvalidOperationException(problem.Trim()) : $"{entry.DisplayName} won't offer to connect {name} again.";
    }

    private string Remember(IReadOnlyDictionary<string, string?> values, string name)
    {
        var choices = Choices(values);
        return !choices.Active || choices.Update(saved => saved[name] = ClientChoices.Declined, replaceUnreadable: true) is not null ? string.Empty
            : $" {entry.DisplayName} could not save your choice, so setup can connect {name} again.";
    }

    /// <summary>The app's own spelling of a name, so claude-code and Claude Code mean the same one.</summary>
    private string SupportedApp(string app)
    {
        static string Plain(string text) => new([.. text.Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant)]);
        return SupportedApps.FirstOrDefault(name => Plain(name) == Plain(app))
            ?? throw new ArgumentException(entry.DisplayName + " can connect " + string.Join(", ", SupportedApps.SkipLast(1)) + " and " + SupportedApps[^1] + ".");
    }

    private static InvalidOperationException Missing(string name) => new($"{name} was not found on this computer.");

    private JsonClient InstalledClient(IReadOnlyDictionary<string, string?> values, string name) =>
        Candidates(values).Single(item => item.Client.Name == name) is { Installed: true, Client: var client } ? client : throw Missing(name);

    private string InstalledCodex(IReadOnlyDictionary<string, string?> values, string command) => FindCodex(values)
        ?? throw (CodexScript(values) is { } script ? CodexStep(script, command) : Missing("Codex"));

    private ClientStepException CodexStep(string script, string command) => new(UnusableCodex(script, command), new("codexNotFound", "run") { Command = command });

    private (string State, string? Note, ClientStep? Step) JsonState(JsonClient client, string executablePath) =>
        registration.Inspect(client.Path, client.Name, executablePath, client.IncludeStdioType, registration.ServerName(client.Name));

    private (string State, string? Note) CodexState(string codex, string executablePath)
    {
        try
        {
            var existing = AskCodex(codex);
            if (existing.ExitCode != 0)
                return existing.StandardError.Contains("No MCP server named", StringComparison.OrdinalIgnoreCase) ? (NotConnected, null)
                    : (NeedsAttention, "Codex could not read its MCP configuration: " + existing.StandardError.Trim());
            if (MatchesCodex(existing.StandardOutput, executablePath)) return (Connected, null);
            return (NeedsAttention, MatchesOlderCodex(existing.StandardOutput, executablePath)
                ? registration.OlderConnection("Codex") : $"Codex already has a different {entry.Name} connection. Its settings were left unchanged.");
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or IOException or System.ComponentModel.Win32Exception)
        {
            return (NeedsAttention, exception.Message);
        }
    }

    // Antigravity went over to its new settings folder and left the entry in the old one. Nobody disconnected it.
    private bool Moved(string name, IReadOnlyDictionary<string, string?> values, string executablePath) => name == "Antigravity"
        && JsonClients(values).FirstOrDefault(client => client.Name == name) is { } client
        && (!File.Exists(client.Path) || new FileInfo(client.Path).Length == 0)
        && WithOldAntigravityFile([client], values) is [_, var old] && JsonState(old, executablePath).State == Connected;

    // Apps the user disconnected, or never wanted, which setup and updates leave alone. Only an app with a saved choice
    // is looked at, because asking Codex means starting it.
    private HashSet<string> LeftAlone(ClientChoices choices, string? codex, IReadOnlyList<JsonClient> clients, string executablePath, IReadOnlyDictionary<string, string?> values)
    {
        var alone = new HashSet<string>(StringComparer.Ordinal);
        choices.Update(saved =>
        {
            foreach (var name in saved.Where(item => !ClientChoices.IsNew(item.Value)).Select(item => item.Key).ToArray())
            {
                var app = name == "Codex" ? null : clients.FirstOrDefault(client => client.Name == name);
                var state = name == "Codex" ? codex is null ? null : CodexState(codex, executablePath).State
                    : app is not null ? JsonState(app, executablePath).State : null;
                if (state != NotConnected || ClientChoices.ConnectedElsewhere(saved[name], app?.Path)
                    || ClientChoices.IsConnected(saved[name]) && Moved(name, values, executablePath)) continue;
                saved[name] = ClientChoices.Declined;
                alone.Add(name);
            }
        });
        return alone;
    }

    private ClientChoices Choices(IReadOnlyDictionary<string, string?> values)
    {
        if (Value(values, entry.TestVariables + "AI_APPS") is { } redirected) return new(Path.GetFullPath(redirected));
        // A run with redirected settings files is a test, which must not touch the user's own choices.
        if (SettingsOverrides.Any(name => Value(values, name) is not null)) return new(null);
        return new(Path.GetFullPath(Path.Combine(Folders(values).Profile, entry.ChoicesFolder, "ai-apps.json")));
    }
}
